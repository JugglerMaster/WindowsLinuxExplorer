namespace WindowsLinuxExplorer.Core;

/// <summary>
/// Well-known locations and the resolution of the bundled Windows OpenSSH tools.
/// Every remote operation in the app goes through these binaries.
/// </summary>
public static class DefaultPaths
{
    public const string AppFolderName = "WindowsLinuxExplorer";

    public static string AppDataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        AppFolderName);

    public static string ProfilesFile => Path.Combine(AppDataDirectory, "profiles.json");

    public static string KnownHostsFile => Path.Combine(AppDataDirectory, "known_hosts");

    public static string LogDirectory => Path.Combine(AppDataDirectory, "logs");

    public static string LogFile => Path.Combine(LogDirectory, "app.log");
    public static string SettingsFile => Path.Combine(AppDataDirectory, "settings.json");

    public static string OpenSshDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "OpenSSH");

    public static string SshExecutable => Resolve("ssh");

    public static string ScpExecutable => Resolve("scp");

    public static string SftpExecutable => Resolve("sftp");

    public static string SshKeygenExecutable => Resolve("ssh-keygen");

    public static string SshKeyscanExecutable => Resolve("ssh-keyscan");

    /// <summary>
    /// Returns the full path of a Windows OpenSSH tool, falling back to PATH
    /// lookup when the System32 copy is missing.
    /// </summary>
    public static string Resolve(string tool, string? overridePath = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        var exe = Path.Combine(OpenSshDirectory, tool + ".exe");
        return File.Exists(exe) ? exe : tool;
    }

    public static void EnsureAppDataDirectory() => Directory.CreateDirectory(AppDataDirectory);
}
