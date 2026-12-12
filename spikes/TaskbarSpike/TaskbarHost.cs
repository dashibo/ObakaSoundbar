using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using static ObakaSoundbar.TaskbarSpike.Native;

namespace ObakaSoundbar.TaskbarSpike;

internal enum HostMode
{
    /// <summary>Widget is a child window of Shell_TrayWnd (like SteelSeries GG / TrafficMonitor).</summary>
    Embedded,
    /// <summary>Fallback: top-level window owned by the taskbar, kept topmost above it.</summary>
    Overlay,
}

/// <summary>
/// Puts the widget into the Windows 11 taskbar, left of the notification area and of any
/// other widget already docked there, and keeps it there across Explorer restarts,
/// taskbar size and DPI changes.
/// </summary>
internal sealed class TaskbarHost(HostMode mode, Func<WidgetWindow> factory)
{
    // Children of Shell_TrayWnd that belong to Windows itself; everything else next to the
    // notification area is treated as another app's widget and we dock to its left.
    static readonly HashSet<string> SystemClasses =
    [
        "Windows.UI.Composition.DesktopWindowContentBridge", "Windows.UI.Input.InputSite.WindowClass",
        "Windows.UI.Core.CoreWindow", "Start", "TrayDummySearchControl", "TrayNotifyWnd",
        "ReBarWindow32", "MSTaskSwWClass", "MSTaskListWClass",
    ];

    readonly DispatcherTimer watchdog = new() { Interval = TimeSpan.FromMilliseconds(750) };
    HwndSource? listener;
    uint taskbarCreatedMsg;
    WidgetWindow? win;
    IntPtr hwnd, taskbar;
    RECT lastTarget;
    bool stopping, replacing;

    public HostMode Mode { get; private set; } = mode;
    public int DockCount { get; private set; }
    public string Status { get; private set; } = "Startet…";
    public int AnchorRight { get; private set; }
    public RECT WidgetRect => lastTarget;

    public void Start()
    {
        // Explorer broadcasts "TaskbarCreated" to all top-level windows after it (re)creates the
        // taskbar. Our widget is a child window and would miss it, so a hidden top-level window listens.
        taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
        listener = new HwndSource(new HwndSourceParameters("ObakaSoundbar.Listener")
        {
            Width = 0, Height = 0,
            WindowStyle = unchecked((int)WS_POPUP),
            ExtendedWindowStyle = (int)WS_EX_TOOLWINDOW,
        });
        listener.AddHook(ListenerHook);

        watchdog.Tick += (_, _) => Check();
        watchdog.Start();
        Dock("Start");
    }

    public void Stop()
    {
        stopping = true;
        watchdog.Stop();
        win?.Close();
        listener?.Dispose();
    }

    public void SetMode(HostMode newMode)
    {
        if (newMode == Mode) return;
        Mode = newMode;
        Log.Write($"Modus gewechselt: {Mode}");
        // Switching between child and top-level is cleanest with a fresh window.
        DestroyWidget();
        Dock("Moduswechsel");
    }

