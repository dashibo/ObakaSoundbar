using ObakaSoundbar.Core.Audio;

namespace ObakaSoundbar.Core.Tests;

public class AudibilityTrackerTests
{
    static readonly DateTime T0 = new(2026, 12, 12, 12, 0, 0);
    static DateTime At(int ms) => T0.AddMilliseconds(ms);

    [Fact]
    public void Short_click_is_not_audible()
    {
        var t = new AudibilityTracker();
        t.Update(0.5f, At(0));
        t.Update(0.5f, At(200));
        t.Update(0f, At(250));
        Assert.False(t.IsAudible);
        Assert.False(t.IsActive(At(300)));
    }

    [Fact]
    public void Sound_longer_than_attack_becomes_audible()
    {
        var t = new AudibilityTracker();
        for (int ms = 0; ms <= 400; ms += 33) t.Update(0.2f, At(ms));
        Assert.True(t.IsAudible);
    }

    [Fact]
    public void Brief_dip_between_notes_keeps_audible()
    {
        var t = new AudibilityTracker();
        for (int ms = 0; ms <= 400; ms += 33) t.Update(0.2f, At(ms));
        t.Update(0f, At(433));
        t.Update(0f, At(700));
        Assert.True(t.IsAudible);
    }

    [Fact]
    public void Silence_releases_then_hold_expires_after_ten_seconds()
    {
        var t = new AudibilityTracker();
        for (int ms = 0; ms <= 400; ms += 33) t.Update(0.2f, At(ms));
        t.Update(0f, At(500));
        t.Update(0f, At(1200));
        Assert.False(t.IsAudible);
        Assert.True(t.IsActive(At(5000)));
        Assert.False(t.IsActive(At(10_500)));
    }

    [Fact]
    public void Level_below_threshold_counts_as_silence()
    {
        var t = new AudibilityTracker();
        for (int ms = 0; ms <= 1000; ms += 33) t.Update(0.0005f, At(ms));
        Assert.False(t.IsAudible);
    }
}
