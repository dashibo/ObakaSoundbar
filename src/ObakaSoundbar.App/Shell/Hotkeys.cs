using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace ObakaSoundbar.App.Shell;

/// <summary>A key with modifiers, stored as "Ctrl+Alt+V" and shown as "Strg + Alt + V".</summary>
public readonly record struct Hotkey(ModifierKeys Modifiers, Key Key)
{
    public static readonly Hotkey None = new(ModifierKeys.None, Key.None);
    public bool IsEmpty => Key == Key.None;

    public static Hotkey Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return None;
        var mods = ModifierKeys.None;
        var key = Key.None;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": mods |= ModifierKeys.Control; break;
                case "alt": mods |= ModifierKeys.Alt; break;
                case "shift": mods |= ModifierKeys.Shift; break;
                case "win": mods |= ModifierKeys.Windows; break;
                default: if (Enum.TryParse<Key>(part, true, out var k)) key = k; break;
            }
        }
        return key == Key.None ? None : new Hotkey(mods, key);
    }

    /// <summary>Invariant form for settings.json.</summary>
    public string Serialize() => IsEmpty ? "" : Join("Ctrl", "Alt", "Shift", "Win", Key.ToString(), "+");

    /// <summary>German display form.</summary>
    public string Display => IsEmpty ? "Nicht belegt" : Join("Strg", "Alt", "Umschalt", "Win", KeyName(Key), " + ");

    string Join(string ctrl, string alt, string shift, string win, string key, string sep)
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add(ctrl);
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add(alt);
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add(shift);
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add(win);
        parts.Add(key);
        return string.Join(sep, parts);
    }

    static string KeyName(Key k) => k switch
    {
        >= Key.D0 and <= Key.D9 => ((int)(k - Key.D0)).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => $"Num {(int)(k - Key.NumPad0)}",
        Key.Space => "Leertaste",
        Key.OemPlus => "+",
        Key.OemMinus => "-",
        _ => k.ToString(),
    };
}

/// <summary>System-wide hotkeys via RegisterHotKey on a hidden message window.</summary>
internal sealed class HotkeyManager : IDisposable
{
    const int WM_HOTKEY = 0x0312;
    const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

    readonly HwndSource window;
    readonly Dictionary<int, Action> actions = [];

    public HotkeyManager()
    {
        window = new HwndSource(new HwndSourceParameters("ObakaSoundbar.Hotkeys") { ParentWindow = new IntPtr(-3) /* HWND_MESSAGE */ });
        window.AddHook(Hook);
    }

    /// <returns>false when another program already uses the combination.</returns>
    public bool Register(int id, Hotkey hotkey, Action action)
    {
        UnregisterHotKey(window.Handle, id);
        actions.Remove(id);
        if (hotkey.IsEmpty) return true;

        uint mods = MOD_NOREPEAT;
        if (hotkey.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= MOD_ALT;
        if (hotkey.Modifiers.HasFlag(ModifierKeys.Control)) mods |= MOD_CONTROL;
        if (hotkey.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= MOD_SHIFT;
        if (hotkey.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= MOD_WIN;
        if (!RegisterHotKey(window.Handle, id, mods, (uint)KeyInterop.VirtualKeyFromKey(hotkey.Key))) return false;
        actions[id] = action;
        return true;
    }

    IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            action();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (int id in actions.Keys) UnregisterHotKey(window.Handle, id);
        window.Dispose();
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
