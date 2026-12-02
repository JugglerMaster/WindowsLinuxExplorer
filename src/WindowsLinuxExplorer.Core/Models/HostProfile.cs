namespace WindowsLinuxExplorer.Core.Models;

/// <summary>A saved connection. Never contains secrets.</summary>
public sealed record HostProfile
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name { get; init; } = string.Empty;

    public string Host { get; init; } = string.Empty;

    public int Port { get; init; } = 22;

    public string User { get; init; } = string.Empty;

    public string? IdentityFile { get; init; }

    /// <summary>Remote directory opened after connecting. Empty means the home directory.</summary>
    public string RemoteStartPath { get; init; } = string.Empty;

    public DateTimeOffset? LastConnectedUtc { get; init; }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Host : Name;

    public string Target => Port == 22 ? $"{User}@{Host}" : $"{User}@{Host}:{Port}";

    public ConnectionOptions ToOptions(string knownHostsFile) => new()
    {
        Host = Host,
        Port = Port,
        User = User,
        IdentityFile = string.IsNullOrWhiteSpace(IdentityFile) ? null : IdentityFile,
        KnownHostsFile = knownHostsFile,
    };
}
