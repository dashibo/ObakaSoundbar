using System.Runtime.InteropServices;
using ObakaSoundbar.Core.Interop;

namespace ObakaSoundbar.Core.Apps;

/// <summary>Snapshot of all processes (pid → parent, exe) to find an app's main process.</summary>
internal sealed class ProcessCatalog(IReadOnlyDictionary<int, (int Parent, string Exe)> processes)
{
    public static ProcessCatalog Capture()
    {
        var map = new Dictionary<int, (int, string)>();
        var snap = Win32.CreateToolhelp32Snapshot(Win32.TH32CS_SNAPPROCESS, 0);
        if (snap == Win32.INVALID_HANDLE_VALUE) return new ProcessCatalog(map);
        try
        {
            var e = new Win32.PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<Win32.PROCESSENTRY32W>() };
            for (bool ok = Win32.Process32FirstW(snap, ref e); ok; ok = Win32.Process32NextW(snap, ref e))
                map[(int)e.th32ProcessID] = ((int)e.th32ParentProcessID, e.szExeFile);
        }
        finally { Win32.CloseHandle(snap); }
        return new ProcessCatalog(map);
    }

    public string? ExeName(int pid) => processes.TryGetValue(pid, out var p) ? p.Exe : null;

    /// <summary>
    /// Browsers and Electron apps play audio from helper processes (chrome.exe → chrome.exe).
    /// Walk up the parent chain as long as the parent runs the same executable.
    /// </summary>
    public int RootOf(int pid)
    {
        int current = pid;
        for (int depth = 0; depth < 16; depth++)
        {
            if (!processes.TryGetValue(current, out var me)) break;
            if (me.Parent == current || !processes.TryGetValue(me.Parent, out var parent)) break;
            if (!string.Equals(parent.Exe, me.Exe, StringComparison.OrdinalIgnoreCase)) break;
            current = me.Parent;
        }
        return current;
    }
}
