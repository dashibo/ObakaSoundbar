using ObakaSoundbar.Core.Updates;

namespace ObakaSoundbar.Core.Tests;

public class ReleasesTests
{
    [Theory]
    [InlineData("v0.4.0", "0.4.0")]
    [InlineData("V1.2", "1.2.0")]
    [InlineData("1.10.3-beta.1", "1.10.3")]
    [InlineData("v2.0.0+build7", "2.0.0")]
    public void Parses_tags(string tag, string expected) => Assert.Equal(Version.Parse(expected), Releases.ParseTag(tag));

    [Theory]
    [InlineData("release-1")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_tags_without_version(string? tag) => Assert.Null(Releases.ParseTag(tag));

    [Fact]
    public void Compares_versions()
    {
        Assert.True(Releases.IsNewer(new Version(0, 5, 0), new Version(0, 4, 0, 0)));
        Assert.False(Releases.IsNewer(new Version(0, 4, 0), new Version(0, 4, 0, 7)));
        Assert.True(Releases.IsNewer(new Version(0, 10, 0), new Version(0, 9, 9)));
        Assert.False(Releases.IsNewer(new Version(0, 9, 0), new Version(1, 0, 0)));
    }

    const string Sample = """
        {"tag_name":"v1.0.0","html_url":"https://github.com/o/r/releases/tag/v1.0.0","body":"Neu",
         "draft":false,"prerelease":false,
         "assets":[{"name":"ObakaSoundbar.exe","size":123,"browser_download_url":"https://github.com/o/r/releases/download/v1.0.0/ObakaSoundbar.exe"},
                   {"name":"ObakaSoundbar.exe.sha256","size":80,"browser_download_url":"https://github.com/o/r/releases/download/v1.0.0/ObakaSoundbar.exe.sha256"}]}
        """;

    [Fact]
    public void Parses_release_with_both_assets()
    {
        var r = Releases.Parse(Sample)!;
        Assert.Equal(new Version(1, 0, 0), r.Version);
        Assert.Equal(123, r.ExeSize);
        Assert.EndsWith("/ObakaSoundbar.exe", r.ExeUrl);
        Assert.EndsWith(".sha256", r.ShaUrl);
    }

    [Theory]
    [InlineData("""{"tag_name":"v1.0.0","draft":true}""")]
    [InlineData("""{"tag_name":"v1.0.0","prerelease":true}""")]
    [InlineData("""{"tag_name":"nightly"}""")]
    [InlineData("""{"message":"Not Found"}""")]
    public void Ignores_drafts_prereleases_and_junk(string json) => Assert.Null(Releases.Parse(json));

    [Theory]
    [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789  ObakaSoundbar.exe")]
    [InlineData("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789\r\n")]
    [InlineData("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789 *ObakaSoundbar.exe")]
    public void Reads_checksum_files(string text) =>
        Assert.Equal("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789", Releases.ParseChecksum(text));

    [Fact]
    public void Rejects_junk_checksum() => Assert.Null(Releases.ParseChecksum("not a hash"));

    [Fact]
    public void Opens_only_github_links()
    {
        Assert.True(Releases.IsGitHubUrl("https://github.com/o/r/releases/tag/v1"));
        Assert.False(Releases.IsGitHubUrl("https://evil.example/github.com"));
        Assert.False(Releases.IsGitHubUrl("http://github.com/o/r"));
    }
}
