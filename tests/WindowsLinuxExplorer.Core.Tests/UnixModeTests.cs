using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.Core.Tests;

public sealed class UnixModeTests
{
    [Theory]
    [InlineData("rw-r--r--", "0644")]
    [InlineData("rwxr-xr-x", "0755")]
    [InlineData("rwxrwxrwx", "0777")]
    [InlineData("rw-------", "0600")]
    [InlineData("rwsr-sr-t", "7755")]
    [InlineData("rwSr-Sr-T", "7644")]
    public void ParseSymbolic_RoundTripsToOctal(string symbolic, string expectedOctal)
    {
        var mode = UnixMode.ParseSymbolic(symbolic);
        Assert.Equal(expectedOctal, UnixMode.ToOctal(mode));
    }

    [Theory]
    [InlineData("rw-******")]
    [InlineData("rwxr-xr-?")]
    public void ParseSymbolic_RejectsMaskedWindowsPermissions(string symbolic)
    {
        Assert.Throws<FormatException>(() => UnixMode.ParseSymbolic(symbolic));
    }

    [Theory]
    [InlineData(0b111_101_101, 0b111_101_101)]
    [InlineData(0b001_000_011, 0b001_000_011)]
    public void ToFileMode_PreservesBits(int mode, int expected)
    {
        Assert.Equal((UnixFileMode)expected, UnixMode.ToFileMode(mode));
    }

    [Theory]
    [InlineData(0b111_101_101, "rwxr-xr-x")]
    [InlineData(0b100_000_000, "r--------")]
    [InlineData(0b111_101_101 | 0b100_000_000_000, "rwsr-xr-x")]
    public void ToSymbolic_RendersMode(int mode, string expected)
    {
        Assert.Equal(expected, UnixMode.ToSymbolic(mode));
    }

    [Theory]
    [InlineData("755", 0b111_101_101)]
    [InlineData("0644", 0b110_100_100)]
    [InlineData("0o600", 0b110_000_000)]
    public void ParseOctal_AcceptsCommonForms(string text, int expected)
    {
        Assert.Equal(expected, UnixMode.ParseOctal(text));
    }

    [Theory]
    [InlineData("999")]
    [InlineData("")]
    [InlineData("12345")]
    public void ParseOctal_RejectsInvalid(string text)
    {
        Assert.ThrowsAny<Exception>(() => UnixMode.ParseOctal(text));
    }
}
