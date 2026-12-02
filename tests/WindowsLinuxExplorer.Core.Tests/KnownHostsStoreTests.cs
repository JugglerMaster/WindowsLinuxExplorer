using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.Core.Tests;

public sealed class KnownHostsStoreTests
{
    private static KnownHostsStore CreateStore(out string path)
    {
        var directory = Path.Combine(Path.GetTempPath(), "wlx-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, "known_hosts");
        return new KnownHostsStore(new ProcessRunner(), path);
    }

    private const string FakeKey = "AAAAC3NzaC1lZDI1NTE5";

    private static HostKeyInfo Key(string target = "example.test", string type = "ssh-ed25519") =>
        new(target, type, FakeKey, KnownHostsStore.ComputeFingerprint(FakeKey), $"{target} {type} {FakeKey}");

    [Fact]
    public void HasEntry_FalseWhenFileMissing()
    {
        var store = CreateStore(out _);
        Assert.False(store.HasEntry("example.test"));
    }

    [Fact]
    public async Task TrustAsync_WritesEntryAndMakesItKnown()
    {
        var store = CreateStore(out var path);
        await store.TrustAsync([Key()]);

        Assert.True(File.Exists(path));
        Assert.True(store.HasEntry("example.test"));
        Assert.Contains("ssh-ed25519", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task TrustAsync_ReplacesExistingEntryForSameTarget()
    {
        var store = CreateStore(out var path);
        await store.TrustAsync([Key(type: "ssh-rsa")]);
        await store.TrustAsync([Key(type: "ssh-ed25519")]);

        var lines = await File.ReadAllLinesAsync(path);
        Assert.Single(lines);
        Assert.Contains("ssh-ed25519", lines[0]);
    }

    [Fact]
    public async Task TrustAsync_KeepsEntriesForOtherTargets()
    {
        var store = CreateStore(out var path);
        await store.TrustAsync([Key("one.test")]);
        await store.TrustAsync([Key("two.test")]);

        var lines = await File.ReadAllLinesAsync(path);
        Assert.Equal(2, lines.Length);
        Assert.True(store.HasEntry("one.test"));
        Assert.True(store.HasEntry("two.test"));
    }

    [Fact]
    public void ParseScanOutput_SkipsCommentsAndDeduplicates()
    {
        const string output =
            """
            # one.test:22 SSH-2.0-OpenSSH_9.5
            one.test ssh-ed25519 AAAAC3NzaC1lZDI1NTE5
            one.test ssh-ed25519 AAAAC3NzaC1lZDI1NTE5
            one.test ssh-rsa AAAA
            """;

        var keys = KnownHostsStore.ParseScanOutput(output);

        Assert.Equal(2, keys.Count);
        Assert.All(keys, key => Assert.StartsWith("SHA256:", key.Fingerprint));
    }

    [Fact]
    public void ComputeFingerprint_MatchesOpenSshFormat()
    {
        var fingerprint = KnownHostsStore.ComputeFingerprint(FakeKey);

        Assert.StartsWith("SHA256:", fingerprint);
        Assert.DoesNotContain("=", fingerprint);
    }
}
