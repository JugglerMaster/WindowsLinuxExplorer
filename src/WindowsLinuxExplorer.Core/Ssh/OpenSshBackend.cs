using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Remote;
using WindowsLinuxExplorer.Core.Transfers;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>
/// The production <see cref="ISshBackend"/>: every operation is a Windows
/// OpenSSH process invocation. Browsing and mutations are batched through
/// <see cref="SftpClient"/>; transfers go through <see cref="ScpTransfer"/>.
/// </summary>
public sealed class OpenSshBackend : ISshBackend
{
    private const int MaxWalkEntries = 100_000;

    private readonly ProcessRunner _runner;
    private readonly KnownHostsStore _knownHosts;
    private readonly SftpClient _sftp;
    private readonly ScpTransfer _scp;
    private readonly TransferEngine _transfers;

    public OpenSshBackend(
        ConnectionOptions options,
        KnownHostsStore knownHosts,
        ProcessRunner? runner = null)
    {
        Options = options ?? throw new ArgumentNullException(nameof(options));
        _knownHosts = knownHosts ?? throw new ArgumentNullException(nameof(knownHosts));
        _runner = runner ?? new ProcessRunner();
        _sftp = new SftpClient(options, _runner);
        _scp = new ScpTransfer(options, _runner);
        _transfers = new TransferEngine(_sftp, _scp, options);
    }

    public ConnectionOptions Options { get; }

    public string HomePath { get; private set; } = "/";

    public bool IsConnected { get; private set; }

    public async Task<RemoteSession> ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (!_knownHosts.HasEntry(Options.KnownHostsTarget))
        {
            var keys = await _knownHosts
                .ScanAsync(Options.Host, Options.Port, Options.User, cancellationToken)
                .ConfigureAwait(false);

            throw new HostKeyUnknownException(Options.KnownHostsTarget, keys);
        }

        var result = await _sftp
            .RunScriptAsync(["pwd"], TimeSpan.FromSeconds(30), cancellationToken)
            .ConfigureAwait(false);

        if (!result.Success)
        {
            throw SshErrorTranslator.Translate(result, Options, "Connecting");
        }

