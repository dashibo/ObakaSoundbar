using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ObakaSoundbar.TaskbarSpike;

/// <summary>The taskbar widget. For the spike it shows the real master volume and default device.</summary>
public partial class WidgetWindow : Window
{
    readonly App app;
    readonly Brush idle = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
    bool hovered;

    internal TaskbarHost? Host { get; set; }

    internal WidgetWindow(App app)
    {
        this.app = app;
        InitializeComponent();

        app.Volume.Changed += OnChanged;
        app.Theme.Changed += OnChanged;
        Closed += (_, _) => { app.Volume.Changed -= OnChanged; app.Theme.Changed -= OnChanged; };

        Root.MouseEnter += (_, _) => { hovered = true; Refresh(); };
        Root.MouseLeave += (_, _) => { hovered = false; Refresh(); };
        Root.MouseWheel += OnWheel;
        Root.MouseUp += OnMouseUp;
        Root.ContextMenu = BuildMenu();
        Refresh();
    }

    void OnChanged() => Dispatcher.BeginInvoke(Refresh);

    void Refresh()
    {
        var t = app.Theme;
        int vol = app.Volume.Volume;
        bool muted = app.Volume.Muted;

        Glyph.Text = muted ? "" : vol == 0 ? "" : vol < 34 ? "" : vol < 67 ? "" : "";
        Line1.Text = muted ? "Stumm" : $"{vol} %";
        Line2.Text = ShortName(app.Volume.DeviceName);

        var text = new SolidColorBrush(t.Text);
        Glyph.Foreground = text;
        Line2.Foreground = text;
        Line1.Foreground = new SolidColorBrush(t.Accent);
        Root.Background = hovered ? new SolidColorBrush(t.Hover) : idle;
        Root.ToolTip = $"{app.Volume.DeviceName}\nLautstärke {vol} %{(muted ? " · stumm" : "")}\n\n" +
                       "Mausrad: Lautstärke · Mittelklick: stumm\nKlick: Diagnose · Rechtsklick: Menü";

        Host?.Reposition();
    }

    /// <summary>"Kopfhörer (2- SteelSeries Arctis Nova 5)" -> "Arctis Nova 5".</summary>
    static string ShortName(string name)
    {
        int a = name.IndexOf('('), b = name.LastIndexOf(')');
        if (a >= 0 && b > a + 1) name = name[(a + 1)..b];
        name = System.Text.RegularExpressions.Regex.Replace(name, @"^\d+-\s*", "");   // "2- " duplicate-device prefix
        return name.StartsWith("SteelSeries ", StringComparison.OrdinalIgnoreCase) ? name[12..] : name;
    }

    internal Size MeasureContent()
    {
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Root.DesiredSize;
    }

    void OnWheel(object sender, MouseWheelEventArgs e)
    {
        app.Volume.Volume += e.Delta > 0 ? 2 : -2;
        e.Handled = true;
    }

    void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle) app.Volume.Muted = !app.Volume.Muted;
        else if (e.ChangedButton == MouseButton.Left) app.ShowDiagnostics();
    }

    ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        MenuItem Item(string header, Action action, bool? isChecked = null)
        {
            var mi = new MenuItem { Header = header, IsCheckable = isChecked.HasValue, IsChecked = isChecked ?? false };
            mi.Click += (_, _) => action();
            menu.Items.Add(mi);
            return mi;
        }

        Item("Diagnose anzeigen", app.ShowDiagnostics);
        Item("Jetzt neu andocken", () => Host?.Dock("Manuell"));
        menu.Items.Add(new Separator());
        var embed = Item("In die Taskleiste einbetten", () => Host?.SetMode(HostMode.Embedded), true);
        var overlay = Item("Über der Taskleiste schweben (Fallback)", () => Host?.SetMode(HostMode.Overlay), true);
        menu.Items.Add(new Separator());
        Item("Beenden", app.Quit);

        menu.Opened += (_, _) =>
        {
            embed.IsChecked = Host?.Mode == HostMode.Embedded;
            overlay.IsChecked = Host?.Mode == HostMode.Overlay;
        };
        return menu;
    }
}
