using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>
/// Runs external processes with strictly separated arguments (no shell), UTF-8
/// streams, optional stdin payload, timeouts and process-tree cancellation.
/// </summary>
public sealed class ProcessRunner
{
    public static TimeSpan DefaultTimeout { get; } = TimeSpan.FromSeconds(60);

    public async Task<ProcessResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string? standardInput = null,
        TimeSpan? timeout = null,
        string? workingDirectory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);

        var effectiveTimeout = timeout ?? DefaultTimeout;
        var startInfo = CreateStartInfo(executable, arguments, workingDirectory);

        using var process = new Process { StartInfo = startInfo };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            if (!process.Start())
            {
                throw new SshCommandException(
                    $"Starting {Path.GetFileName(executable)}",
                    -1,
                    "The process could not be started.");
            }
        }
        catch (Win32Exception ex)
        {
            throw new SshCommandException(
                $"Starting {Path.GetFileName(executable)}",
                -1,
                ex.Message,
                ex);
        }

        // Read both streams concurrently so a chatty process can never deadlock.
        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        if (standardInput is not null)
        {
            await process.StandardInput.WriteAsync(standardInput).ConfigureAwait(false);
            await process.StandardInput.FlushAsync().ConfigureAwait(false);
        }

        process.StandardInput.Close();

        var timedOut = false;
        using var cancellationRegistration = cancellationToken.Register(() => Kill(process));

        using var timeoutSource = effectiveTimeout == Timeout.InfiniteTimeSpan
            ? null
            : new CancellationTokenSource(effectiveTimeout);

        using var linkedSource = timeoutSource is null
            ? null
            : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

        var waitToken = linkedSource?.Token ?? cancellationToken;

        try
        {
            await process.WaitForExitAsync(waitToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Kill(process);
            await ReapAsync(process).ConfigureAwait(false);
            throw;
        }
        catch (OperationCanceledException)
        {
            timedOut = true;
            Kill(process);
            await ReapAsync(process).ConfigureAwait(false);
        }

        var standardOutput = await ReadSafelyAsync(stdoutTask).ConfigureAwait(false);
        var standardError = await ReadSafelyAsync(stderrTask).ConfigureAwait(false);

        stopwatch.Stop();
        return new ProcessResult(
            SafeExitCode(process),
            standardOutput,
            standardError,
            timedOut,
            stopwatch.Elapsed);
    }

    private static ProcessStartInfo CreateStartInfo(
        string executable,
        IReadOnlyList<string> arguments,
        string? workingDirectory)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        return startInfo;
    }

    private static async Task<string> ReadSafelyAsync(Task<string> reader)
    {
        try
        {
            return await reader.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or ObjectDisposedException or IOException)
        {
            return string.Empty;
        }
    }

    private static async Task ReapAsync(Process process)
    {
        try
        {
            await process.WaitForExitAsync(CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(5))
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException)
        {
            // Process is gone; nothing else to do.
        }
    }

    private static int SafeExitCode(Process process)
    {
        try
        {
            return process.HasExited ? process.ExitCode : -1;
        }
        catch (InvalidOperationException)
        {
            return -1;
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // Already exited or not killable; ignore.
        }
    }
}
