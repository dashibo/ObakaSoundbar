using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ObakaSoundbar.App.Shell;

namespace ObakaSoundbar.App.Options;

public partial class SettingsWindow : Window
{
    readonly SettingsViewModel vm;
    readonly ThemeManager theme;

    internal SettingsWindow(SettingsViewModel vm, ThemeManager theme)
    {
        this.vm = vm;
        this.theme = theme;
        InitializeComponent();
        DataContext = vm;
        SourceInitialized += (_, _) => ApplyTheme();
        theme.Changed += ApplyTheme;
        Closed += (_, _) => { theme.Changed -= ApplyTheme; vm.StopRecording(null); };
        Deactivated += (_, _) => vm.StopRecording(null);
        PreviewKeyDown += OnPreviewKeyDown;

        // The remembered volumes change while apps play; keep the list current.
        var refresh = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        refresh.Tick += (_, _) => vm.RefreshVolumes();
        refresh.Start();
        Closed += (_, _) => refresh.Stop();
    }

    void ApplyTheme()
    {
        Backdrop.ApplyMica(this, dark: !theme.IsLight);
        Background = Backdrop.IsSupported ? Brushes.Transparent : (Brush)FindResource("Solid");
    }

    void OnHotkeyClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<HotkeyAction>(tag, out var action)) vm.StartRecording(action);
    }

    /// <summary>While recording: the first non-modifier key with at least one modifier becomes the hotkey.</summary>
    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (vm.Recording == null) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin:
                return;   // wait for the actual key
            case Key.Escape:
                vm.StopRecording(null);
                return;
            case Key.Back or Key.Delete:
                vm.StopRecording(Hotkey.None);
                return;
        }
        var mods = Keyboard.Modifiers;
        if ((mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0) return;   // a plain key would block typing
        vm.StopRecording(new Hotkey(mods, key));
    }
}
