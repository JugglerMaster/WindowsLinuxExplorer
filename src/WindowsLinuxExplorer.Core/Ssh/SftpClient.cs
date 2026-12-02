using System.Text;
using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Remote;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>
/// Runs batched sftp commands over a single connection. Windows OpenSSH has no
/// control master, so grouping commands into one <c>sftp -b -</c> invocation is
/// how repeated round trips (and handshakes) are avoided.
/// </summary>
public sealed class SftpClient
{
    private readonly ConnectionOptions _options;
    private readonly ProcessRunner _runner;

    public SftpClient(ConnectionOptions options, ProcessRunner runner)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    public ConnectionOptions Options => _options;

    public IReadOnlyList<string> BuildArguments()
    {
        var arguments = new List<string> { "-b", "-" };

        if (_options.Port != 22)
        {
            arguments.Add("-P");
            arguments.Add(SshArgumentBuilder.PortText(_options));
        }

        SshArgumentBuilder.AddConnectionOptions(arguments, _options);
        arguments.Add(_options.UserHost);
        return arguments;
    }

    public async Task<ProcessResult> RunScriptAsync(
        IEnumerable<string> commands,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var script = string.Join('\n', commands);
        if (!script.EndsWith('\n'))
        {
            script += "\n";
        }

        return await _runner.RunAsync(
            _options.SftpExecutable,
            BuildArguments(),
            standardInput: script,
            timeout: timeout ?? TimeSpan.FromSeconds(45),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a single sftp command with a quoted path argument.</summary>
    public Task<ProcessResult> RunPathCommandAsync(
        string command,
        string path,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        RunScriptAsync([command + " " + Quote(path)], timeout, cancellationToken);

    public static IReadOnlyList<string> OutputLines(ProcessResult result) =>
        result.StandardOutput
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .ToList();

    /// <summary>
    /// Quotes a remote path for sftp's argv parser: wrap in double quotes and
    /// backslash-escape backslashes and double quotes.
    /// </summary>
    public static string Quote(string path)
    {
        RemotePath.EnsureSafeSegment(path);

        var builder = new StringBuilder(path.Length + 2);
        builder.Append('"');
        foreach (var ch in path)
        {
            if (ch is '\\' or '"')
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        builder.Append('"');
        return builder.ToString();
    }

    public static string JoinScript(IEnumerable<string> commands) => string.Join('\n', commands) + "\n";
}
