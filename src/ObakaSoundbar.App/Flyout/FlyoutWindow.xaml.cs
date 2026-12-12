using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ObakaSoundbar.App.Shell;

namespace ObakaSoundbar.App.Flyout;

/// <summary>
/// The mixer flyout: opens above the notification area like the Windows quick settings,
/// grows upwards with its content and closes when it loses focus or on Esc.
/// </summary>
public partial class FlyoutWindow : Window
{
    const double ScreenMargin = 12;
    readonly MixerViewModel vm;
    readonly ThemeManager theme;

    /// <summary>When the flyout last closed; a tray click right after that must not reopen it.</summary>
    public DateTime HiddenAt { get; private set; }

    /// <summary>Asks the app to show its menu (the "…" button), anchored to the given element.</summary>
    public event Action<FrameworkElement>? MenuRequested;

    internal FlyoutWindow(MixerViewModel vm, ThemeManager theme)
    {
        this.vm = vm;
        this.theme = theme;
        InitializeComponent();
        DataContext = vm;

        SourceInitialized += (_, _) => { Backdrop.RemoveCaptionButtons(this); ApplyTheme(); };
        theme.Changed += ApplyTheme;
        Deactivated += (_, _) => HideFlyout();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) HideFlyout(); };
        SizeChanged += (_, _) => Anchor();
        PreviewMouseWheel += OnWheel;
    }

    void ApplyTheme()
    {
        Backdrop.Apply(this, dark: !theme.IsLight);
        // Without the acrylic backdrop (Windows 10, older 11) fall back to a solid surface.
        Root.Background = Backdrop.IsSupported ? Brushes.Transparent : (Brush)FindResource("Solid");
    }

    /// <param name="anchorRight">Right edge to align with, in DIPs (the taskbar widget); null = screen corner.</param>
    public void Toggle(double? anchorRight = null)
    {
        if (IsVisible) HideFlyout();
        else if ((DateTime.Now - HiddenAt).TotalMilliseconds > 300) ShowFlyout(anchorRight);
    }

    double? anchorRight;

    public void ShowFlyout(double? anchorRight = null)
    {
        this.anchorRight = anchorRight;
        vm.IsLive = true;
        vm.Apply();
        var area = SystemParameters.WorkArea;
        List.MaxHeight = Math.Max(200, area.Height * 0.62 - 220);
        Left = RightEdge(area) - Width;
        Top = area.Bottom - ScreenMargin - (ActualHeight > 0 ? ActualHeight : 360);
        Show();
        Anchor();
        Activate();
        Animate();
    }

    double RightEdge(Rect area) =>
        Math.Clamp(anchorRight ?? area.Right - ScreenMargin, area.Left + Width + ScreenMargin, area.Right - ScreenMargin);

    public void HideFlyout()
    {
        if (!IsVisible) return;
        HiddenAt = DateTime.Now;
        vm.IsLive = false;
        Hide();
    }

    /// <summary>Bottom-right corner stays fixed (above the widget or the screen corner); the flyout grows upwards.</summary>
    void Anchor()
    {
        var area = SystemParameters.WorkArea;
        Left = RightEdge(area) - ActualWidth;
        Top = area.Bottom - ActualHeight - ScreenMargin;
    }

    void Animate()
    {
        if (!SystemParameters.ClientAreaAnimation) return;   // "Animationseffekte" off
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        Body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    /// <summary>Mouse wheel over any volume slider changes it by 2, like the Windows volume flyout.</summary>
    void OnWheel(object sender, MouseWheelEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is Slider slider)
            {
                slider.Value = Math.Clamp(slider.Value + (e.Delta > 0 ? 2 : -2), slider.Minimum, slider.Maximum);
                e.Handled = true;
                return;
            }
            if (d is ScrollViewer) return;
        }
    }

    void OnMoreClick(object sender, RoutedEventArgs e) => MenuRequested?.Invoke(MoreButton);

    /// <summary>Menu of active output devices; the Windows default has a check mark.</summary>
    void OnDeviceClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = DeviceButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var device in vm.Devices)
        {
            var item = new MenuItem
            {
                Header = MixerViewModel.ShortDeviceName(device.Name),
                ToolTip = device.Name,
                Icon = new TextBlock { Text = device.IsDefault ? "" : "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14 },
            };
            var id = device.Id;
            item.Click += (_, _) => vm.SelectDevice(id);
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "Kein Ausgabegerät gefunden", IsEnabled = false });
        menu.IsOpen = true;
    }
}
