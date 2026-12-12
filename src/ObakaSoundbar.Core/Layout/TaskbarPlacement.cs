namespace ObakaSoundbar.Core.Layout;

/// <summary>A horizontal span in screen pixels (left inclusive, right exclusive).</summary>
public readonly record struct Span(int Left, int Right);

/// <summary>
/// Where the taskbar widget goes: as far right as possible, left of the notification area,
/// without overlapping any other window docked in the taskbar (e.g. the SteelSeries GG widget),
/// whatever gap that window keeps and however its width changes.
/// </summary>
public static class TaskbarPlacement
{
    /// <param name="limitRight">Left edge of the notification area (or the taskbar's right edge).</param>
    /// <param name="width">Width of our widget.</param>
    /// <param name="gap">Space to keep to the neighbour on the right.</param>
    /// <param name="obstacles">Other windows in the taskbar.</param>
    /// <returns>The widget's left and right edge.</returns>
    public static Span Place(int limitRight, int width, int gap, IEnumerable<Span> obstacles)
    {
        var list = obstacles.Where(o => o.Right > o.Left).ToList();
        int right = limitRight;
        // Move left past every window the widget would overlap; repeat because moving left can
        // bring the next window into the way. Terminates: right only decreases.
        for (bool moved = true; moved;)
        {
            moved = false;
            int left = right - gap - width;
            foreach (var o in list)
            {
                if (o.Left < right && o.Right > left)   // would overlap the widget or its gap
                {
                    right = o.Left;
                    moved = true;
                }
            }
        }
        int x = right - gap - width;
        return new Span(x, x + width);
    }
}
