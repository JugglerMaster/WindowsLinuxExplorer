namespace WindowsLinuxExplorer.Core.Models;

public enum RemoteEntryType
{
    File,
    Directory,
    Symlink,
    Other,
}

/// <summary>A single directory entry on a remote host.</summary>
public sealed record RemoteEntry
{
    public required string Name { get; init; }

    public required string FullPath { get; init; }

    public required RemoteEntryType Type { get; init; }

    public long Size { get; init; }

    public DateTime? Modified { get; init; }

    /// <summary>Symbolic permissions such as <c>rwxr-xr-x</c>.</summary>
    public string? Permissions { get; init; }

    /// <summary>Numeric mode such as <c>0o755</c> (493).</summary>
    public int? Mode { get; init; }

    public string? Owner { get; init; }

    public string? Group { get; init; }

    public string? LinkTarget { get; init; }

    public bool IsDirectory => Type == RemoteEntryType.Directory;

    public bool IsSymlink => Type == RemoteEntryType.Symlink;

    /// <summary>Remote listings carry no hidden flag, so the convention is used.</summary>
    public bool IsHidden => Name.StartsWith(".", StringComparison.Ordinal);

    public string SizeText => Type == RemoteEntryType.Directory ? string.Empty : FormatSize(Size);

    public static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{bytes} {units[unit]}"
            : $"{value:0.#} {units[unit]}";
    }
}
