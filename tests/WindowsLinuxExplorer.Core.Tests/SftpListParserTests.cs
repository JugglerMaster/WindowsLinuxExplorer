using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.Core.Tests;

public sealed class SftpListParserTests
{
    private const string Sample =
        """
        drwxr-xr-x    2 root     root         4096 Nov 30 12:34 bin
        -rw-r--r--    1 root     root      1234567 Nov 30  2023 README.md
        lrwxrwxrwx    1 root     root            7 Nov 30 12:34 lib -> usr/lib
        -rw-r--r--    1 alice    staff         1024 Jan  2 09:05 file with spaces.txt
        drwxr-xr-x+   2 alice    staff         4096 Nov 30 12:34 acl-dir
        -rwsr-sr-t    1 root     root            0 Dec 31  2024 special
        drwxr-xr-x    3 root     root         4096 Nov 30 12:34 name.with.dots
        Can't ls: "/nope" not found
        """;

    [Fact]
    public void ParseDirectory_ReadsAllValidEntries()
    {
        var entries = SftpListParser.ParseDirectory(Sample, "/srv");

        Assert.Equal(7, entries.Count);
        Assert.DoesNotContain(entries, entry => entry.Name is "." or "..");
    }

    [Fact]
    public void ParseDirectory_DetectsTypes()
    {
        var entries = SftpListParser.ParseDirectory(Sample, "/srv").ToDictionary(e => e.Name);

        Assert.Equal(RemoteEntryType.Directory, entries["bin"].Type);
        Assert.Equal(RemoteEntryType.File, entries["README.md"].Type);
        Assert.Equal(RemoteEntryType.Symlink, entries["lib"].Type);
    }

    [Fact]
    public void ParseDirectory_HandlesSymlinks()
    {
        var lib = SftpListParser.ParseDirectory(Sample, "/srv").Single(e => e.Name == "lib");

        Assert.Equal("usr/lib", lib.LinkTarget);
        Assert.Equal("/srv/lib", lib.FullPath);
        Assert.True(lib.IsSymlink);
    }

    [Fact]
    public void ParseDirectory_HandlesAclMarker()
    {
        var acl = SftpListParser.ParseDirectory(Sample, "/srv").Single(e => e.Name == "acl-dir");

        Assert.Equal("rwxr-xr-x", acl.Permissions);
        Assert.Equal(0b111_101_101, acl.Mode);
    }

    [Fact]
    public void ParseDirectory_KeepsNamesWithSpaces()
    {
        var entry = SftpListParser.ParseDirectory(Sample, "/srv")
            .Single(e => e.Name.StartsWith("file with", StringComparison.Ordinal));

        Assert.Equal("file with spaces.txt", entry.Name);
        Assert.Equal(1024, entry.Size);
        Assert.Equal("/srv/file with spaces.txt", entry.FullPath);
    }

    [Fact]
    public void ParseDirectory_ReadsSpecialPermissionBits()
    {
        var entry = SftpListParser.ParseDirectory(Sample, "/srv").Single(e => e.Name == "special");

        Assert.Equal("7755", UnixMode.ToOctal(entry.Mode!.Value));
    }

    [Fact]
    public void ParseDirectory_ReadsTimestamps()
    {
        var entries = SftpListParser.ParseDirectory(Sample, "/srv").ToDictionary(e => e.Name);

        Assert.Equal(11, entries["bin"].Modified!.Value.Month);
        Assert.Equal(30, entries["bin"].Modified!.Value.Day);
        Assert.Equal(2023, entries["README.md"].Modified!.Value.Year);
    }

    [Fact]
    public void ParseDirectory_HandlesWindowsSftpMaskedPermissionsAndQuestionMarkLinks()
    {
        const string output =
            """
            -rw-******    ? wlx      users          18 Dec  1 14:35 /config/dir with spaces/renamed.txt
            drwx******    ? wlx      users        4096 Dec  1 14:35 /config/dir with spaces
            drwx******    ? wlx      users        4096 Dec  1 14:35 /config/.ssh
            """;

        var entries = SftpListParser.ParseDirectory(output, "/config").ToDictionary(e => e.Name);

        Assert.Equal(3, entries.Count);
        Assert.Equal("/config/dir with spaces", entries["dir with spaces"].FullPath);
        Assert.Equal("/config/.ssh", entries[".ssh"].FullPath);
        Assert.Equal(RemoteEntryType.Directory, entries[".ssh"].Type);
        Assert.Null(entries[".ssh"].Mode);
    }

    [Fact]
    public void ParseDirectory_KeepsBasenamesAndFullPathsConsistent()
    {
        const string output =
            """
            -rw-r--r--    ? root     root           1 Dec  1 14:35 /srv/bin/tool
            """;

        var entry = SftpListParser.ParseDirectory(output, "/srv/bin").Single();

        Assert.Equal("tool", entry.Name);
        Assert.Equal("/srv/bin/tool", entry.FullPath);
        Assert.Equal(0b110_100_100, entry.Mode);
    }

    [Fact]
    public void ParseDirectory_IgnoresUnparseableLines()
    {
        var entries = SftpListParser.ParseDirectory("Couldn't read directory: Permission denied\n", "/srv");

        Assert.Empty(entries);
    }

    [Fact]
    public void TryParseLine_HandlesMissingName()
    {
        Assert.Null(SftpListParser.TryParseLine("drwxr-xr-x 2 root root 4096 Nov 30 12:34 ", "/srv"));
    }
}
