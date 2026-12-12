using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ObakaSoundbar.Core.Layout;
using static ObakaSoundbar.App.Shell.TaskbarNative;

namespace ObakaSoundbar.App.Shell;

public enum HostMode
{
    /// <summary>Widget is a child window of Shell_TrayWnd (like SteelSeries GG). Verified in Phase 0.</summary>
    Embedded,
    /// <summary>Fallback: top-level window owned by the taskbar, kept topmost above it.</summary>
    Overlay,
}

/// <summary>The window the host docks. Implemented by the taskbar widget.</summary>
internal interface IDockable
{
    /// <summary>Desired size in device-independent pixels.</summary>
    Size MeasureContent();
}

/// <summary>
/// Puts a WPF window into the Windows 11 taskbar, left of the notification area and of any
/// other widget already docked there (e.g. SteelSeries GG), and keeps it there across Explorer
/// restarts, taskbar size and DPI changes. Taken over from spikes/TaskbarSpike.
/// </summary>
internal sealed class TaskbarHost(HostMode mode, Func<Window> factory)
{
    static readonly HashSet<string> SystemClasses =
    [
        "Windows.UI.Composition.DesktopWindowContentBridge", "Windows.UI.Input.InputSite.WindowClass",
        "Windows.UI.Core.CoreWindow", "Start", "TrayDummySearchControl", "TrayNotifyWnd",
        "ReBarWindow32", "MSTaskSwWClass", "MSTaskListWClass",
    ];

    readonly DispatcherTimer watchdog = new() { Interval = TimeSpan.FromMilliseconds(400) };   // neighbours can resize at any time
    HwndSource? listener;
    uint taskbarCreatedMsg;
    Window? win;
    IntPtr hwnd, taskbar;
    RECT lastTarget;
    bool running, replacing;

    public HostMode Mode { get; private set; } = mode;
    public bool IsRunning => running;

    /// <summary>Widget bounds in screen pixels and the taskbar's scale factor, for placing the flyout.</summary>
    public RECT WidgetRect => lastTarget;
    public double Scale { get; private set; } = 1;

    public void Start()
    {
        if (running) return;
        running = true;
        if (listener == null)
        {
            // Explorer broadcasts "TaskbarCreated" to top-level windows after a restart; the widget is a
            // child window and would miss it, so a hidden top-level window listens.
            taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
            listener = new HwndSource(new HwndSourceParameters("ObakaSoundbar.TaskbarListener")
            {
                Width = 0, Height = 0,
                WindowStyle = unchecked((int)WS_POPUP),
                ExtendedWindowStyle = (int)WS_EX_TOOLWINDOW,
            });
            listener.AddHook(ListenerHook);
            watchdog.Tick += (_, _) => Check();
        }
        watchdog.Start();
        Dock("Start");
    }

    public void Stop()
    {
        if (!running) return;
        running = false;
        watchdog.Stop();
        DestroyWidget();
        AppLog.Write("Widget ausgeblendet");
    }

    public void SetMode(HostMode newMode)
    {
        if (newMode == Mode) return;
        Mode = newMode;
        AppLog.Write($"Widget-Modus: {Mode}");
        if (!running) return;
        DestroyWidget();
        Dock("Moduswechsel");
    }

