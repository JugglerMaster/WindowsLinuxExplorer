using System.Globalization;
using System.Text.Json;
using WindowsLinuxExplorer.Core;
using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Ssh;
using WindowsLinuxExplorer.Core.Transfers;

namespace WindowsLinuxExplorer.Cli;

/// <summary>
/// Headless harness for the SSH engine. This exists so browsing and transfers
/// can be validated against a real host before any UI is involved.
/// </summary>
internal static class CliApplication
{
    private const int ExitOk = 0;
    private const int ExitFailure = 1;
    private const int ExitUsage = 2;
    private const int ExitHostKeyUnknown = 3;
    private const int ExitAuth = 4;

    public static async Task<int> RunAsync(string[] args)
    {
        ParsedArguments parsed;
        try
        {
            parsed = ParsedArguments.Parse(args);
        }
        catch (CliUsageException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return ExitUsage;
        }

        if (parsed.Command is "help" or "-h" or "--help" or "/?")
        {
            PrintUsage();
            return ExitOk;
        }

        try
        {
            return parsed.Command switch
            {
                "scan" => await ScanAsync(parsed).ConfigureAwait(false),
                "trust" => await TrustAsync(parsed).ConfigureAwait(false),
                "test" => await TestAsync(parsed).ConfigureAwait(false),
                "ls" => await ListAsync(parsed).ConfigureAwait(false),
                "stat" => await StatAsync(parsed).ConfigureAwait(false),
                "mkdir" => await MkdirAsync(parsed).ConfigureAwait(false),
                "mv" => await MoveAsync(parsed).ConfigureAwait(false),
                "rm" => await DeleteAsync(parsed).ConfigureAwait(false),
                "chmod" => await ChmodAsync(parsed).ConfigureAwait(false),
                "get" => await GetAsync(parsed).ConfigureAwait(false),
                "put" => await PutAsync(parsed).ConfigureAwait(false),
                _ => UnknownCommand(parsed.Command),
            };
        }
        catch (CliUsageException ex)
        {
            Console.Error.WriteLine(ex.Message);
            PrintUsage();
            return ExitUsage;
        }
        catch (HostKeyUnknownException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("The host presented these keys:");
            foreach (var key in ex.Keys)
            {
                Console.Error.WriteLine($"  {key.KeyType,-20} {key.Fingerprint}");
            }

            Console.Error.WriteLine(
                $"Run 'wlx trust --host {ex.Target}' to trust the key, or connect once with ssh to verify it.");
            return ExitHostKeyUnknown;
        }
        catch (SshAuthenticationException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine(ex.Details);
            return ExitAuth;
        }
        catch (SshException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return ExitFailure;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine(ex.Message);
            return ExitFailure;
        }
    }

    private static async Task<int> ScanAsync(ParsedArguments parsed)
    {
        var host = parsed.GetRequired("host");
        var port = parsed.GetInt("port", 22);
        var store = CreateKnownHostsStore(parsed);
        var keys = await store.ScanAsync(host, port, parsed.Get("user")).ConfigureAwait(false);

        if (parsed.Flag("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(keys, JsonOptions));
            return ExitOk;
        }

        Console.WriteLine($"Host keys for {(port == 22 ? host : $"{host}:{port}")}:");
        foreach (var key in keys)
        {
            Console.WriteLine($"  {key.KeyType,-20} {key.Fingerprint}");
        }

        Console.WriteLine();
        Console.WriteLine("Compare these fingerprints with the server administrator before trusting them.");
        return ExitOk;
    }

    private static async Task<int> TrustAsync(ParsedArguments parsed)
    {
        var host = parsed.GetRequired("host");
        var port = parsed.GetInt("port", 22);
        var store = CreateKnownHostsStore(parsed);
        var keys = await store.ScanAsync(host, port, parsed.Get("user")).ConfigureAwait(false);

        Console.WriteLine("About to trust:");
        foreach (var key in keys)
        {
            Console.WriteLine($"  {key.KeyType,-20} {key.Fingerprint}");
        }

        if (!parsed.Flag("yes"))
        {
            Console.Write("Trust these keys? [y/N] ");
            var answer = Console.ReadLine();
            if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Not trusted.");
                return ExitFailure;
            }
        }

        await store.TrustAsync(keys).ConfigureAwait(false);
        Console.WriteLine($"Trusted. Keys stored in {store.FilePath}");
        return ExitOk;
    }

