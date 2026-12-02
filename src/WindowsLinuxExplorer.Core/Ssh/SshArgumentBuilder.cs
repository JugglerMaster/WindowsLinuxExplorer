using System.Globalization;
using WindowsLinuxExplorer.Core.Models;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>
/// Builds the shared <c>ssh_config</c> option set used by ssh, sftp and scp so
/// every connection honours the same strict host key policy.
/// </summary>
public static class SshArgumentBuilder
{
    public static void AddConnectionOptions(
        List<string> arguments,
        ConnectionOptions options,
        bool batchMode = true)
    {
        if (!string.IsNullOrWhiteSpace(options.IdentityFile))
        {
            arguments.Add("-i");
            arguments.Add(options.IdentityFile);
            arguments.Add("-o");
            arguments.Add("IdentitiesOnly=yes");
        }

        arguments.Add("-o");
        arguments.Add($"UserKnownHostsFile={options.KnownHostsFile}");
        arguments.Add("-o");
        arguments.Add("GlobalKnownHostsFile=" + (OperatingSystem.IsWindows() ? "NUL" : "/dev/null"));
        arguments.Add("-o");
        arguments.Add("StrictHostKeyChecking=yes");
        arguments.Add("-o");
        arguments.Add("ConnectTimeout=" +
            ((int)Math.Max(1, options.ConnectTimeout.TotalSeconds)).ToString(CultureInfo.InvariantCulture));
        arguments.Add("-o");
        arguments.Add("ServerAliveInterval=30");
        arguments.Add("-o");
        arguments.Add("ServerAliveCountMax=3");
        arguments.Add("-o");
        arguments.Add("LogLevel=ERROR");

        if (batchMode)
        {
            arguments.Add("-o");
            arguments.Add("BatchMode=yes");
        }

        foreach (var extra in options.AdditionalOptions)
        {
            if (string.IsNullOrWhiteSpace(extra))
            {
                continue;
            }

            arguments.Add("-o");
            arguments.Add(extra);
        }
    }

    public static string PortText(ConnectionOptions options) =>
        options.Port.ToString(CultureInfo.InvariantCulture);
}
