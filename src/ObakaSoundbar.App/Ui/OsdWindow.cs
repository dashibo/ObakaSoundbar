using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace ObakaSoundbar.Ui;

/// <summary>
/// Small non-activating pill above the taskbar ("Mikrofon stumm", "Ausgabe: Lautsprecher"),
/// feedback for hotkeys when no window is open. Hides itself after 1.6 s.
/// </summary>
internal sealed class OsdWindow : Window
{
    readonly TextBlock glyph = new() { FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    readonly TextBlock text = new() { FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
    readonly DispatcherTimer hideTimer = new() { Interval = TimeSpan.FromMilliseconds(1600) };

    public OsdWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        text.SetResourceReference(TextBlock.FontFamilyProperty, "TextFont");

        var border = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 10, 18, 10),
            Margin = new Thickness(16),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.3 },
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { glyph, text } },
        };
        border.SetResourceReference(Border.BackgroundProperty, "Solid");
        border.SetResourceReference(Border.BorderBrushProperty, "CardStroke");
        border.SetResourceReference(TextElement.ForegroundProperty, "Text");
        Content = border;

        hideTimer.Tick += (_, _) => { hideTimer.Stop(); Hide(); };
        SourceInitialized += (_, _) =>
        {
            // Never take focus and let clicks pass through.
            var hwnd = new WindowInteropHelper(this).Handle;
            const int GWL_EXSTYLE = -20;
            const long WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, (IntPtr)((long)GetWindowLongPtr(hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW));
        };
        SizeChanged += (_, _) => Place();
    }

    public void ShowMessage(string glyphText, string message)
    {
        glyph.Text = glyphText;
        text.Text = message;
        Show();
        Place();
        hideTimer.Stop();
        hideTimer.Start();
    }

    void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight - 8;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
}
