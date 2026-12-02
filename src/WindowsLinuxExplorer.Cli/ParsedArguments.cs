namespace WindowsLinuxExplorer.Cli;

internal sealed class CliUsageException : Exception
{
    public CliUsageException(string message)
        : base(message)
    {
    }
}

internal sealed record ParsedArguments(
    string Command,
    IReadOnlyList<string> Positionals,
    IReadOnlyDictionary<string, string?> Options)
{
    private static readonly HashSet<string> BooleanOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "yes", "json", "recursive", "help",
    };

    public static ParsedArguments Parse(string[] args)
    {
        if (args.Length == 0)
        {
            return new ParsedArguments("help", [], new Dictionary<string, string?>());
        }

        var command = args[0];
        var positionals = new List<string>();
        var options = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        for (var index = 1; index < args.Length; index++)
        {
            var argument = args[index];

            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                positionals.Add(argument);
                continue;
            }

            var body = argument[2..];
            var equals = body.IndexOf('=');
            if (equals >= 0)
            {
                options[body[..equals]] = body[(equals + 1)..];
                continue;
            }

            if (BooleanOptions.Contains(body))
            {
                options[body] = "true";
                continue;
            }

            if (index + 1 >= args.Length)
            {
                throw new CliUsageException($"Option '--{body}' requires a value.");
            }

            options[body] = args[++index];
        }

        return new ParsedArguments(command, positionals, options);
    }

    public string? Get(string name) =>
        Options.TryGetValue(name, out var value) ? value : null;

    public string GetRequired(string name) =>
        Get(name) ?? throw new CliUsageException($"Option '--{name}' is required.");

    public bool Flag(string name) =>
        Options.ContainsKey(name) &&
        !string.Equals(Options[name], "false", StringComparison.OrdinalIgnoreCase);

    public int GetInt(string name, int fallback)
    {
        var raw = Get(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        return int.TryParse(raw, out var value) && value is > 0 and <= 65535
            ? value
            : throw new CliUsageException($"Option '--{name}' must be a TCP port number.");
    }

    public string Positional(int index, string description) =>
        index < Positionals.Count
            ? Positionals[index]
            : throw new CliUsageException($"Missing {description}.");
}
