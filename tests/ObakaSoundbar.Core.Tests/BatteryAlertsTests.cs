using ObakaSoundbar.Core.Headset;

namespace ObakaSoundbar.Core.Tests;

public class BatteryAlertsTests
{
    static HeadsetState At(int level, bool charging = false, bool connected = true) =>
        new("Arctis Nova 5", connected ? level : null, charging, connected, "2,4 GHz", "test");

    [Fact]
    public void Warns_once_at_15_and_once_at_5()
    {
        var a = new BatteryAlerts();
        Assert.Null(a.Check(At(40)));
        Assert.NotNull(a.Check(At(15)));
        Assert.Null(a.Check(At(14)));
        Assert.Null(a.Check(At(10)));
        Assert.NotNull(a.Check(At(5)));
        Assert.Null(a.Check(At(3)));
    }

    [Fact]
    public void Starting_very_low_warns_only_once()
    {
        var a = new BatteryAlerts();
        Assert.NotNull(a.Check(At(4)));
        Assert.Null(a.Check(At(15)));
    }

    [Fact]
    public void Charging_rearms_warnings_and_reports_full_once()
    {
        var a = new BatteryAlerts();
        Assert.NotNull(a.Check(At(12)));
        Assert.Null(a.Check(At(50, charging: true)));
        Assert.False(a.Check(At(100, charging: true))!.IsWarning);
        Assert.Null(a.Check(At(100, charging: true)));
        Assert.NotNull(a.Check(At(15)));
    }

    [Fact]
    public void Headset_off_is_ignored() =>
        Assert.Null(new BatteryAlerts().Check(At(0, connected: false)));
}
