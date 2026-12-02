using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Storage;

namespace WindowsLinuxExplorer.Core.Tests;

public sealed class ProfileStoreTests
{
    private static string TempFile() => Path.Combine(
        Path.GetTempPath(),
        "wlx-tests",
        Guid.NewGuid().ToString("N"),
        "profiles.json");

    [Fact]
    public async Task LoadAsync_ReturnsEmptyWhenMissing()
    {
        var store = new ProfileStore(TempFile());

        Assert.Empty(await store.LoadAsync());
    }

    [Fact]
    public async Task UpsertAsync_RoundTripsProfile()
    {
        var path = TempFile();
        var store = new ProfileStore(path);
        var profile = new HostProfile
        {
            Name = "Build server",
            Host = "build.internal",
            Port = 2222,
            User = "deploy",
            IdentityFile = @"C:\keys\id_ed25519",
            RemoteStartPath = "/srv/app",
        };

        await store.UpsertAsync(profile);
        var loaded = (await new ProfileStore(path).LoadAsync()).Single();

        Assert.Equal(profile.Id, loaded.Id);
        Assert.Equal("Build server", loaded.Name);
        Assert.Equal(2222, loaded.Port);
        Assert.Equal("/srv/app", loaded.RemoteStartPath);
    }

    [Fact]
    public async Task UpsertAsync_ReplacesExistingById()
    {
        var store = new ProfileStore(TempFile());
        var profile = new HostProfile { Name = "old", Host = "h", User = "u" };

        await store.UpsertAsync(profile);
        await store.UpsertAsync(profile with { Name = "new" });

        var loaded = await store.LoadAsync();
        Assert.Single(loaded);
        Assert.Equal("new", loaded[0].Name);
    }

    [Fact]
    public async Task DeleteAsync_RemovesProfile()
    {
        var store = new ProfileStore(TempFile());
        var profile = new HostProfile { Name = "a", Host = "h", User = "u" };
        await store.UpsertAsync(profile);

        Assert.True(await store.DeleteAsync(profile.Id));
        Assert.Empty(await store.LoadAsync());
        Assert.False(await store.DeleteAsync(profile.Id));
    }

    [Fact]
    public async Task LoadAsync_RejectsCorruptJson()
    {
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "{ not json ");

        await Assert.ThrowsAsync<InvalidDataException>(() => new ProfileStore(path).LoadAsync());
    }
}
