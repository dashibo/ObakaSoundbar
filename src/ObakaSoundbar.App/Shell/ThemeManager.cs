using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.UI.ViewManagement;

namespace ObakaSoundbar.App.Shell;

/// <summary>
/// Writes the Windows 11 colour set (light or dark, plus the system accent) into the app's
/// resources as brushes; all XAML uses them as DynamicResource. Follows system changes live.
/// Flyouts follow "Windows mode" (SystemUsesLightTheme), like the taskbar and quick settings.
/// </summary>
internal sealed class ThemeManager
{
    readonly UISettings ui = new();
    readonly ResourceDictionary resources;
    readonly Dispatcher dispatcher;

    public bool IsLight { get; private set; }
    public event Action? Changed;

    /// <summary>Accent taken from the album cover; null = Windows accent. Already adjusted for the theme.</summary>
    public Color? AccentOverride { get; private set; }

    public void SetAccentOverride(Color? color)
    {
        if (color == AccentOverride) return;
        AccentOverride = color;
        Apply();
    }

    public ThemeManager(ResourceDictionary resources)
    {
        this.resources = resources;
        dispatcher = Dispatcher.CurrentDispatcher;
        ui.ColorValuesChanged += (_, _) => dispatcher.BeginInvoke(Apply);
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color) dispatcher.BeginInvoke(Apply);
        };
        Apply();
    }

    public void Apply()
    {
        IsLight = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme", 0) is int v && v == 1;

        var accent = ui.GetColorValue(IsLight ? UIColorType.AccentDark1 : UIColorType.AccentLight2);
        Set("Accent", AccentOverride ?? Color.FromArgb(accent.A, accent.R, accent.G, accent.B));
        Set("OnAccent", IsLight ? "#FFFFFFFF" : "#FF000000");

        //                            light         dark
        Set("Text",            Pick("#E4000000", "#FFFFFFFF"));
        Set("TextSecondary",   Pick("#9E000000", "#C5FFFFFF"));
        Set("TextTertiary",    Pick("#72000000", "#87FFFFFF"));
        Set("Card",            Pick("#B3FFFFFF", "#0DFFFFFF"));
        Set("CardStroke",      Pick("#0F000000", "#14FFFFFF"));
        Set("Hover",           Pick("#09000000", "#0FFFFFFF"));
        Set("Pressed",         Pick("#06000000", "#0AFFFFFF"));
        Set("Track",           Pick("#72000000", "#8BFFFFFF"));
        Set("ThumbOuter",      Pick("#FFFFFFFF", "#FF454545"));
        Set("Divider",         Pick("#0F000000", "#15FFFFFF"));
        Set("SegmentBack",     Pick("#08000000", "#0AFFFFFF"));
        Set("SegmentSelected", Pick("#FFFFFFFF", "#15FFFFFF"));
        Set("MeterBack",       Pick("#0F000000", "#14FFFFFF"));
        Set("ArtBack",         Pick("#0A000000", "#14FFFFFF"));
        Set("Solid",           Pick("#FFF9F9F9", "#FF2C2C2C"));   // window colour without backdrop, menus
        Set("Critical",        Pick("#FFC42B1C", "#FFFF99A4"));   // low battery

        Changed?.Invoke();
    }

    string Pick(string light, string dark) => IsLight ? light : dark;

    void Set(string key, string hex) => Set(key, (Color)ColorConverter.ConvertFromString(hex));

    void Set(string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
        resources[key + "Color"] = color;
    }
}
