using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace ObakaSoundbar.App.Shell;

/// <summary>Notification-area icon (WinForms NotifyIcon) with a Fluent-styled WPF menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    readonly Forms.NotifyIcon icon;

    public event Action? Clicked;
    public event Action? MenuRequested;
    /// <summary>The user clicked the last notification.</summary>
    public event Action? NotificationClicked;

    public TrayIcon()
    {
        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico")).Stream;
        icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            Text = "Obaka Soundbar",
            Visible = true,
        };
        icon.BalloonTipClicked += (_, _) => NotificationClicked?.Invoke();
        icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) Clicked?.Invoke();
            else if (e.Button == Forms.MouseButtons.Right) MenuRequested?.Invoke();
        };
    }

    public string Tooltip
    {
        set => icon.Text = value.Length > 63 ? value[..63] : value;   // NotifyIcon limit
    }

    /// <summary>Windows notification (shown as a toast on Windows 10/11).</summary>
    public void Notify(string title, string message, bool warning) =>
        icon.ShowBalloonTip(8000, title, message, warning ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);

    /// <summary>
    /// Opens a WPF context menu at the mouse. The menu's window must become foreground,
    /// otherwise it would not close when the user clicks elsewhere.
    /// </summary>
    public static void ShowMenuAtCursor(ContextMenu menu)
    {
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen = true;
        if (PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
}
