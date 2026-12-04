using System.Text.Json;

namespace WindowsLinuxExplorer.Core.Storage;

/// <summary>Persists small user preferences (e.g. the hidden-files visibility toggle) as JSON in the per-user app data directory.</summary>
public sealed class SettingsStore
{
    private sealed class SettingsState
    {
        public bool ShowHidden { get; set; } = true;
    }

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private readonly string _filePath;

    public SettingsStore(string? filePath = null)
    {
        _filePath = filePath ?? DefaultPaths.SettingsFile;
    }

    public string FilePath => _filePath;

    /// <summary>Loads the saved hidden-files visibility toggle. Defaults to true when the file is missing or invalid.</summary>
    public async Task<bool> LoadShowHiddenAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return true;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var state = await JsonSerializer
                .DeserializeAsync<SettingsState>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);

            return state?.ShowHidden ?? true;
        }
        catch (JsonException)
        {
            return true;
        }
    }

    public async Task SaveShowHiddenAsync(bool showHidden, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = _filePath + ".tmp";

        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer
                .SerializeAsync(stream, new SettingsState { ShowHidden = showHidden }, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);
        }

        File.Move(temporaryPath, _filePath, overwrite: true);
    }
}
