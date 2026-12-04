using System.Text.Json;

namespace WindowsLinuxExplorer.Core.Storage;

/// <summary>Persists small user preferences as JSON in the per-user app data directory.</summary>
public sealed class SettingsStore
{
    private sealed class SettingsState
    {
        public bool? ShowHiddenLocal { get; set; }

        public bool? ShowHiddenRemote { get; set; }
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

    /// <summary>Loads the saved hidden-files visibility toggle for the local pane. Defaults to true when the file is missing or invalid.</summary>
    public async Task<bool> LoadShowHiddenLocalAsync(CancellationToken cancellationToken = default)
    {
        var state = await LoadStateAsync(cancellationToken).ConfigureAwait(false);
        return state?.ShowHiddenLocal ?? true;
    }

    /// <summary>Loads the saved hidden-files visibility toggle for the remote pane. Defaults to true when the file is missing or invalid.</summary>
    public async Task<bool> LoadShowHiddenRemoteAsync(CancellationToken cancellationToken = default)
    {
        var state = await LoadStateAsync(cancellationToken).ConfigureAwait(false);
        return state?.ShowHiddenRemote ?? true;
    }

    public async Task SaveShowHiddenLocalAsync(bool showHidden, CancellationToken cancellationToken = default)
    {
        var state = await LoadStateAsync(cancellationToken).ConfigureAwait(false) ?? new SettingsState();
        state.ShowHiddenLocal = showHidden;
        await SaveStateAsync(state, cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveShowHiddenRemoteAsync(bool showHidden, CancellationToken cancellationToken = default)
    {
        var state = await LoadStateAsync(cancellationToken).ConfigureAwait(false) ?? new SettingsState();
        state.ShowHiddenRemote = showHidden;
        await SaveStateAsync(state, cancellationToken).ConfigureAwait(false);
    }

    private async Task<SettingsState?> LoadStateAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            return await JsonSerializer
                .DeserializeAsync<SettingsState>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task SaveStateAsync(SettingsState state, CancellationToken cancellationToken)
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
                .SerializeAsync(stream, state, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);
        }

        File.Move(temporaryPath, _filePath, overwrite: true);
    }
}
