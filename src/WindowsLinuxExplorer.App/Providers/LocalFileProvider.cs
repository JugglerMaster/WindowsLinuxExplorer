using WindowsLinuxExplorer.App.Models;

namespace WindowsLinuxExplorer.App.Providers;

public sealed class LocalFileProvider : IFileProvider
{
    public string Title => "Local";

    public bool IsRemote => false;

    public bool SupportsPermissions => false;

    public string Normalize(string path) => Path.GetFullPath(path);

    public string GetParent(string path)
    {
        var full = Path.GetFullPath(path);
        var parent = Directory.GetParent(full);
        return parent?.FullName ?? full;
    }

    public string Combine(string directory, string name) => Path.Combine(directory, name);

    public Task<IReadOnlyList<FileEntry>> ListAsync(string path, CancellationToken cancellationToken = default)
    {
        var directory = new DirectoryInfo(Path.GetFullPath(path));
        if (!directory.Exists)
        {
            throw new DirectoryNotFoundException($"'{path}' does not exist or is not a directory.");
        }

        var entries = new List<FileEntry>();

        foreach (var info in directory.EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var isDirectory = info is DirectoryInfo;
                entries.Add(new FileEntry
                {
                    Name = info.Name,
                    FullPath = info.FullName,
                    IsDirectory = isDirectory,
                    IsSymlink = info.LinkTarget is not null ||
                                info.Attributes.HasFlag(FileAttributes.ReparsePoint),
                    IsHidden = info.Attributes.HasFlag(FileAttributes.Hidden) ||
                               info.Name.StartsWith(".", StringComparison.Ordinal),
                    Size = isDirectory ? 0 : ((FileInfo)info).Length,
                    Modified = info.LastWriteTime,
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A single unreadable entry must not break the listing.
            }
        }

        return Task.FromResult<IReadOnlyList<FileEntry>>(entries);
    }

    public Task<string> ResolveInitialPathAsync(string? preferred, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(preferred) && Directory.Exists(preferred))
        {
            return Task.FromResult(Path.GetFullPath(preferred));
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Task.FromResult(Directory.Exists(profile) ? profile : "C:\\");
    }

    public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(path);
        return Task.CompletedTask;
    }

    public Task RenameAsync(string from, string to, CancellationToken cancellationToken = default)
    {
        if (Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to);
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(FileEntry entry, CancellationToken cancellationToken = default)
    {
        if (entry.IsDirectory && !entry.IsSymlink)
        {
            Directory.Delete(entry.FullPath, recursive: true);
        }
        else
        {
            File.Delete(entry.FullPath);
        }

        return Task.CompletedTask;
    }

    public Task SetPermissionsAsync(string path, int mode, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("POSIX permissions are only available on remote hosts.");

    public Task<bool> PathExistsAsync(string path, CancellationToken cancellationToken = default)
    {
        var full = Path.GetFullPath(path);
        return Task.FromResult(File.Exists(full) || Directory.Exists(full));
    }
}
