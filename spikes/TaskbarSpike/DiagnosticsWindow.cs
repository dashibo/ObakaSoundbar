using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ObakaSoundbar.TaskbarSpike;

/// <summary>Plain window with the host's state and the recent log; the spike's "Go/No-Go" evidence.</summary>
internal sealed class DiagnosticsWindow : Window
{
    readonly App app;
    readonly TextBox text = new()
    {
        FontFamily = new FontFamily("Cascadia Mono, Consolas"),
        FontSize = 12,
        IsReadOnly = true,
        BorderThickness = new Thickness(0),
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    public DiagnosticsWindow(App app)
    {
        this.app = app;
        Title = "Obaka Soundbar · Taskleisten-Prototyp";
        Width = 760;
        Height = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Button Btn(string label, Action onClick)
        {
            var b = new Button { Content = label, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => onClick();
            return b;
        }

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        bar.Children.Add(Btn("Neu andocken", () => app.Host.Dock("Manuell")));
        bar.Children.Add(Btn("Modus wechseln", () =>
            app.Host.SetMode(app.Host.Mode == HostMode.Embedded ? HostMode.Overlay : HostMode.Embedded)));
        bar.Children.Add(Btn("Prototyp beenden", app.Quit));

        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        root.Children.Add(text);
        Content = root;

        Log.Changed += Refresh;
        Closed += (_, _) => Log.Changed -= Refresh;
        Refresh();
    }

    void Refresh() => Dispatcher.BeginInvoke(() =>
        text.Text = app.Host.Describe() + "\n\nLog (neueste zuerst):\n" + string.Join("\n", app.LogLines()));
}
