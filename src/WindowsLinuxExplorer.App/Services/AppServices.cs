using WindowsLinuxExplorer.Core;
using WindowsLinuxExplorer.Core.Ssh;
using WindowsLinuxExplorer.Core.Storage;
using WindowsLinuxExplorer.Core.Transfers;

namespace WindowsLinuxExplorer.App.Services;

/// <summary>Process-wide singletons for the app.</summary>
public static class AppServices
{
    public static ProcessRunner Runner { get; } = new();

    public static KnownHostsStore KnownHosts { get; } = new(Runner);

    public static ProfileStore Profiles { get; } = new();

    public static TransferQueue Transfers { get; } = new(maxConcurrency: 2);

    public static SettingsStore Settings { get; } = new();

    public static string AppDataDirectory => DefaultPaths.AppDataDirectory;
}
