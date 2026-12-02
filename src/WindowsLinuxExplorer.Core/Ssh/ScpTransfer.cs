using WindowsLinuxExplorer.Core.Models;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>
/// Builds and runs <c>scp</c>. The local side is always passed relative to the
/// process working directory ("<c>./name</c>"), which sidesteps both Windows
/// drive-letter colons and paths that begin with a dash.
/// </summary>
public sealed class ScpTransfer
{
    private readonly ConnectionOptions _options;
    private readonly ProcessRunner _runner;

    public ScpTransfer(ConnectionOptions options, ProcessRunner runner)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    public IReadOnlyList<string> BuildArguments(TransferRequest request, bool recursive)
    {
        var arguments = new List<string> { "-p", "-B" };

        if (_options.Port != 22)
        {
            arguments.Add("-P");
            arguments.Add(SshArgumentBuilder.PortText(_options));
        }

        SshArgumentBuilder.AddConnectionOptions(arguments, _options);

        if (recursive)
        {
            arguments.Add("-r");
        }

        var localSpec = ToLocalSpec(request.LocalPath);
        var remoteSpec = _options.RemoteSpec(request.RemotePath);

        if (request.Direction == TransferDirection.Upload)
        {
            arguments.Add(localSpec);
            arguments.Add(remoteSpec);
        }
        else
        {
            arguments.Add(remoteSpec);
            arguments.Add(localSpec);
        }

        return arguments;
    }

    public async Task<ProcessResult> RunAsync(
        TransferRequest request,
        bool recursive,
        CancellationToken cancellationToken = default)
    {
        // Transfers have no timeout: a large file may legitimately take hours.
        return await _runner.RunAsync(
            _options.ScpExecutable,
            BuildArguments(request, recursive),
            timeout: Timeout.InfiniteTimeSpan,
            workingDirectory: WorkingDirectoryFor(request.LocalPath),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public static string ToLocalSpec(string localPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);

        var fullPath = Path.GetFullPath(localPath);
        var name = Path.GetFileName(fullPath);
        if (string.IsNullOrEmpty(name))
        {
            throw new ArgumentException("The local path must name a file or directory.", nameof(localPath));
        }

        return "./" + name;
    }

    public static string WorkingDirectoryFor(string localPath)
    {
        var fullPath = Path.GetFullPath(localPath);
        var directory = Path.GetDirectoryName(fullPath);
        return string.IsNullOrEmpty(directory) ? Environment.CurrentDirectory : directory;
    }
}