    private static async Task<int> TestAsync(ParsedArguments parsed)
    {
        var (backend, options) = CreateBackend(parsed);
        var session = await backend.ConnectAsync().ConfigureAwait(false);
        Console.WriteLine($"Connected to {options.Describe()}");
        Console.WriteLine($"Home: {session.HomePath}");
        return ExitOk;
    }

    private static async Task<int> ListAsync(ParsedArguments parsed)
    {
        var (backend, _) = CreateBackend(parsed);
        await backend.ConnectAsync().ConfigureAwait(false);
        var path = parsed.Positionals.Count > 0 ? parsed.Positionals[0] : backend.HomePath;
        var entries = await backend.ListAsync(path).ConfigureAwait(false);

        if (parsed.Flag("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(entries, JsonOptions));
            return ExitOk;
        }

        foreach (var entry in entries.OrderByDescending(e => e.IsDirectory).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            var type = entry.Type switch
            {
                RemoteEntryType.Directory => "d",
                RemoteEntryType.Symlink => "l",
                RemoteEntryType.Other => "?",
                _ => "-",
            };

            var target = entry.LinkTarget is null ? string.Empty : $" -> {entry.LinkTarget}";
            var modified = entry.Modified?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? " ".PadRight(16);
            Console.WriteLine(
                $"{type}{entry.Permissions} {entry.Size,12} {modified} {entry.Name}{target}");
        }

        return ExitOk;
    }

    private static async Task<int> StatAsync(ParsedArguments parsed)
    {
        var (backend, _) = CreateBackend(parsed);
        await backend.ConnectAsync().ConfigureAwait(false);
        var entry = await backend.StatAsync(parsed.Positional(0, "remote path")).ConfigureAwait(false);

        if (entry is null)
        {
            Console.Error.WriteLine("Not found.");
            return ExitFailure;
        }

        if (parsed.Flag("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(entry, JsonOptions));
            return ExitOk;
        }

        var mode = entry.Mode is { } value ? UnixMode.ToOctal(value) : "unknown";
        Console.WriteLine($"{entry.Name} {entry.Type} mode={mode} size={entry.Size} modified={entry.Modified:u}");
        return ExitOk;
    }

    private static async Task<int> MkdirAsync(ParsedArguments parsed)
    {
        var (backend, _) = CreateBackend(parsed);
        await backend.ConnectAsync().ConfigureAwait(false);
        await backend.CreateDirectoryAsync(parsed.Positional(0, "remote directory")).ConfigureAwait(false);
        Console.WriteLine("Created.");
        return ExitOk;
    }

    private static async Task<int> MoveAsync(ParsedArguments parsed)
    {
        var (backend, _) = CreateBackend(parsed);
        await backend.ConnectAsync().ConfigureAwait(false);
        await backend
            .RenameAsync(parsed.Positional(0, "remote source"), parsed.Positional(1, "remote destination"))
            .ConfigureAwait(false);
        Console.WriteLine("Renamed.");
        return ExitOk;
    }

    private static async Task<int> DeleteAsync(ParsedArguments parsed)
    {
        var (backend, _) = CreateBackend(parsed);
        await backend.ConnectAsync().ConfigureAwait(false);
        await backend
            .DeleteAsync(parsed.Positional(0, "remote path"), parsed.Flag("recursive"))
            .ConfigureAwait(false);
        Console.WriteLine("Deleted.");
        return ExitOk;
    }

    private static async Task<int> ChmodAsync(ParsedArguments parsed)
    {
        var (backend, _) = CreateBackend(parsed);
        var mode = UnixMode.ParseOctal(parsed.Positional(0, "octal mode"));
        await backend.ConnectAsync().ConfigureAwait(false);
        await backend.SetPermissionsAsync(parsed.Positional(1, "remote path"), mode).ConfigureAwait(false);
        Console.WriteLine($"Mode set to {UnixMode.ToOctal(mode)}.");
        return ExitOk;
    }

    private static async Task<int> GetAsync(ParsedArguments parsed)
    {
        var (backend, _) = CreateBackend(parsed);
        var remote = parsed.Positional(0, "remote path");
        var local = parsed.Positional(1, "local path");
        await backend.ConnectAsync().ConfigureAwait(false);

        var request = new TransferRequest
        {
            Direction = TransferDirection.Download,
            RemotePath = remote,
            LocalPath = local,
            Recursive = parsed.Flag("recursive") || remote.EndsWith('/'),
        };

        await RunTransferAsync(backend, request).ConfigureAwait(false);
        return ExitOk;
    }

    private static async Task<int> PutAsync(ParsedArguments parsed)
    {
        var (backend, _) = CreateBackend(parsed);
        var local = parsed.Positional(0, "local path");
        var remote = parsed.Positional(1, "remote path");
        await backend.ConnectAsync().ConfigureAwait(false);

        var request = new TransferRequest
        {
            Direction = TransferDirection.Upload,
            LocalPath = local,
            RemotePath = remote,
            Recursive = parsed.Flag("recursive") || Directory.Exists(local),
        };

        await RunTransferAsync(backend, request).ConfigureAwait(false);
        return ExitOk;
    }

    private static async Task RunTransferAsync(ISshBackend backend, TransferRequest request)
    {
        var lastReport = DateTime.MinValue;
        var progress = new Progress<TransferProgress>(value =>
        {
            if (DateTime.UtcNow - lastReport < TimeSpan.FromMilliseconds(250) &&
                value.Percentage < 100 &&
                value.Percentage > 0)
            {
                return;
            }

            lastReport = DateTime.UtcNow;
            var percent = value.TotalBytes > 0 ? $"{value.Percentage,6:0.0}%" : "   ??? ";
            Console.Write($"\r{request.DisplayName} {percent} {value.SpeedText,-12}");
        });

        await backend.TransferAsync(request, progress).ConfigureAwait(false);
        Console.WriteLine();
        Console.WriteLine("Transfer complete.");
    }

    private static (OpenSshBackend Backend, ConnectionOptions Options) CreateBackend(ParsedArguments parsed)
    {
        var host = parsed.GetRequired("host");
        var user = parsed.GetRequired("user");
        var port = parsed.GetInt("port", 22);
        var keyFile = parsed.Get("key");
        var knownHosts = KnownHostsPath(parsed);

        if (keyFile is not null && !File.Exists(keyFile))
        {
            throw new CliUsageException($"Identity file '{keyFile}' does not exist.");
        }

        var options = new ConnectionOptions
        {
            Host = host,
            Port = port,
            User = user,
            IdentityFile = keyFile,
            KnownHostsFile = knownHosts,
        };

        var runner = new ProcessRunner();
        var store = new KnownHostsStore(runner, knownHosts);
        return (new OpenSshBackend(options, store, runner), options);
    }

    private static KnownHostsStore CreateKnownHostsStore(ParsedArguments parsed) =>
        new(new ProcessRunner(), KnownHostsPath(parsed));

    private static string KnownHostsPath(ParsedArguments parsed) =>
        parsed.Get("known-hosts") ??
        Environment.GetEnvironmentVariable("WLX_KNOWN_HOSTS") ??
        DefaultPaths.KnownHostsFile;

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'.");
        PrintUsage();
        return ExitUsage;
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            """
            wlx - Windows Linux Explorer command line harness

            Usage:
              wlx <command> [arguments] --host <host> --user <user> [options]

            Commands:
              scan  <host>              Show the host key fingerprints (no connection)
              trust <host>              Scan and trust the host key
              test                      Verify authentication, print the home directory
              ls    [path]              List a remote directory
              stat  <path>              Show a single entry
              mkdir <path>              Create a remote directory
              mv    <from> <to>         Rename or move
              rm    <path> [--recursive] Delete
              chmod <octal> <path>      Change permissions
              get   <remote> <local> [--recursive]  Download
              put   <local> <remote> [--recursive]  Upload

            Options:
              --host <host>             Host name or IP (required for remote commands)
              --user <user>             Login user (required for remote commands)
              --port <n>                SSH port (default 22)
              --key <path>              Private key file; omit to use ssh-agent
              --known-hosts <path>      Override the known_hosts file
              --yes                     Skip the trust confirmation prompt
              --json                    Machine-readable output
              --recursive               Copy directories recursively

            Environment:
              WLX_KNOWN_HOSTS           Default known_hosts override
            """);
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };
}
