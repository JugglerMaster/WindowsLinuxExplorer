using System.Diagnostics;
using WindowsLinuxExplorer.App.Models;
using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.App.Services;

/// <summary>
/// Launches files and folders with the operating system's default handler.
/// No program is hardcoded, so images, PDFs and documents open in their real
/// application (the way a double-click in Explorer behaves).
/// </summary>
public static class FileOpener
{
    private const string TempFolderName = "WindowsLinuxExplorer";
    private static readonly TimeSpan StaleFilesThreshold = TimeSpan.FromHours(24);

    /// <summary>Opens an existing local file with the default handler.</summary>
    public static void OpenLocal(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("The file path is empty.", nameof(filePath));
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("File not found.", filePath);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = filePath,
            UseShellExecute = true,
        });
    }

    /// <summary>
    /// Downloads a remote file to a local temp file and opens it with the
    /// default handler. The temp copy is recreated on each open.
    /// </summary>
    public static async Task OpenRemoteFileAsync(
        ISshBackend backend,
        FileEntry entry,
        CancellationToken cancellationToken = default)
    {
        if (backend is null)
        {
            throw new ArgumentNullException(nameof(backend));
        }

        if (entry is null)
        {
            throw new ArgumentNullException(nameof(entry));
        }

        var tempDir = Path.Combine(Path.GetTempPath(), TempFolderName);
        Directory.CreateDirectory(tempDir);
        SweepStaleFiles(tempDir);

        var destination = Path.Combine(tempDir, entry.Name);

        var request = new TransferRequest
        {
            Direction = TransferDirection.Download,
            LocalPath = destination,
            RemotePath = entry.FullPath,
            Recursive = false,
            Move = false,
        };

        await backend.TransferAsync(request, progress: null, cancellationToken).ConfigureAwait(true);

        if (!File.Exists(destination))
        {
            throw new FileNotFoundException("The remote file could not be copied.", destination);
        }

        OpenLocal(destination);
    }

    /// <summary>Removes copies of remote files that are older than the stale threshold.</summary>
    private static void SweepStaleFiles(string tempDirectory)
    {
        DirectoryInfo directory;
        try
        {
            directory = new DirectoryInfo(tempDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var file in directory.EnumerateFiles())
        {
            try
            {
                if (file.LastWriteTimeUtc < DateTime.UtcNow - StaleFilesThreshold)
                {
                    file.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort cleanup of a single leftover copy.
            }
        }
    }
}
