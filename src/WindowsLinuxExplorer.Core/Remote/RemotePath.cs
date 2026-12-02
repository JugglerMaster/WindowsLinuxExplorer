namespace WindowsLinuxExplorer.Core.Remote;

/// <summary>
/// POSIX path helpers. Remote paths are always forward-slash and may not be
/// combined with <see cref="System.IO.Path"/>.
/// </summary>
public static class RemotePath
{
    public const char Separator = '/';

    /// <summary>
    /// Collapses duplicate separators and resolves <c>.</c> and <c>..</c> lexically.
    /// Always returns an absolute path when the input is absolute, otherwise relative.
    /// </summary>
    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }

        path = path.Replace('\\', '/');
        var isAbsolute = path.StartsWith('/');
        var segments = new List<string>();

        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count > 0 && segments[^1] != "..")
                {
                    segments.RemoveAt(segments.Count - 1);
                }
                else if (!isAbsolute)
                {
                    segments.Add("..");
                }

                continue;
            }

            segments.Add(segment);
        }

        var joined = string.Join(Separator, segments);
        if (isAbsolute)
        {
            return Separator + joined;
        }

        return joined;
    }

    /// <summary>Returns <paramref name="name"/> resolved inside <paramref name="parent"/>.</summary>
    public static string Combine(string parent, string name)
    {
        EnsureSafeSegment(name);

        if (name.StartsWith('/'))
        {
            return Normalize(name);
        }

        if (string.IsNullOrEmpty(parent) || parent == "/")
        {
            return Separator + name;
        }

        return Normalize(parent.TrimEnd('/') + Separator + name);
    }

    public static string GetParent(string path)
    {
        var normalized = Normalize(path);
        if (normalized == "/")
        {
            return "/";
        }

        var index = normalized.LastIndexOf(Separator);
        return index <= 0 ? "/" : normalized[..index];
    }

    public static string GetName(string path)
    {
        var normalized = Normalize(path);
        if (normalized == "/")
        {
            return "/";
        }

        var index = normalized.LastIndexOf(Separator);
        return index < 0 ? normalized : normalized[(index + 1)..];
    }

    /// <summary>Joins a base directory with a possibly multi-segment relative path.</summary>
    public static string Join(string parent, string child)
    {
        EnsureSafeSegment(child);
        return Normalize(parent.TrimEnd('/') + Separator + child.TrimStart('/'));
    }

    public static bool IsRoot(string path) => Normalize(path) == "/";

    /// <summary>
    /// True when the path is inside (or equal to) <paramref name="root"/>.
    /// Used to refuse destructive operations above a connection's start directory.
    /// </summary>
    public static bool IsWithin(string root, string path)
    {
        var normalizedRoot = Normalize(root);
        var normalizedPath = Normalize(path);
        if (normalizedRoot == "/")
        {
            return true;
        }

        return normalizedPath == normalizedRoot ||
               normalizedPath.StartsWith(normalizedRoot + Separator, StringComparison.Ordinal);
    }

    /// <summary>
    /// Rejects segments the OpenSSH tools cannot handle safely (newlines, NUL)
    /// and empty segments.
    /// </summary>
    public static void EnsureSafeSegment(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new ArgumentException("Path segment must not be empty.", nameof(value));
        }

        foreach (var ch in value)
        {
            if (ch is '\0' or '\r' or '\n')
            {
                throw new ArgumentException(
                    "Remote paths containing newlines or NUL characters are not supported.",
                    nameof(value));
            }
        }
    }
}
