using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Remote;
using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.Core.Transfers;

/// <summary>
/// Moves files with scp while producing measurable progress.
/// Files travel through a temporary name so the final file only appears when
/// the transfer completed:
///  * upload   - remote <c>.name.wlx-part-&lt;id&gt;</c>, renamed into place
///  * download - local  <c>.name.wlx-part-&lt;id&gt;</c>, moved into place
/// Directories are copied with scp -r and report indeterminate progress.
/// </summary>
public sealed class TransferEngine
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(750);

    private readonly SftpClient _sftp;
    private readonly ScpTransfer _scp;
    private readonly ConnectionOptions _options;

    public TransferEngine(SftpClient sftp, ScpTransfer scp, ConnectionOptions options)
    {
        _sftp = sftp;
        _scp = scp;
        _options = options;
    }

    public async Task TransferAsync(
        TransferRequest request,
        IProgress<TransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (request.Recursive || Directory.Exists(request.LocalPath) && request.Direction == TransferDirection.Upload)
        {
            await TransferDirectoryAsync(request, progress, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (request.Direction == TransferDirection.Upload)
        {
            await UploadFileAsync(request, progress, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await DownloadFileAsync(request, progress, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task UploadFileAsync(
        TransferRequest request,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        var localFile = new FileInfo(request.LocalPath);
        if (!localFile.Exists)
        {
            throw new SshCommandException("Upload", -1, $"Local file '{request.LocalPath}' does not exist.");
        }

        var remoteDirectory = RemotePath.GetParent(request.RemotePath);
        var remoteName = RemotePath.GetName(request.RemotePath);
        var temporaryPath = RemotePath.Combine(
            remoteDirectory,
            $".{remoteName}.wlx-part-{Guid.NewGuid():N}");

        var temporaryRequest = request with
        {
            RemotePath = temporaryPath,
            Recursive = false,
        };

        try
        {
            var transfer = _scp.RunAsync(temporaryRequest, recursive: false, cancellationToken);

            await PollAsync(
                transfer,
                async ct =>
                {
                    var entry = await StatRemoteAsync(temporaryPath, ct).ConfigureAwait(false);
                    return entry?.Size ?? 0;
                },
                localFile.Length,
                progress,
                cancellationToken).ConfigureAwait(false);

            var result = await transfer.ConfigureAwait(false);
            ThrowIfFailed(result, "Upload");

            await RenameWithOverwriteAsync(temporaryPath, request.RemotePath, cancellationToken)
                .ConfigureAwait(false);

            progress?.Report(new TransferProgress(localFile.Length, localFile.Length, 0));
        }
        catch
        {
            await TryDeleteRemoteAsync(temporaryPath, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    private async Task DownloadFileAsync(
        TransferRequest request,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        var targetPath = Path.GetFullPath(request.LocalPath);
        var targetDirectory = Path.GetDirectoryName(targetPath)
            ?? throw new SshCommandException("Download", -1, "The local destination directory is invalid.");
        var targetName = Path.GetFileName(targetPath);
        if (string.IsNullOrEmpty(targetName))
        {
            throw new SshCommandException("Download", -1, "The local destination must name a file.");
        }

        var temporaryPath = Path.Combine(
            targetDirectory,
            $".{targetName}.wlx-part-{Guid.NewGuid():N}");

        var total = await StatRemoteAsync(request.RemotePath, cancellationToken).ConfigureAwait(false);

        var temporaryRequest = request with
        {
            LocalPath = temporaryPath,
            Recursive = false,
        };

        try
        {
            var transfer = _scp.RunAsync(temporaryRequest, recursive: false, cancellationToken);

            await PollAsync(
                transfer,
                _ =>
                {
                    var info = new FileInfo(temporaryPath);
                    return Task.FromResult(info.Exists ? info.Length : 0L);
                },
                total?.Size ?? 0,
                progress,
                cancellationToken).ConfigureAwait(false);

            var result = await transfer.ConfigureAwait(false);
            ThrowIfFailed(result, "Download");

            File.Move(temporaryPath, targetPath, overwrite: true);

            var finalSize = new FileInfo(targetPath).Length;
            progress?.Report(new TransferProgress(finalSize, finalSize, 0));
        }
        catch
        {
            TryDeleteLocal(temporaryPath);
            throw;
        }
    }

    private async Task TransferDirectoryAsync(
        TransferRequest request,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        var result = await _scp
            .RunAsync(request, recursive: true, cancellationToken)
            .ConfigureAwait(false);

        ThrowIfFailed(result, request.Direction == TransferDirection.Upload ? "Upload" : "Download");
        progress?.Report(new TransferProgress(1, 1, 0));
    }

    /// <summary>
    /// Runs <paramref name="measure"/> at a fixed interval until the transfer
    /// task completes, reporting smoothing-free bytes-per-second samples.
    /// </summary>
    private static async Task PollAsync(
        Task<ProcessResult> transfer,
        Func<CancellationToken, Task<long>> measure,
        long totalBytes,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (progress is null)
        {
            await transfer.ConfigureAwait(false);
            return;
        }

        var started = DateTime.UtcNow;
        var lastBytes = 0L;
        var lastSample = started;

        while (!transfer.IsCompleted)
        {
            try
            {
                await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (transfer.IsCompleted)
            {
                break;
            }

            long bytes;
            try
            {
                bytes = await measure(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SshException or IOException)
            {
                continue;
            }

            var now = DateTime.UtcNow;
            var elapsed = (now - lastSample).TotalSeconds;
            var speed = elapsed > 0.1 ? Math.Max(0, (bytes - lastBytes) / elapsed) : 0;
            progress.Report(new TransferProgress(bytes, totalBytes, speed));
            lastBytes = bytes;
            lastSample = now;
        }

        await transfer.ConfigureAwait(false);
    }

    private async Task<RemoteEntry?> StatRemoteAsync(string path, CancellationToken cancellationToken)
    {
        var normalized = RemotePath.Normalize(path);
        if (RemotePath.IsRoot(normalized))
        {
            return null;
        }

        var result = await _sftp
            .RunPathCommandAsync("ls -l", normalized, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (!result.Success)
        {
            return null;
        }

        return SftpListParser.ParseDirectory(result.StandardOutput, RemotePath.GetParent(normalized))
            .FirstOrDefault(entry => string.Equals(entry.Name, RemotePath.GetName(normalized), StringComparison.Ordinal));
    }

    private async Task RenameWithOverwriteAsync(string from, string to, CancellationToken cancellationToken)
    {
        var rename = await _sftp.RunScriptAsync(
            [$"rename {SftpClient.Quote(from)} {SftpClient.Quote(to)}"],
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (rename.Success)
        {
            return;
        }

        // Some servers refuse to rename onto an existing file; remove it and retry.
        await _sftp.RunPathCommandAsync("rm", to, cancellationToken: cancellationToken).ConfigureAwait(false);

        var retry = await _sftp.RunScriptAsync(
            [$"rename {SftpClient.Quote(from)} {SftpClient.Quote(to)}"],
            cancellationToken: cancellationToken).ConfigureAwait(false);

        ThrowIfFailed(retry, "Rename");
    }

    private async Task TryDeleteRemoteAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await _sftp.RunPathCommandAsync("rm", path, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SshException or IOException)
        {
            // Best effort cleanup of the partial file.
        }
    }

    private static void TryDeleteLocal(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Best effort cleanup.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort cleanup.
        }
    }

    private void ThrowIfFailed(ProcessResult result, string operation)
    {
        if (!result.Success)
        {
            throw SshErrorTranslator.Translate(result, _options, operation);
        }
    }
}
