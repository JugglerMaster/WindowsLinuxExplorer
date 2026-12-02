using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.Core.Tests;

public sealed class ArgumentBuilderTests
{
    private static ConnectionOptions Options(string? key = null) => new()
    {
        Host = "example.test",
        Port = 2222,
        User = "deploy",
        IdentityFile = key,
        KnownHostsFile = @"C:\data\known_hosts",
    };

    [Fact]
    public void Sftp_UsesBatchModeAndStrictHostKeys()
    {
        var arguments = new SftpClient(Options(@"C:\keys\id_ed25519"), new ProcessRunner()).BuildArguments();
        var joined = string.Join(' ', arguments);

        Assert.Contains("-b -", joined);
        Assert.Contains("-P 2222", joined);
        Assert.Contains("-i C:\\keys\\id_ed25519", joined);
        Assert.Contains("IdentitiesOnly=yes", joined);
        Assert.Contains("StrictHostKeyChecking=yes", joined);
        Assert.Contains("BatchMode=yes", joined);
        Assert.Contains("UserKnownHostsFile=C:\\data\\known_hosts", joined);
        Assert.EndsWith("deploy@example.test", joined);
    }

    [Fact]
    public void Sftp_OmitsPortWhenDefault()
    {
        var options = Options() with { Port = 22 };
        var arguments = new SftpClient(options, new ProcessRunner()).BuildArguments();

        Assert.DoesNotContain("-P", arguments);
    }

    [Fact]
    public void Scp_OrdersSourceAndDestinationForUpload()
    {
        var request = new TransferRequest
        {
            Direction = TransferDirection.Upload,
            LocalPath = Path.Combine(Path.GetTempPath(), "upload me.txt"),
            RemotePath = "/srv/dest/upload me.txt",
        };

        var arguments = new ScpTransfer(Options(), new ProcessRunner()).BuildArguments(request, recursive: false);

        Assert.Equal("./upload me.txt", arguments[^2]);
        Assert.Equal("deploy@example.test:/srv/dest/upload me.txt", arguments[^1]);
        Assert.Contains("-P", arguments);
        Assert.Contains("2222", arguments);
        Assert.Contains("-B", arguments);
        Assert.Contains("-p", arguments);
    }

    [Fact]
    public void Scp_OrdersSourceAndDestinationForDownload()
    {
        var request = new TransferRequest
        {
            Direction = TransferDirection.Download,
            LocalPath = Path.Combine(Path.GetTempPath(), "download me.txt"),
            RemotePath = "/srv/source.txt",
        };

        var arguments = new ScpTransfer(Options(), new ProcessRunner()).BuildArguments(request, recursive: true);

        Assert.Equal("deploy@example.test:/srv/source.txt", arguments[^2]);
        Assert.Equal("./download me.txt", arguments[^1]);
        Assert.Contains("-r", arguments);
    }

    [Fact]
    public void SftpQuote_WrapsAndEscapes()
    {
        Assert.Equal("\"/srv/plain\"", SftpClient.Quote("/srv/plain"));
        Assert.Equal("\"/srv/with space\"", SftpClient.Quote("/srv/with space"));
        Assert.Equal("\"/srv/quote\\\"here\"", SftpClient.Quote("/srv/quote\"here"));
        Assert.Equal("\"/srv/back\\\\slash\"", SftpClient.Quote("/srv/back\\slash"));
    }

    [Fact]
    public void SftpQuote_RejectsNewline()
    {
        Assert.Throws<ArgumentException>(() => SftpClient.Quote("/srv/bad\nname"));
    }

    [Fact]
    public void ToLocalSpec_StripsDirectoryAndUsesRelativeName()
    {
        var path = Path.Combine(Path.GetTempPath(), "a dir", "file.txt");

        Assert.Equal("./file.txt", ScpTransfer.ToLocalSpec(path));
        Assert.Equal(Path.Combine(Path.GetTempPath(), "a dir"), ScpTransfer.WorkingDirectoryFor(path));
    }

    [Fact]
    public void RemoteSpec_UsesCurrentDirectoryWhenPathIsEmpty()
    {
        Assert.Equal("deploy@example.test:.", Options().RemoteSpec(string.Empty));
    }

    [Fact]
    public void KnownHostsTarget_BracketsNonStandardPorts()
    {
        Assert.Equal("[example.test]:2222", Options().KnownHostsTarget);
        Assert.Equal("example.test", (Options() with { Port = 22 }).KnownHostsTarget);
    }
}
