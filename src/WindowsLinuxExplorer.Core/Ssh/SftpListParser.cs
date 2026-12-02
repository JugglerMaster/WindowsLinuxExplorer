using System.Text.RegularExpressions;
using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Remote;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>
/// Parses the output of <c>sftp</c>'s <c>ls -l</c>, which is the server supplied
/// long name in classic <c>ls -l</c> form.
/// </summary>
public static partial class SftpListParser
{
    // Windows' sftp client prints "?" for the remote link count and masks the
    // group/world permission bits as "******" (Windows has no such concept).
    // Both forms are valid input for a listing.
    [GeneratedRegex(
        @"^(?<type>[-dlbcps])(?<perm>[rwxsStT-]{3}(?:[rwxsStT-]{6}|\*{6}))(?:[+@.])?\s+(?<links>\d+|\?)\s+(?<owner>\S+)\s+(?<group>\S+)\s+(?<size>\d+)\s+(?<month>[A-Za-z]{3})\s+(?<day>\d{1,2})\s+(?<stamp>\d{1,2}:\d{2}|\d{4}) (?<name>.+)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex EntryPattern();

    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Jan"] = 1, ["Feb"] = 2, ["Mar"] = 3, ["Apr"] = 4, ["May"] = 5, ["Jun"] = 6,
        ["Jul"] = 7, ["Aug"] = 8, ["Sep"] = 9, ["Oct"] = 10, ["Nov"] = 11, ["Dec"] = 12,
    };

    public static IReadOnlyList<RemoteEntry> ParseDirectory(string output, string directoryPath)
    {
        var entries = new List<RemoteEntry>();

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.Length == 0)
            {
                continue;
            }

            var entry = TryParseLine(line, directoryPath);
            if (entry is null || entry.Name is "." or "..")
            {
                continue;
            }

            entries.Add(entry);
        }

        return entries;
    }

    public static RemoteEntry? TryParseLine(string line, string directoryPath)
    {
        var match = EntryPattern().Match(line);
        if (!match.Success)
        {
            return null;
        }

        var typeChar = match.Groups["type"].Value[0];
        var type = typeChar switch
        {
            'd' => RemoteEntryType.Directory,
            '-' => RemoteEntryType.File,
            'l' => RemoteEntryType.Symlink,
            _ => RemoteEntryType.Other,
        };

        var permissions = match.Groups["perm"].Value;
        var name = StripDirectoryPath(match.Groups["name"].Value, directoryPath);
        string? linkTarget = null;

        if (type == RemoteEntryType.Symlink)
        {
            var arrow = name.IndexOf(" -> ", StringComparison.Ordinal);
            if (arrow >= 0)
            {
                linkTarget = name[(arrow + 4)..];
                name = name[..arrow];
            }
        }

        if (name.Length == 0)
        {
            return null;
        }

        long.TryParse(match.Groups["size"].Value, out var size);

        int? mode = null;
        try
        {
            mode = UnixMode.ParseSymbolic(permissions);
        }
        catch (FormatException)
        {
            // Leave the numeric mode unknown rather than losing the entry.
        }

        return new RemoteEntry
        {
            Name = name,
            FullPath = RemotePath.Combine(directoryPath, name),
            Type = type,
            Size = size,
            Modified = ParseTimestamp(match.Groups["month"].Value, match.Groups["day"].Value, match.Groups["stamp"].Value),
            Permissions = permissions,
            Mode = mode,
            Owner = match.Groups["owner"].Value,
            Group = match.Groups["group"].Value,
            LinkTarget = linkTarget,
        };
    }

    /// <summary>
    /// Listing an absolute path makes the Windows sftp client print each entry
    /// as a full path. Keep the entry name relative to the directory being
    /// listed so the UI and <see cref="RemotePath.Combine"/> behave predictably.
    /// </summary>
    private static string StripDirectoryPath(string name, string directoryPath)
    {
        if (string.IsNullOrEmpty(directoryPath) || directoryPath == ".")
        {
            return name;
        }

        var prefix = directoryPath.TrimEnd('/');
        if (prefix.Length == 0)
        {
            return name.StartsWith('/') ? name[1..] : name;
        }

        if (name.Length > prefix.Length &&
            name.StartsWith(prefix, StringComparison.Ordinal) &&
            name[prefix.Length] == '/')
        {
            return name[(prefix.Length + 1)..];
        }

        return name;
    }

    private static DateTime? ParseTimestamp(string month, string day, string stamp)
    {
        if (!Months.TryGetValue(month, out var monthNumber) ||
            !int.TryParse(day, out var dayNumber))
        {
            return null;
        }

        try
        {
            if (stamp.Contains(':', StringComparison.Ordinal))
            {
                var parts = stamp.Split(':');
                var hour = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
                var minute = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                var year = DateTime.Now.Year;
                var value = new DateTime(year, monthNumber, dayNumber, hour, minute, 0, DateTimeKind.Unspecified);

                // A timestamp more than a day in the future belongs to last year.
                if (value > DateTime.Now.AddDays(1))
                {
                    value = value.AddYears(-1);
                }

                return value;
            }

            var explicitYear = int.Parse(stamp, System.Globalization.CultureInfo.InvariantCulture);
            return new DateTime(explicitYear, monthNumber, dayNumber, 0, 0, 0, DateTimeKind.Unspecified);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
