using ObakaSoundbar.Core.Audio;
using ObakaSoundbar.Core.Media;
using ObakaSoundbar.Core.Mixer;

namespace ObakaSoundbar.Core.Tests;

public class VolumeMemoryTests
{
    static readonly DateTime T0 = new(2026, 12, 12, 12, 0, 0);

    static AudioAppSnapshot App(string key, string exe, float volume, bool muted = false) =>
        new(key, 1, exe, $@"C:\Apps\{exe}", null, false, volume, muted, 0, false, false, null, 1, [], []);

    [Fact]
    public void First_look_only_records()
    {
        var m = new VolumeMemory(new Dictionary<string, RememberedVolume> { ["firefox.exe"] = new(0.5f, false) });
        Assert.Empty(m.Observe([App("pid:1", "firefox.exe", 0.94f)], T0));
        Assert.Equal(0.94f, m.Saved["firefox.exe"].Volume);
        Assert.True(m.IsDirty);
    }

    [Fact]
    public void Restores_when_the_app_starts_again()
    {
        var m = new VolumeMemory();
        m.Observe([App("pid:1", "spotify.exe", 0.4f)], T0);
        m.Observe([], T0.AddSeconds(1));                                   // Spotify closed
        var restore = m.Observe([App("pid:2", "spotify.exe", 1f)], T0.AddSeconds(5));
        Assert.Equal(("pid:2", new RememberedVolume(0.4f, false)), Assert.Single(restore));
    }

    [Fact]
    public void Does_not_record_the_old_value_while_restoring()
    {
        var m = new VolumeMemory();
        m.Observe([], T0);
        m = new VolumeMemory(new Dictionary<string, RememberedVolume> { ["game.exe"] = new(0.3f, false) });
        m.Observe([], T0);
        Assert.Single(m.Observe([App("pid:5", "game.exe", 1f)], T0.AddSeconds(1)));
        m.Observe([App("pid:5", "game.exe", 1f)], T0.AddSeconds(1.5));    // change not applied yet
        Assert.Equal(0.3f, m.Saved["game.exe"].Volume);
        m.Observe([App("pid:5", "game.exe", 0.6f)], T0.AddSeconds(10));   // user changes it later
        Assert.Equal(0.6f, m.Saved["game.exe"].Volume);
    }

    [Fact]
    public void Ignores_system_sounds()
    {
        var m = new VolumeMemory();
        var system = new AudioAppSnapshot("system", 0, "Systemsounds", null, null, true, 1, false, 0, false, false, null, 1, [], []);
        m.Observe([system], T0);
        Assert.Empty(m.Saved);
    }
}

public class CoverColorTests
{
    static byte[] Image(byte r, byte g, byte b, int pixels = 64)
    {
        var data = new byte[pixels * 4];
        for (int i = 0; i < data.Length; i += 4) { data[i] = b; data[i + 1] = g; data[i + 2] = r; data[i + 3] = 255; }
        return data;
    }

    [Fact]
    public void Grey_cover_keeps_the_windows_accent() =>
        Assert.Null(CoverColor.Pick(Image(120, 120, 120), lightTheme: false));

    [Fact]
    public void Red_cover_gives_a_light_red_in_dark_mode()
    {
        var c = CoverColor.Pick(Image(200, 20, 30), lightTheme: false)!.Value;
        Assert.True(c.R > 200 && c.G < 170 && c.B < 170, $"{c}");
    }

    [Fact]
    public void Light_mode_gets_a_darker_shade()
    {
        var dark = CoverColor.Pick(Image(30, 90, 220), lightTheme: false)!.Value;
        var light = CoverColor.Pick(Image(30, 90, 220), lightTheme: true)!.Value;
        Assert.True(light.R + light.G + light.B < dark.R + dark.G + dark.B);
        Assert.True(light.B > light.R, "still blue");
    }
}
