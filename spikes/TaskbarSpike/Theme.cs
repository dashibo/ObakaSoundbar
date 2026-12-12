using Microsoft.Win32;
using Windows.UI.ViewManagement;
using MediaColor = System.Windows.Media.Color;

namespace ObakaSoundbar.TaskbarSpike;

/// <summary>Taskbar light/dark mode and the Windows accent colour, with change notification.</summary>
internal sealed class Theme
{
    readonly UISettings ui = new();

    public event Action? Changed;

    public Theme()
    {
        ui.ColorValuesChanged += (_, _) => Changed?.Invoke();
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color) Changed?.Invoke();
        };
    }

    /// <summary>The taskbar follows "Windows mode" (SystemUsesLightTheme), not "app mode".</summary>
    public bool Light =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme", 0) is int v && v == 1;

    /// <summary>Same shades Windows uses for accent text on the taskbar (see the battery % in the tray).</summary>
    public MediaColor Accent
    {
        get
        {
            var c = ui.GetColorValue(Light ? UIColorType.AccentDark1 : UIColorType.AccentLight2);
            return MediaColor.FromArgb(c.A, c.R, c.G, c.B);
        }
    }

    public MediaColor Text => Light ? MediaColor.FromRgb(0x1A, 0x1A, 0x1A) : MediaColor.FromRgb(0xFF, 0xFF, 0xFF);
    public MediaColor Hover => Light ? MediaColor.FromArgb(0x12, 0, 0, 0) : MediaColor.FromArgb(0x16, 0xFF, 0xFF, 0xFF);
}
