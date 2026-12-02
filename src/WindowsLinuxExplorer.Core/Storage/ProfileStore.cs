using System.Text.Json;
using System.Text.Json.Serialization;
using WindowsLinuxExplorer.Core.Models;

namespace WindowsLinuxExplorer.Core.Storage;

/// <summary>Persists saved hosts as JSON in the per-user app data directory.</summary>
public sealed class ProfileStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath;

    public ProfileStore(string? filePath = null)
    {
        _filePath = filePath ?? DefaultPaths.ProfilesFile;
    }

    public string FilePath => _filePath;

    public async Task<IReadOnlyList<HostProfile>> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var profiles = await JsonSerializer
                .DeserializeAsync<List<HostProfile>>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);

            return profiles ?? [];
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(
                $"The saved connection list at '{_filePath}' is not valid JSON. Rename or delete it to start fresh.",
                ex);
        }
    }

    public Task SaveAsync(IEnumerable<HostProfile> profiles, CancellationToken cancellationToken = default) =>
        WriteAllAsync(profiles.ToList(), cancellationToken);

    public async Task<HostProfile> UpsertAsync(HostProfile profile, CancellationToken cancellationToken = default)
    {
        var profiles = (await LoadAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var index = profiles.FindIndex(existing => existing.Id == profile.Id);
        if (index >= 0)
        {
            profiles[index] = profile;
        }
        else
        {
            profiles.Add(profile);
        }

        await WriteAllAsync(profiles, cancellationToken).ConfigureAwait(false);
        return profile;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var profiles = (await LoadAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var removed = profiles.RemoveAll(profile => profile.Id == id) > 0;
        if (removed)
        {
            await WriteAllAsync(profiles, cancellationToken).ConfigureAwait(false);
        }

        return removed;
    }

    private async Task WriteAllAsync(IReadOnlyList<HostProfile> profiles, CancellationToken cancellationToken)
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
                .SerializeAsync(stream, profiles, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);
        }

        File.Move(temporaryPath, _filePath, overwrite: true);
    }
}
