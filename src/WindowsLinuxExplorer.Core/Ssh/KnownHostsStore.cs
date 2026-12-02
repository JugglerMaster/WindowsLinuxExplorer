using System.Security.Cryptography;
using System.Text;
using WindowsLinuxExplorer.Core.Models;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>A host key returned by <c>ssh-keyscan</c>.</summary>
public sealed record HostKeyInfo(
    string Target,
    string KeyType,
    string Base64Key,
    string Fingerprint,
    string RawLine);

/// <summary>
/// Owns the application's known_hosts file. Entries are written unhashed so the
/// app can detect and replace them; the file is not shared with the user's
/// OpenSSH configuration to avoid surprising changes there.
/// </summary>
public sealed class KnownHostsStore
{
    private readonly ProcessRunner _runner;
    private readonly string _filePath;
    private readonly string _keygenPath;
    private readonly string _keyscanPath;

    public KnownHostsStore(
        ProcessRunner runner,
        string? filePath = null,
        string? keygenPath = null,
        string? keyscanPath = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _filePath = filePath ?? DefaultPaths.KnownHostsFile;
        _keygenPath = keygenPath ?? DefaultPaths.SshKeygenExecutable;
        _keyscanPath = keyscanPath ?? DefaultPaths.SshKeyscanExecutable;
    }

    public string FilePath => _filePath;

    public bool HasEntry(string target)
    {
        if (!File.Exists(_filePath))
        {
            return false;
        }

        foreach (var line in File.ReadLines(_filePath))
        {
            var firstToken = GetFirstToken(line);
            if (firstToken is null)
            {
                continue;
            }

            foreach (var candidate in firstToken.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (string.Equals(candidate, target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Fetches the keys a host currently advertises, without trusting them.</summary>
    /// <param name="host">Host name or address.</param>
    /// <param name="port">SSH port.</param>
    /// <param name="user">
    /// Login used only by the fallback probe. Some newer servers offer key exchange
    /// methods that the Windows <c>ssh-keyscan</c> build cannot negotiate; in that
    /// case a plain <c>ssh</c> connection with authentication disabled is used to
    /// read the host key. No password or key material is sent by that probe.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<IReadOnlyList<HostKeyInfo>> ScanAsync(
        string host,
        int port,
        string? user = null,
        CancellationToken cancellationToken = default)
    {
        var arguments = new List<string>
        {
            "-T", "5",
            "-p", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            host,
        };

        var result = await _runner.RunAsync(
            _keyscanPath,
            arguments,
            timeout: TimeSpan.FromSeconds(20),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var keys = ParseScanOutput(result.StandardOutput);

        if (keys.Count == 0 && !string.IsNullOrWhiteSpace(user))
        {
            keys = await ScanWithSshAsync(host, port, user, cancellationToken).ConfigureAwait(false);
        }

        if (keys.Count == 0)
        {
            throw new SshConnectionException(
                $"Could not read the host key of '{host}'.",
                string.IsNullOrWhiteSpace(result.StandardError)
                    ? "ssh-keyscan returned no keys."
                    : result.StandardError.Trim());
        }

        return keys;
    }

    /// <summary>
    /// Reads the host key through <c>ssh</c> with <c>PreferredAuthentications=none</c>
    /// and a throwaway known_hosts file. The key is learned during key exchange;
    /// authentication is never attempted, so no credentials leave the machine.
    /// </summary>
    private async Task<IReadOnlyList<HostKeyInfo>> ScanWithSshAsync(
        string host,
        int port,
        string user,
        CancellationToken cancellationToken)
    {
        var temporary = Path.Combine(
            Path.GetTempPath(),
            $"wlx-hostkey-{Guid.NewGuid():N}");

        try
        {
            var arguments = new List<string>
            {
                "-o", "BatchMode=yes",
                "-o", "StrictHostKeyChecking=no",
                "-o", $"UserKnownHostsFile={temporary}",
                "-o", "HashKnownHosts=no",
                "-o", "PreferredAuthentications=none",
                "-o", "ConnectTimeout=10",
            };

            if (port != 22)
            {
                arguments.Add("-p");
                arguments.Add(port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            arguments.Add($"{user}@{host}");
            arguments.Add("true");

            await _runner.RunAsync(
                DefaultPaths.SshExecutable,
                arguments,
                timeout: TimeSpan.FromSeconds(25),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            if (!File.Exists(temporary))
            {
                return [];
            }

            var lines = await File.ReadAllLinesAsync(temporary, cancellationToken).ConfigureAwait(false);
            return ParseScanOutput(string.Join('\n', lines));
        }
        catch (Exception ex) when (ex is SshException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
        finally
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A stray temp file is harmless.
            }
        }
    }

    public static IReadOnlyList<HostKeyInfo> ParseScanOutput(string output)
    {
        var keys = new Dictionary<string, HostKeyInfo>(StringComparer.Ordinal);

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3)
            {
                continue;
            }

            var target = fields[0];
            var keyType = fields[1];
            var base64 = fields[2];
            string fingerprint;
            try
            {
                fingerprint = ComputeFingerprint(base64);
            }
            catch (FormatException)
            {
                continue;
            }

            var info = new HostKeyInfo(target, keyType, base64, fingerprint, $"{target} {keyType} {base64}");
            keys[$"{target}|{keyType}"] = info;
        }

        return keys.Values.ToList();
    }

    /// <summary>Replaces any existing entry for the key targets and appends the new keys.</summary>
    public async Task TrustAsync(IEnumerable<HostKeyInfo> keys, CancellationToken cancellationToken = default)
    {
        var incoming = keys.ToList();
        if (incoming.Count == 0)
        {
            return;
        }

        var targets = incoming.Select(k => k.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing = new List<string>();

        if (File.Exists(_filePath))
        {
            foreach (var line in await File.ReadAllLinesAsync(_filePath, cancellationToken).ConfigureAwait(false))
            {
                var firstToken = GetFirstToken(line);
                var matchesTarget = firstToken is not null &&
                    firstToken.Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Any(candidate => targets.Contains(candidate));

                if (!matchesTarget)
                {
                    existing.Add(line);
                }
            }
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        }

        existing.AddRange(incoming.Select(k => k.RawLine));
        await File.WriteAllLinesAsync(
            _filePath,
            existing.Where(l => l.Length > 0),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            cancellationToken).ConfigureAwait(false);
    }

    public static string ComputeFingerprint(string base64Key)
    {
        var blob = Convert.FromBase64String(base64Key);
        var hash = SHA256.HashData(blob);
        return "SHA256:" + Convert.ToBase64String(hash).TrimEnd('=');
    }

    private static string? GetFirstToken(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith('#'))
        {
            return null;
        }

        var index = trimmed.IndexOfAny([' ', '\t']);
        return index < 0 ? trimmed : trimmed[..index];
    }
}
