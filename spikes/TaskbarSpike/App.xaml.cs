using System.Windows;

namespace ObakaSoundbar.TaskbarSpike;

public partial class App : Application
{
    Mutex? single;
    DiagnosticsWindow? diagnostics;

    internal Theme Theme { get; private set; } = null!;
    internal VolumeService Volume { get; private set; } = null!;
    internal TaskbarHost Host { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        single = new Mutex(true, @"Local\ObakaSoundbar.TaskbarSpike", out bool first);
        if (!first) { Shutdown(); return; }

        DispatcherUnhandledException += (_, ex) => { Log.Write($"Fehler: {ex.Exception}"); ex.Handled = true; };
        Log.Write($"Start · Windows {Environment.OSVersion.Version} · Argumente: {string.Join(' ', e.Args)}");

        Theme = new Theme();
        Volume = new VolumeService();
        var mode = e.Args.Contains("--overlay") ? HostMode.Overlay : HostMode.Embedded;
        Host = new TaskbarHost(mode, () => new WidgetWindow(this));
        Host.Start();

        if (e.Args.Contains("--diag")) ShowDiagnostics();
    }

    internal string[] LogLines() => [.. Log.Snapshot().Reverse()];

    internal void ShowDiagnostics()
    {
        if (diagnostics == null)
        {
            diagnostics = new DiagnosticsWindow(this);
            diagnostics.Closed += (_, _) => diagnostics = null;
            diagnostics.Show();
        }
        diagnostics.Activate();
    }

    internal void Quit()
    {
        Log.Write("Beendet");
        diagnostics?.Close();
        Host.Stop();
        Volume.Dispose();
        single?.ReleaseMutex();
        Shutdown();
    }
}