    IntPtr ListenerHook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if ((uint)msg == taskbarCreatedMsg && running)
        {
            AppLog.Write("TaskbarCreated – Explorer wurde neu gestartet");
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            t.Tick += (_, _) => { t.Stop(); Dock("TaskbarCreated"); };
            t.Start();
        }
        return IntPtr.Zero;
    }

    void Check()
    {
        if (!running) return;
        var current = FindWindow("Shell_TrayWnd", null);
        if (current == IntPtr.Zero) return;   // Explorer is restarting
        if (win == null || !IsWindow(hwnd)) { Dock("Widget-Fenster fehlte"); return; }
        if (current != taskbar) { Dock("Neue Taskleiste"); return; }
        if (Mode == HostMode.Embedded && GetParent(hwnd) is var parent && parent != taskbar)
        {
            Dock($"Parent verloren, war 0x{parent:X} {(parent == IntPtr.Zero ? "" : ClassOf(parent))}, Stil 0x{(long)GetWindowLongPtr(hwnd, GWL_STYLE):X}");
            return;
        }
        if (Mode == HostMode.Overlay)
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        Reposition();
    }

    public void Dock(string reason)
    {
        if (!running) return;
        taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero) return;

        if (win == null || !IsWindow(hwnd)) CreateWidget();

        ChangeStyle(hwnd, GWL_EXSTYLE, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, WS_EX_APPWINDOW);
        if (Mode == HostMode.Embedded)
        {
            ChangeStyle(hwnd, GWL_STYLE, WS_CHILD | WS_CLIPSIBLINGS, WS_POPUP);   // before SetParent, per docs
            SetParent(hwnd, taskbar);
        }
        else
        {
            SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, taskbar);   // owned windows stay above their owner
        }

        lastTarget = default;
        AppLog.Write($"Widget angedockt ({reason}, {Mode})");
        Reposition();
        if (!win!.IsVisible) win.Show();
        Reposition(force: true);
    }

    void CreateWidget()
    {
        win = factory();
        var created = win;
        created.Closed += (_, _) =>
        {
            if (win != created) return;
            if (running && !replacing) AppLog.Write("Widget-Fenster wurde zerstört");
            win = null;
            hwnd = IntPtr.Zero;
        };
        hwnd = new WindowInteropHelper(win).EnsureHandle();
    }

    void DestroyWidget()
    {
        replacing = true;
        win?.Close();
        replacing = false;
        win = null;
        hwnd = IntPtr.Zero;
        lastTarget = default;
    }

    public void Reposition(bool force = false)
    {
        if (win is not IDockable dockable || taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out var tb)) return;
        uint dpi = GetDpiForWindow(taskbar);
        Scale = (dpi == 0 ? 96 : dpi) / 96.0;

        var content = dockable.MeasureContent();
        int w = (int)Math.Ceiling(content.Width * Scale);
        int h = tb.Height;
        int trayLeft = TrayLeft(tb);
        var obstacles = Obstacles(tb);
        var span = TaskbarPlacement.Place(trayLeft, w, (int)Math.Round(2 * Scale), obstacles.Select(o => o.Span));
        int x = span.Left;
        var target = new RECT { Left = x, Top = tb.Top, Right = x + w, Bottom = tb.Top + h };
        if (!force && target.Equals(lastTarget)) return;
        lastTarget = target;
        AppLog.Write($"Widget-Position {x}–{x + w} · Infobereich ab {trayLeft} · DPI {dpi} · Nachbarn: " +
            (obstacles.Count == 0 ? "keine" : string.Join(", ", obstacles.Select(o => $"{o.Class} {o.Span.Left}–{o.Span.Right}"))));

        win.Width = w / Scale;
        win.Height = h / Scale;
        if (Mode == HostMode.Embedded)
        {
            var p = new POINT { X = x, Y = tb.Top };
            ScreenToClient(taskbar, ref p);
            SetWindowPos(hwnd, HWND_TOP, p.X, p.Y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
        else
        {
            SetWindowPos(hwnd, HWND_TOPMOST, x, tb.Top, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }

    /// <summary>Left edge of the notification area (or the taskbar's right edge).</summary>
    int TrayLeft(RECT tb)
    {
        var tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        return tray != IntPtr.Zero && GetWindowRect(tray, out var tr) && tr.Width > 0 ? tr.Left : tb.Right;
    }

    /// <summary>Other apps' windows docked in the taskbar (e.g. SteelSeries GG), with class name for the log.</summary>
    List<(Span Span, string Class)> Obstacles(RECT tb)
    {
        var list = new List<(Span, string)>();
        foreach (var c in DirectChildren(taskbar))
        {
            if (c == hwnd || !IsWindowVisible(c)) continue;
            var cls = ClassOf(c);
            if (SystemClasses.Contains(cls)) continue;
            if (GetWindowRect(c, out var r) && r.Width > 0 && r.Width < tb.Width / 3) list.Add((new Span(r.Left, r.Right), cls));
        }
        return list;
    }
}
