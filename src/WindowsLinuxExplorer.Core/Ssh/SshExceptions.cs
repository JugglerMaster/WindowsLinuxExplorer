namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>Base type for failures talking to a remote host.</summary>
public class SshException : Exception
{
    public SshException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>A remote command exited with a non-zero status.</summary>
public sealed class SshCommandException : SshException
{
    public SshCommandException(string operation, int exitCode, string details, Exception? innerException = null)
        : base($"{operation} failed (exit code {exitCode}). {details}".Trim(), innerException)
    {
        Operation = operation;
        ExitCode = exitCode;
        Details = details;
    }

    public string Operation { get; }

    public int ExitCode { get; }

    public string Details { get; }
}

/// <summary>Key authentication was rejected, or no usable key was offered.</summary>
public sealed class SshAuthenticationException : SshException
{
    public SshAuthenticationException(string message, string details)
        : base(message)
    {
        Details = details;
    }

    public string Details { get; }
}

public sealed class SshConnectionException : SshException
{
    public SshConnectionException(string message, string details)
        : base(message)
    {
        Details = details;
    }

    public string Details { get; }
}

/// <summary>The host has no entry in our known_hosts file yet.</summary>
public sealed class HostKeyUnknownException : SshException
{
    public HostKeyUnknownException(string target, IReadOnlyList<HostKeyInfo> keys)
        : base($"The authenticity of host '{target}' has not been established yet.")
    {
        Target = target;
        Keys = keys;
    }

    public string Target { get; }

    public IReadOnlyList<HostKeyInfo> Keys { get; }
}

/// <summary>The server presented a key that differs from the trusted one.</summary>
public sealed class HostKeyMismatchException : SshException
{
    public HostKeyMismatchException(string target, string details)
        : base(
            $"The host key for '{target}' has changed. This can indicate a man-in-the-middle attack. " +
            "The connection was refused.")
    {
        Target = target;
        Details = details;
    }

    public string Target { get; }

    public string Details { get; }
}
