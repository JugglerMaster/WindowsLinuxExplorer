namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>
/// Converts between the symbolic permissions printed by <c>sftp ls -l</c>,
/// the numeric mode used by <c>chmod</c> and <see cref="UnixFileMode"/>.
/// The numeric layout of UnixFileMode matches POSIX mode bits exactly.
/// </summary>
public static class UnixMode
{
    private const int SetUserId = 0b100_000_000_000;   // 0o4000
    private const int SetGroupId = 0b010_000_000_000;  // 0o2000
    private const int Sticky = 0b001_000_000_000;      // 0o1000

    /// <summary>Parses a nine-character rwx string such as <c>rwxr-xr-x</c>.</summary>
    public static int ParseSymbolic(string permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        if (permissions.Length < 9)
        {
            throw new FormatException($"Invalid permission string '{permissions}'.");
        }

        var mode = 0;
        for (var index = 0; index < 9; index++)
        {
            var ch = permissions[index];
            if (ch is not ('r' or 'w' or 'x' or 's' or 'S' or 't' or 'T' or '-'))
            {
                // Masked bits ("******") from the Windows sftp client must not be
                // mistaken for real permissions; callers fall back to unknown.
                throw new FormatException($"Unsupported permission character '{ch}' in '{permissions}'.");
            }

            var hasExecuteBit = ch is not ('-' or 'S' or 'T');

            if (hasExecuteBit)
            {
                mode |= 1 << (8 - index);
            }

            switch (ch)
            {
                case 's' or 'S' when index == 2:
                    mode |= SetUserId;
                    break;
                case 's' or 'S' when index == 5:
                    mode |= SetGroupId;
                    break;
                case 't' or 'T' when index == 8:
                    mode |= Sticky;
                    break;
            }
        }

        return mode;
    }

    /// <summary>Renders a numeric mode as the four-digit octal string chmod expects, e.g. 0755.</summary>
    public static string ToOctal(int mode) => Convert.ToString(mode & 0xFFF, 8).PadLeft(4, '0');

    /// <summary>Parses an octal string such as 0755 or 755.</summary>
    public static int ParseOctal(string octal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(octal);
        var trimmed = octal.Trim();
        if (trimmed.StartsWith("0o", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[2..];
        }

        if (trimmed.Length == 0 || trimmed.Length > 4 ||
            trimmed.Any(c => c is < '0' or > '7'))
        {
            throw new FormatException($"'{octal}' is not a valid octal permission mode.");
        }

        return Convert.ToInt32(trimmed, 8);
    }

    /// <summary>Renders a numeric mode as an ls-style permission string.</summary>
    public static string ToSymbolic(int mode)
    {
        Span<char> chars = stackalloc char[9];
        for (var index = 0; index < 9; index++)
        {
            var position = 8 - index;
            chars[index] = (mode & (1 << position)) != 0
                ? position switch
                {
                    8 or 5 or 2 => 'r',
                    7 or 4 or 1 => 'w',
                    _ => 'x',
                }
                : '-';
        }

        if ((mode & SetUserId) != 0)
        {
            chars[2] = chars[2] == 'x' ? 's' : 'S';
        }

        if ((mode & SetGroupId) != 0)
        {
            chars[5] = chars[5] == 'x' ? 's' : 'S';
        }

        if ((mode & Sticky) != 0)
        {
            chars[8] = chars[8] == 'x' ? 't' : 'T';
        }

        return new string(chars);
    }

    public static UnixFileMode ToFileMode(int mode) => (UnixFileMode)(mode & 0xFFF);
}
