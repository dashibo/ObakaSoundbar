using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ObakaSoundbar.App.Shell;

/// <summary>Windows 11 acrylic backdrop, dark title colours and rounded corners via DWM.</summary>
internal static class Backdrop
{
    const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    const int DWMWCP_ROUND = 2;
    const int DWMSBT_TRANSIENTWINDOW = 3;   // acrylic, as used by Windows flyouts

    /// <summary>The system backdrop attribute exists from Windows 11 22H2 (build 22621).</summary>
    public static bool IsSupported => Environment.OSVersion.Version.Build >= 22621;

    const int DWMSBT_MAINWINDOW = 2;   // mica, as used by Windows Settings

    /// <summary>Mica for normal app windows such as the settings.</summary>
    public static void ApplyMica(Window window, bool dark) => Apply(window, dark, DWMSBT_MAINWINDOW);

    public static void Apply(Window window, bool dark) => Apply(window, dark, DWMSBT_TRANSIENTWINDOW);

    static void Apply(Window window, bool dark, int backdropType)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        int value = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
        value = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref value, sizeof(int));
        if (!IsSupported) return;

        // Let DWM draw behind the whole client area, then pick the acrylic material.
        if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target }) target.BackgroundColor = Colors.Transparent;
        var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);
        value = backdropType;
        DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref value, sizeof(int));
    }

    /// <summary>Removes the system menu and with it the close button DWM still draws for tool windows.</summary>
    public static void RemoveCaptionButtons(Window window)
    {
        const int GWL_STYLE = -16;
        const long WS_SYSMENU = 0x80000;
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        long style = (long)GetWindowLongPtr(hwnd, GWL_STYLE);
        SetWindowLongPtr(hwnd, GWL_STYLE, (IntPtr)(style & ~WS_SYSMENU));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);
}
