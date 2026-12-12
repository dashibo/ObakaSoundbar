using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ObakaSoundbar.App.Shell;

namespace ObakaSoundbar.App.Widget;

/// <summary>
/// The taskbar widget. Docked into the taskbar by <see cref="TaskbarHost"/>; a new instance is
/// created whenever Explorer restarts, so all state lives in the shared <see cref="WidgetViewModel"/>.
/// </summary>
public partial class WidgetWindow : Window, IDockable
{
    readonly WidgetViewModel vm;
    readonly Action requestReposition;

    public event Action? Clicked;
    public event Action? MenuRequested;

    internal WidgetWindow(WidgetViewModel vm, Action requestReposition)
    {
        this.vm = vm;
        this.requestReposition = requestReposition;
        InitializeComponent();
        DataContext = vm;

        Root.MouseEnter += (_, _) => Root.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Hover");
        Root.MouseLeave += (_, _) => Root.Background = IdleBackground;
        Root.MouseWheel += (_, e) =>
        {
            vm.Wheel(e.Delta, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            e.Handled = true;
        };
        Root.MouseUp += OnMouseUp;   // buttons mark their clicks handled, so these are clicks on the widget itself

        vm.PropertyChanged += OnVmChanged;
        Closed += (_, _) => vm.PropertyChanged -= OnVmChanged;
        UpdatePlayGlyph();
    }

    static readonly System.Windows.Media.Brush IdleBackground =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0));

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WidgetViewModel.MediaPlaying)) UpdatePlayGlyph();
        if (e.PropertyName is nameof(WidgetViewModel.Size) or nameof(WidgetViewModel.VolumeText) or nameof(WidgetViewModel.VolumeLine)
            or nameof(WidgetViewModel.ShowBattery) or nameof(WidgetViewModel.BatteryText) or nameof(WidgetViewModel.ConnectionText))
            Dispatcher.BeginInvoke(requestReposition);   // width may have changed
    }

    void UpdatePlayGlyph() => PlayBtn.Content = vm.MediaPlaying ? "" : "";

    void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        switch (e.ChangedButton)
        {
            case MouseButton.Left: Clicked?.Invoke(); break;
            case MouseButton.Middle: vm.ToggleMute(); break;
            case MouseButton.Right: MenuRequested?.Invoke(); break;
        }
        e.Handled = true;
    }

    public Size MeasureContent()
    {
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Root.DesiredSize;
    }
}
