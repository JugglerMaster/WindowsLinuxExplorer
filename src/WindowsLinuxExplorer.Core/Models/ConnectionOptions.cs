using System.Globalization;
using WindowsLinuxExplorer.Core;

namespace WindowsLinuxExplorer.Core.Models;

/// <summary>
/// Everything needed to reach a host with the OpenSSH command line tools.
/// </summary>
public sealed record ConnectionOptions
{
    public required string Host { get; init; }

    public int Port { get; init; } = 22;

    public required string User { get; init; }

    /// <summary>Path to a private key. When null the ssh-agent / default keys are used.</summary>
    public string? IdentityFile { get; init; }

    /// <summary>Extra <c>-o</c> settings appended verbatim, e.g. <c>ProxyJump=bastion</c>.</summary>
    public IReadOnlyList<string> AdditionalOptions { get; init; } = [];

    public string KnownHostsFile { get; init; } = DefaultPaths.KnownHostsFile;

    public string SshExecutable { get; init; } = DefaultPaths.SshExecutable;

    public string ScpExecutable { get; init; } = DefaultPaths.ScpExecutable;

    public string SftpExecutable { get; init; } = DefaultPaths.SftpExecutable;

    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(15);

    public string UserHost => $"{User}@{Host}";

    /// <summary>Target used as the first field of a known_hosts entry.</summary>
    public string KnownHostsTarget =>
        Port == 22 ? Host : $"[{Host}]:{Port.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>scp remote specification for a path. The path is sent literally (SFTP protocol).</summary>
    public string RemoteSpec(string remotePath) =>
        $"{User}@{Host}:{(string.IsNullOrEmpty(remotePath) ? "." : remotePath)}";

    public string Describe() =>
        Port == 22 ? UserHost : $"{UserHost}:{Port.ToString(CultureInfo.InvariantCulture)}";
}
