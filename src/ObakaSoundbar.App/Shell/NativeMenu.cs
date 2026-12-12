using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ObakaSoundbar.App.Shell;

/// <summary>
/// A plain Win32 popup menu (TrackPopupMenuEx). Used for the taskbar widget: as a child of the
/// taskbar it shares Explorer's input queue, and the taskbar takes activation back a moment after
/// a right click, which closes a WPF context menu at once. A native menu runs its own modal
/// loop from a hidden top-level window of ours and is not affected.
/// </summary>
internal sealed class NativeMenu
{
    readonly List<(string Text, bool Checked, Action? Action)> items = [];

    public void Add(string text, Action action, bool isChecked = false) => items.Add((text, isChecked, action));
    public void Separator() => items.Add(("", false, null));

    public void ShowAtCursor()
    {
        var menu = CreatePopupMenu();
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                var (text, isChecked, action) = items[i];
                if (action is null) AppendMenu(menu, MF_SEPARATOR, 0, null);
                else AppendMenu(menu, MF_STRING | (isChecked ? MF_CHECKED : 0), (nuint)(i + 1), text.Replace("&", "&&"));
            }

            var owner = Owner.Handle;
            GetCursorPos(out var pt);
            SetForegroundWindow(owner);   // otherwise the menu would not close on an outside click
            int cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN | TPM_RIGHTALIGN,
                pt.X, pt.Y, owner, IntPtr.Zero);
            PostMessage(owner, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero);   // documented workaround, see TrackPopupMenu
            if (cmd > 0 && cmd <= items.Count) items[cmd - 1].Action?.Invoke();
        }
        finally { DestroyMenu(menu); }
    }

    static HwndSource? owner;

    /// <summary>Hidden top-level window that owns the menu; created once, menus follow the system's dark mode.</summary>
    static HwndSource Owner
    {
        get
        {
            if (owner is not null) return owner;
            try
            {
                SetPreferredAppMode(1 /* AllowDark */);   // uxtheme #135, undocumented: dark menus in dark mode
                FlushMenuThemes();
            }
            catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { }
            owner = new HwndSource(new HwndSourceParameters("Obaka Soundbar Menu")
            {
                Width = 0, Height = 0, PositionX = -32000, PositionY = -32000,
                WindowStyle = unchecked((int)0x80000000),   // WS_POPUP, never shown
                ExtendedWindowStyle = 0x80,                 // WS_EX_TOOLWINDOW
            });
            return owner;
        }
    }

    const uint MF_STRING = 0x0, MF_CHECKED = 0x8, MF_SEPARATOR = 0x800;
    const uint TPM_RIGHTBUTTON = 0x2, TPM_RIGHTALIGN = 0x8, TPM_BOTTOMALIGN = 0x20, TPM_RETURNCMD = 0x100;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu, uint flags, nuint id, string? text);
    [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();
}
