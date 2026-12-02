using WindowsLinuxExplorer.Core.Models;

namespace WindowsLinuxExplorer.Core.Ssh;

public sealed record RemoteSession(string HomePath, string Description);

/// <summary>
/// All remote operations the application performs. Implemented by
/// <see cref="OpenSshBackend"/> on top of the bundled OpenSSH binaries.
/// </summary>
public interface ISshBackend
{
    ConnectionOptions Options { get; }

    string HomePath { get; }

    bool IsConnected { get; }

    /// <summary>
    /// Validates authentication and returns the remote home directory. Throws
    /// <see cref="HostKeyUnknownException"/> when the host must be trusted first.
    /// </summary>
    Task<RemoteSession> ConnectAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RemoteEntry>> ListAsync(string path, CancellationToken cancellationToken = default);

    Task<RemoteEntry?> StatAsync(string path, CancellationToken cancellationToken = default);

    Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default);

    Task RenameAsync(string from, string to, CancellationToken cancellationToken = default);

    Task DeleteAsync(string path, bool recursive, CancellationToken cancellationToken = default);

    /// <summary>Applies a numeric POSIX mode, e.g. 0o644 (420).</summary>
    Task SetPermissionsAsync(string path, int mode, CancellationToken cancellationToken = default);

    /// <summary>Whether a remote path exists (used to precheck before overwriting).</summary>
    Task<bool> PathExistsAsync(string path, CancellationToken cancellationToken = default);

    Task TransferAsync(
        TransferRequest request,
        IProgress<TransferProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
