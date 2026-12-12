using ObakaSoundbar.Core.Layout;

namespace ObakaSoundbar.Core.Tests;

public class TaskbarPlacementTests
{
    const int Tray = 2339, Width = 182, Gap = 2;

    [Fact]
    public void Sits_next_to_the_notification_area_when_alone() =>
        Assert.Equal(new Span(Tray - Gap - Width, Tray - Gap), TaskbarPlacement.Place(Tray, Width, Gap, []));

    [Fact]
    public void Docks_left_of_a_widget_right_next_to_the_tray()
    {
        // Measured: SteelSeries GG widget at 2257–2335, notification area from 2339.
        var p = TaskbarPlacement.Place(Tray, Width, Gap, [new Span(2257, 2335)]);
        Assert.Equal(2257 - Gap, p.Right);
    }

    [Fact]
    public void Avoids_a_neighbour_with_a_larger_gap()
    {
        // The old rule only looked 16 px to the left of the tray; this one keeps 40 px.
        var p = TaskbarPlacement.Place(Tray, Width, Gap, [new Span(2220, 2299)]);
        Assert.True(p.Right <= 2220);
    }

    [Fact]
    public void Moves_past_several_widgets_in_a_row()
    {
        var p = TaskbarPlacement.Place(Tray, Width, Gap, [new Span(2257, 2335), new Span(2150, 2255)]);
        Assert.Equal(2150 - Gap, p.Right);
    }

    [Fact]
    public void Ignores_windows_further_left_that_do_not_touch_the_widget()
    {
        var p = TaskbarPlacement.Place(Tray, Width, Gap, [new Span(1000, 1100)]);
        Assert.Equal(Tray - Gap, p.Right);
    }

    [Fact]
    public void Follows_a_neighbour_that_grows_into_the_widget()
    {
        var before = TaskbarPlacement.Place(Tray, Width, Gap, [new Span(2257, 2335)]);
        var after = TaskbarPlacement.Place(Tray, Width, Gap, [new Span(2249, 2335)]);   // "94 %" → "100 %"
        Assert.Equal(before.Right - 8, after.Right);
    }
}
