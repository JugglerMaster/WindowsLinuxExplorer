using WindowsLinuxExplorer.App.Models;

namespace WindowsLinuxExplorer.App.Providers;

/// <summary>
/// The file system a pane browses. Implemented for the local disk and for a
/// connected remote host.
/// </summary>
public interface IFileProvider
{
    string Title { get; }

    bool IsRemote { get; }

    bool SupportsPermissions { get; }

    string Normalize(string path);

    string GetParent(string path);

    string Combine(string directory, string name);

    Task<IReadOnlyList<FileEntry>> ListAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Chooses the directory to open first.</summary>
    Task<string> ResolveInitialPathAsync(string? preferred, CancellationToken cancellationToken = default);

    Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default);

    Task RenameAsync(string from, string to, CancellationToken cancellationToken = default);

    Task DeleteAsync(FileEntry entry, CancellationToken cancellationToken = default);

    Task SetPermissionsAsync(string path, int mode, CancellationToken cancellationToken = default);

    /// <summary>Whether a path exists in this file system (used before overwriting).</summary>
    Task<bool> PathExistsAsync(string path, CancellationToken cancellationToken = default);
}
