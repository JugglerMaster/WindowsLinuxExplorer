using WindowsLinuxExplorer.Core.Remote;

namespace WindowsLinuxExplorer.Core.Tests;

public sealed class RemotePathTests
{
    [Theory]
    [InlineData("", "/")]
    [InlineData("/", "/")]
    [InlineData("/a/b", "/a/b")]
    [InlineData("/a//b/", "/a/b")]
    [InlineData("/a/./b", "/a/b")]
    [InlineData("/a/../b", "/b")]
    [InlineData("/../..", "/")]
    [InlineData("a/b", "a/b")]
    [InlineData("a/../b", "b")]
    [InlineData("..", "..")]
    [InlineData("/a/b/..", "/a")]
    public void Normalize_ResolvesSegments(string input, string expected)
    {
        Assert.Equal(expected, RemotePath.Normalize(input));
    }

    [Theory]
    [InlineData("/", "etc", "/etc")]
    [InlineData("/home", "user", "/home/user")]
    [InlineData("/home/", "user", "/home/user")]
    [InlineData("/home/user", "/var/log", "/var/log")]
    public void Combine_Joins(string parent, string name, string expected)
    {
        Assert.Equal(expected, RemotePath.Combine(parent, name));
    }

    [Theory]
    [InlineData("/home/user", "/home")]
    [InlineData("/home", "/")]
    [InlineData("/", "/")]
    [InlineData("/a/b/c", "/a/b")]
    public void GetParent_ReturnsParent(string path, string expected)
    {
        Assert.Equal(expected, RemotePath.GetParent(path));
    }

    [Theory]
    [InlineData("/home/user", "user")]
    [InlineData("/", "/")]
    [InlineData("relative", "relative")]
    public void GetName_ReturnsLeaf(string path, string expected)
    {
        Assert.Equal(expected, RemotePath.GetName(path));
    }

    [Theory]
    [InlineData("/home", "/home", true)]
    [InlineData("/home", "/home/user", true)]
    [InlineData("/home", "/homepage", false)]
    [InlineData("/home", "/", false)]
    [InlineData("/", "/anywhere", true)]
    public void IsWithin_ComputesContainment(string root, string path, bool expected)
    {
        Assert.Equal(expected, RemotePath.IsWithin(root, path));
    }

    [Fact]
    public void EnsureSafeSegment_RejectsNewlines()
    {
        Assert.Throws<ArgumentException>(() => RemotePath.EnsureSafeSegment("bad\nname"));
        Assert.Throws<ArgumentException>(() => RemotePath.EnsureSafeSegment("bad\0name"));
        Assert.Throws<ArgumentException>(() => RemotePath.EnsureSafeSegment(string.Empty));
    }
}