        HomePath = ParseWorkingDirectory(result.StandardOutput) ?? "/";
        IsConnected = true;
        return new RemoteSession(HomePath, Options.Describe());
    }

    public async Task<IReadOnlyList<RemoteEntry>> ListAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        var normalized = RemotePath.Normalize(path);
        var result = await _sftp
            .RunPathCommandAsync("ls -la", normalized, TimeSpan.FromSeconds(30), cancellationToken)
            .ConfigureAwait(false);

        var entries = SftpListParser.ParseDirectory(result.StandardOutput, normalized);
        if (!result.Success && entries.Count == 0)
        {
            throw SshErrorTranslator.Translate(result, Options, $"Listing '{normalized}'");
        }

        return entries;
    }

    public async Task<RemoteEntry?> StatAsync(string path, CancellationToken cancellationToken = default)
    {
        var normalized = RemotePath.Normalize(path);
        if (RemotePath.IsRoot(normalized))
        {
            return new RemoteEntry
            {
                Name = "/",
                FullPath = "/",
                Type = RemoteEntryType.Directory,
                Permissions = "rwxr-xr-x",
                Mode = 0b111_101_101,
            };
        }

        var parent = RemotePath.GetParent(normalized);
        var name = RemotePath.GetName(normalized);
        var entries = await ListAsync(parent, cancellationToken).ConfigureAwait(false);
        return entries.FirstOrDefault(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));
    }

    public async Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        var result = await _sftp
            .RunPathCommandAsync("mkdir", RemotePath.Normalize(path), cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        ThrowIfFailed(result, "Create directory");
    }

    public async Task RenameAsync(string from, string to, CancellationToken cancellationToken = default)
    {
        var script = $"rename {SftpClient.Quote(RemotePath.Normalize(from))} {SftpClient.Quote(RemotePath.Normalize(to))}";
        var result = await _sftp
            .RunScriptAsync([script], TimeSpan.FromSeconds(30), cancellationToken)
            .ConfigureAwait(false);

        ThrowIfFailed(result, "Rename");
    }

    public async Task DeleteAsync(string path, bool recursive, CancellationToken cancellationToken = default)
    {
        var normalized = RemotePath.Normalize(path);
        if (RemotePath.IsRoot(normalized))
        {
            throw new InvalidOperationException("Refusing to delete the remote root directory.");
        }

        if (!recursive)
        {
            var entry = await StatAsync(normalized, cancellationToken).ConfigureAwait(false)
                ?? throw new SshCommandException("Delete", 1, $"'{normalized}' does not exist.");

            var command = entry.IsDirectory && !entry.IsSymlink ? "rmdir" : "rm";
            var result = await _sftp
                .RunPathCommandAsync(command, normalized, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            ThrowIfFailed(result, "Delete");
            return;
        }

        var (files, directories) = await WalkAsync(normalized, cancellationToken).ConfigureAwait(false);

        var commands = new List<string>(files.Count + directories.Count);
        commands.AddRange(files.Select(file => "rm " + SftpClient.Quote(file)));
        commands.AddRange(Enumerable.Reverse(directories).Select(dir => "rmdir " + SftpClient.Quote(dir)));

        var batch = await _sftp
            .RunScriptAsync(commands, TimeSpan.FromMinutes(5), cancellationToken)
            .ConfigureAwait(false);

        ThrowIfFailed(batch, "Delete");
    }

    public async Task SetPermissionsAsync(string path, int mode, CancellationToken cancellationToken = default)
    {
        var script = $"chmod {UnixMode.ToOctal(mode)} {SftpClient.Quote(RemotePath.Normalize(path))}";
        var result = await _sftp
            .RunScriptAsync([script], TimeSpan.FromSeconds(30), cancellationToken)
            .ConfigureAwait(false);

        ThrowIfFailed(result, "Change permissions");
    }

    public async Task<bool> PathExistsAsync(string path, CancellationToken cancellationToken = default)
    {
        var normalized = RemotePath.Normalize(path);
        if (RemotePath.IsRoot(normalized))
        {
            return true;
        }

        var result = await _sftp
            .RunPathCommandAsync("test -e", normalized, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return result.Success;
    }

    public Task TransferAsync(
        TransferRequest request,
        IProgress<TransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
        {
            throw new InvalidOperationException("Connect to the host before transferring files.");
        }

        return RunTransferAsync(request, progress, cancellationToken);
    }

    private async Task RunTransferAsync(
        TransferRequest request,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        await _transfers.TransferAsync(request, progress, cancellationToken).ConfigureAwait(false);

        if (request.Move)
        {
            await DeleteMovedSourceAsync(request, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task DeleteMovedSourceAsync(TransferRequest request, CancellationToken cancellationToken)
    {
        // The source is only removed after the destination is in place; a failure
        // is reported through the job, but the user can see what happened.
        if (request.Direction == TransferDirection.Upload)
        {
            if (File.Exists(request.LocalPath))
            {
                File.Delete(request.LocalPath);
            }
            else if (Directory.Exists(request.LocalPath))
            {
                Directory.Delete(request.LocalPath, recursive: true);
            }

            return;
        }

        await DeleteAsync(request.RemotePath, request.Recursive, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(List<string> Files, List<string> Directories)> WalkAsync(
        string root,
        CancellationToken cancellationToken)
    {
        var files = new List<string>();
        var directories = new List<string>();
        var queue = new Queue<string>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            if (files.Count + directories.Count > MaxWalkEntries)
            {
                throw new SshCommandException(
                    "Delete",
                    -1,
                    $"Refusing to delete more than {MaxWalkEntries} entries in one operation.");
            }

            var current = queue.Dequeue();
            directories.Add(current);

            var entries = await ListAsync(current, cancellationToken).ConfigureAwait(false);
            foreach (var entry in entries)
            {
                if (entry.IsDirectory && !entry.IsSymlink)
                {
                    queue.Enqueue(entry.FullPath);
                }
                else
                {
                    files.Add(entry.FullPath);
                }
            }
        }

        return (files, directories);
    }

    private static string? ParseWorkingDirectory(string output)
    {
        const string marker = "Remote working directory:";

        foreach (var line in output.Split('\n'))
        {
            var index = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index >= 0)
            {
                var value = line[(index + marker.Length)..].Trim();
                return value.Length == 0 ? null : value;
            }
        }

        return null;
    }

    private void ThrowIfFailed(ProcessResult result, string operation)
    {
        if (!result.Success)
        {
            throw SshErrorTranslator.Translate(result, Options, operation);
        }
    }
}
