namespace WindowsLinuxExplorer.Core.Models;

public enum TransferDirection
{
    Upload,
    Download,
}

public sealed record TransferRequest
{
    public required TransferDirection Direction { get; init; }

    public required string LocalPath { get; init; }

    public required string RemotePath { get; init; }

    public bool Recursive { get; init; }

    /// <summary>When true, the source side is deleted after the transfer succeeds.</summary>
    public bool Move { get; init; }

    public string LocalName => Path.GetFileName(LocalPath.TrimEnd('\\', '/'));

    public string RemoteName => RemotePath.TrimEnd('/').Split('/')[^1];

    public string DisplayName =>
        Direction == TransferDirection.Upload ? LocalName : RemoteName;
}

/// <summary>A point-in-time sample of a running transfer.</summary>
public sealed record TransferProgress(long BytesTransferred, long TotalBytes, double BytesPerSecond)
{
    public static readonly TransferProgress Empty = new(0, 0, 0);

    public double Percentage =>
        TotalBytes <= 0 ? 0 : Math.Clamp(BytesTransferred * 100.0 / TotalBytes, 0, 100);

    public TimeSpan? Eta =>
        BytesPerSecond < 1 || TotalBytes <= 0
            ? null
            : TimeSpan.FromSeconds(Math.Max(0, (TotalBytes - BytesTransferred) / BytesPerSecond));

    public string SpeedText => BytesPerSecond <= 0
        ? string.Empty
        : $"{RemoteEntry.FormatSize((long)BytesPerSecond)}/s";
}
