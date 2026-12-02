using WindowsLinuxExplorer.App.Models;
using WindowsLinuxExplorer.Core.Remote;
using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.App.Providers;

public sealed class RemoteFileProvider : IFileProvider
{
    private readonly ISshBackend _backend;

    public RemoteFileProvider(ISshBackend backend)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
    }

    public ISshBackend Backend => _backend;

    public string Title => _backend.Options.Describe();

    public bool IsRemote => true;

    public bool SupportsPermissions => true;

    public string Normalize(string path) => RemotePath.Normalize(path);

    public string GetParent(string path) => RemotePath.GetParent(path);

    public string Combine(string directory, string name) => RemotePath.Combine(directory, name);

    public async Task<IReadOnlyList<FileEntry>> ListAsync(string path, CancellationToken cancellationToken = default)
    {
        var entries = await _backend.ListAsync(path, cancellationToken).ConfigureAwait(false);
        return entries.Select(FileEntry.FromRemote).ToList();
    }

    public Task<string> ResolveInitialPathAsync(string? preferred, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            return Task.FromResult(RemotePath.Normalize(preferred));
        }

        return Task.FromResult(RemotePath.Normalize(_backend.HomePath));
    }

    public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
        _backend.CreateDirectoryAsync(path, cancellationToken);

    public Task RenameAsync(string from, string to, CancellationToken cancellationToken = default) =>
        _backend.RenameAsync(from, to, cancellationToken);

    public Task DeleteAsync(FileEntry entry, CancellationToken cancellationToken = default) =>
        _backend.DeleteAsync(entry.FullPath, recursive: entry.IsDirectory && !entry.IsSymlink, cancellationToken);

    public Task SetPermissionsAsync(string path, int mode, CancellationToken cancellationToken = default) =>
        _backend.SetPermissionsAsync(path, mode, cancellationToken);

    public Task<bool> PathExistsAsync(string path, CancellationToken cancellationToken = default) =>
        _backend.PathExistsAsync(path, cancellationToken);
}