    IntPtr ListenerHook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if ((uint)msg == taskbarCreatedMsg)
        {
            Log.Write("TaskbarCreated empfangen – Explorer wurde neu gestartet");
            // Give the new taskbar a moment to lay out its notification area.
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            t.Tick += (_, _) => { t.Stop(); Dock("TaskbarCreated"); };
            t.Start();
        }
        return IntPtr.Zero;
    }

    void Check()
    {
        if (stopping) return;
        var current = FindWindow("Shell_TrayWnd", null);
        if (current == IntPtr.Zero) { Status = "Warte auf die Taskleiste…"; return; }
        if (win == null || !IsWindow(hwnd)) { Dock("Widget-Fenster fehlte"); return; }
        if (current != taskbar) { Dock("Neue Taskleiste gefunden"); return; }
        if (Mode == HostMode.Embedded && GetParent(hwnd) != taskbar) { Dock("Parent verloren"); return; }
        if (Mode == HostMode.Overlay)
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        Reposition();
    }

    public void Dock(string reason)
    {
        if (stopping) return;
        taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero) { Status = "Taskleiste nicht gefunden"; Log.Write(Status); return; }

        if (win == null || !IsWindow(hwnd)) CreateWidget();

        ChangeStyle(hwnd, GWL_EXSTYLE, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, WS_EX_APPWINDOW);
        if (Mode == HostMode.Embedded)
        {
            // Per SetParent docs: switch POPUP -> CHILD before reparenting.
            ChangeStyle(hwnd, GWL_STYLE, WS_CHILD | WS_CLIPSIBLINGS, WS_POPUP);
            SetParent(hwnd, taskbar);
        }
        else
        {
            // Owned windows always stay above their owner, so the taskbar can never cover us.
            SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, taskbar);
        }

        DockCount++;
        lastTarget = default;
        Log.Write($"Angedockt ({reason}) · Modus {Mode} · Taskleiste 0x{taskbar:X}");
        Reposition();
        if (!win!.IsVisible) win.Show();
        Reposition(force: true);
    }

    void CreateWidget()
    {
        win = factory();
        win.Host = this;
        var created = win;
        created.Closed += (_, _) =>
        {
            if (win != created) return;
            if (!stopping && !replacing) Log.Write("Widget-Fenster wurde zerstört (z. B. Explorer beendet)");
            win = null;
            hwnd = IntPtr.Zero;
        };
        hwnd = new WindowInteropHelper(win).EnsureHandle();
        Log.Write($"Widget-Fenster erstellt 0x{hwnd:X}");
    }

    void DestroyWidget()
    {
        replacing = true;
        win?.Close();
        replacing = false;
        win = null;
        hwnd = IntPtr.Zero;
    }

    public void Reposition(bool force = false)
    {
        if (win == null || taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out var tb)) return;
        uint dpi = GetDpiForWindow(taskbar);
        double scale = (dpi == 0 ? 96 : dpi) / 96.0;

        AnchorRight = FindAnchorRight(tb);
        var content = win.MeasureContent();
        int w = (int)Math.Ceiling(content.Width * scale);
        int h = tb.Height;
        int x = AnchorRight - w - (int)Math.Round(2 * scale);
        var target = new RECT { Left = x, Top = tb.Top, Right = x + w, Bottom = tb.Top + h };
        if (!force && target.Equals(lastTarget)) return;
        lastTarget = target;

        win.Width = w / scale;
        win.Height = h / scale;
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
        Status = $"OK · {target}";
        Log.Write($"Position {target} · DPI {dpi} · Anker rechts bei {AnchorRight}");
    }

    /// <summary>
    /// The x coordinate our widget's right edge should touch: the left edge of the notification
    /// area, moved further left past every foreign widget that sits directly next to it.
    /// </summary>
    int FindAnchorRight(RECT tb)
    {
        int right = tb.Right;
        var tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray != IntPtr.Zero && GetWindowRect(tray, out var tr) && tr.Width > 0) right = tr.Left;

        var others = new List<RECT>();
        foreach (var c in DirectChildren(taskbar))
        {
            if (c == hwnd || !IsWindowVisible(c) || SystemClasses.Contains(ClassOf(c))) continue;
            if (GetWindowRect(c, out var r) && r.Width > 0 && r.Width < tb.Width / 3) others.Add(r);
        }

        for (bool moved = true; moved;)
        {
            moved = false;
            foreach (var r in others)
            {
                if (r.Left < right && r.Right <= right + 2 && r.Right >= right - 16)
                {
                    right = r.Left;
                    moved = true;
                }
            }
        }
        return right;
    }

    public string Describe()
    {
        GetWindowRect(taskbar, out var tb);
        var parent = hwnd == IntPtr.Zero ? IntPtr.Zero : GetParent(hwnd);
        var lines = new List<string>
        {
            $"Modus          {Mode}",
            $"Status         {Status}",
            $"Taskleiste     0x{taskbar:X} · {tb} · DPI {GetDpiForWindow(taskbar)}",
            $"Widget         0x{hwnd:X} · Parent 0x{parent:X} {(parent == taskbar && parent != IntPtr.Zero ? "(Taskleiste)" : "")}",
            $"Position       {lastTarget}",
            $"Anker rechts   {AnchorRight}",
            $"Andockvorgänge {DockCount}",
            "",
            "Fremde Fenster in der Taskleiste:",
        };
        foreach (var c in DirectChildren(taskbar))
        {
            var cls = ClassOf(c);
            if (c == hwnd || SystemClasses.Contains(cls)) continue;
            GetWindowRect(c, out var r);
            lines.Add($"  0x{c:X} {cls} · {r}{(IsWindowVisible(c) ? "" : " · unsichtbar")}");
        }
        return string.Join(Environment.NewLine, lines);
    }
}
