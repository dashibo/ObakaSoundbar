using ObakaSoundbar.Core.Apps;
using ObakaSoundbar.Core.Audio;
using ObakaSoundbar.Core.Media;
using ObakaSoundbar.Core.Mixer;

namespace ObakaSoundbar.Core.Tests;

public class MediaMatcherTests
{
    static AudioAppSnapshot App(string key, params string[] ids) =>
        new(key, 1, key, null, null, key == "system", 1, false, 0, false, false, null, 1, ["Lautsprecher"], ids);

    static MediaSnapshot Media(string id, string source, MediaPlayback playback = MediaPlayback.Playing) =>
        new(id, source, "Titel", "Interpret", "", playback, true, true, true, null, null);

    [Theory]
    [InlineData("Spotify.exe", new[] { "Spotify.exe", "Spotify" })]
    [InlineData("MSEdge", new[] { "msedge.exe", "msedge" })]
    [InlineData("Chrome", new[] { "chrome.exe", "chrome" })]
    [InlineData("308046B0AF4A39CB", new[] { "firefox.exe", "firefox", "308046B0AF4A39CB" })]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", new[] { "Microsoft.Media.Player.exe", "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic" })]
    public void Matches_known_id_shapes(string source, string[] appIds) =>
        Assert.True(MediaMatcher.Matches(App("pid:1", appIds), source));

    [Fact]
    public void Does_not_match_other_apps_or_system_sounds()
    {
        Assert.False(MediaMatcher.Matches(App("pid:1", "discord.exe", "discord"), "Spotify.exe"));
        Assert.False(MediaMatcher.Matches(App("system", "Spotify.exe"), "Spotify.exe"));
    }

    [Fact]
    public void Prefers_the_playing_session_and_reports_unmatched()
    {
        var apps = new[] { App("pid:1", "chrome.exe", "chrome"), App("pid:2", "Spotify.exe", "Spotify") };
        var media = new[]
        {
            Media("m1", "Chrome", MediaPlayback.Paused),
            Media("m2", "Chrome", MediaPlayback.Playing),
            Media("m3", "VLC"),
        };

        var merged = MediaMatcher.Merge(apps, media);

        Assert.Equal("m2", merged.Apps.Single(a => a.Audio.Key == "pid:1").Media?.SessionId);
        Assert.Null(merged.Apps.Single(a => a.Audio.Key == "pid:2").Media);
        Assert.Equal("m3", Assert.Single(merged.UnmatchedMedia).SessionId);
    }

    [Fact]
    public void Root_process_walks_up_same_executable_only()
    {
        var catalog = new ProcessCatalog(new Dictionary<int, (int, string)>
        {
            [4] = (0, "explorer.exe"),
            [10] = (4, "chrome.exe"),
            [11] = (10, "chrome.exe"),
            [12] = (11, "chrome.exe"),
            [20] = (4, "Spotify.exe"),
        });

        Assert.Equal(10, catalog.RootOf(12));
        Assert.Equal(20, catalog.RootOf(20));
        Assert.Equal(99, catalog.RootOf(99));
    }
}
