using ObakaSoundbar.Core.Headset;

namespace ObakaSoundbar.Ui;

/// <summary>Texts and Segoe Fluent battery glyphs for the headset, shared by flyout and widget.</summary>
internal static class HeadsetText
{
    const int Battery0 = 0xEBA0, BatteryCharging0 = 0xEBAB;
    public const string HeadphoneGlyph = "";

    public static bool IsAvailable(HeadsetState? s) => s != null;

    public static string Glyph(HeadsetState? s)
    {
        if (s is null or { Connected: false }) return HeadphoneGlyph;
        if (s.Battery is not int b) return "";   // battery unknown
        int step = Math.Clamp((int)Math.Round(b / 10.0), 0, 10);
        return ((char)((s.Charging ? BatteryCharging0 : Battery0) + step)).ToString();
    }

    public static string Percent(HeadsetState? s) => s switch
    {
        null => "",
        { Connected: false } => "Aus",
        { Battery: int b } => $"{b} %",
        _ => "–",
    };

    public static string Line(HeadsetState? s) => s switch
    {
        null => "",
        { Connected: false } => "Headset ausgeschaltet",
        { Charging: true } => $"{Percent(s)} · lädt · {s.Connection}",
        _ => $"{Percent(s)} · {s.Connection}",
    };

    public static bool IsLow(HeadsetState? s) => s is { Connected: true, Charging: false, Battery: <= 15 };
}
