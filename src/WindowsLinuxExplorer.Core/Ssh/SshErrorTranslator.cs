using WindowsLinuxExplorer.Core.Models;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>
/// Converts an OpenSSH process failure into an actionable, typed exception.
/// </summary>
public static class SshErrorTranslator
{
    public static Exception Translate(ProcessResult result, ConnectionOptions options, string operation)
    {
        var details = BuildDetails(result);
        var text = details.ToLowerInvariant();

        if (result.TimedOut || text.Contains("operation timed out") || text.Contains("connection timed out"))
        {
            return new SshConnectionException(
                $"Connecting to {options.Describe()} timed out. Check the host, port and network.",
                details);
        }

        if (text.Contains("could not resolve hostname") || text.Contains("name or service not known"))
        {
            return new SshConnectionException(
                $"The host name '{options.Host}' could not be resolved.",
                details);
        }

        if (text.Contains("connection refused"))
        {
            return new SshConnectionException(
                $"The host {options.Host} refused the connection on port {options.Port}. Is sshd running?",
                details);
        }

        if (text.Contains("no route to host") || text.Contains("network is unreachable"))
        {
            return new SshConnectionException(
                $"The host {options.Host} is not reachable from this machine.",
                details);
        }

        if (text.Contains("host key verification failed") ||
            text.Contains("remote host identification has changed"))
        {
            return new HostKeyMismatchException(options.KnownHostsTarget, details);
        }

        if (text.Contains("permission denied (publickey") ||
            text.Contains("no more authentication methods") ||
            text.Contains("could not open a connection to your authentication agent") ||
            text.Contains("no such identity") ||
            text.Contains("bad permissions"))
        {
            return new SshAuthenticationException(
                $"Key authentication to {options.Describe()} failed. Verify the user name, " +
                "that the public key is in ~/.ssh/authorized_keys on the server, and that the key is loaded in ssh-agent.",
                details);
        }

        if (text.Contains("no such file or directory") ||
            text.Contains("no such file") ||
            text.Contains("couldn't stat remote file") ||
            text.Contains("not found") ||
            text.Contains("permission denied"))
        {
            return new SshCommandException(operation, result.ExitCode, details);
        }

        return new SshCommandException(
            operation,
            result.ExitCode,
            details.Length == 0 ? "The command produced no error output." : details);
    }

    private static string BuildDetails(ProcessResult result)
    {
        var parts = new[] { result.StandardError, result.StandardOutput }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => part.Trim());

        var details = string.Join(Environment.NewLine, parts);
        if (result.TimedOut)
        {
            details = details.Length == 0
                ? "The operation timed out."
                : details + Environment.NewLine + "The operation timed out.";
        }

        return details;
    }
}
