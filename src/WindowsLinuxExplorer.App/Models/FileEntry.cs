using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.App.Models;

/// <summary>A unified local/remote directory entry for the UI.</summary>
public sealed record FileEntry
{
    public required string Name { get; init; }

    public required string FullPath { get; init; }

    public bool IsDirectory { get; init; }

    public bool IsSymlink { get; init; }

    /// <summary>Whether the entry is hidden. Local: FileAttributes.Hidden. Remote: leading dot.</summary>
    public bool IsHidden { get; init; }

    public long Size { get; init; }

    public DateTime? Modified { get; init; }

    public int? Mode { get; init; }

    public string? Owner { get; init; }

    public string Glyph => IsDirectory ? "\uE8B7" : IsSymlink ? "\uE71B" : "\uE8A5";

    public string SizeText => IsDirectory ? string.Empty : RemoteEntry.FormatSize(Size);

    public string ModifiedText => Modified?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty;

    public string ModeText => Mode is null ? string.Empty : UnixMode.ToSymbolic(Mode.Value);

    public string KindText => IsDirectory ? "Folder" : IsSymlink ? "Link" : "File";

    public string ToolTipText => IsSymlink ? $"{Name} (symbolic link)" : Name;

    public static FileEntry FromRemote(Core.Models.RemoteEntry entry) => new()
    {
        Name = entry.Name,
        FullPath = entry.FullPath,
        IsDirectory = entry.IsDirectory,
        IsSymlink = entry.IsSymlink,
        IsHidden = entry.IsHidden,
        Size = entry.Size,
        Modified = entry.Modified,
        Mode = entry.Mode,
        Owner = entry.Owner,
    };
}
