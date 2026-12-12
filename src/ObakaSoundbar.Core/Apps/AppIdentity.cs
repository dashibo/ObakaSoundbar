using System.Diagnostics;
using System.IO;
using ObakaSoundbar.Core.Interop;

namespace ObakaSoundbar.Core.Apps;

/// <summary>Display name, executable and the ids under which an app may announce media sessions.</summary>
internal sealed class AppIdentity
{
    public required string Name { get; init; }
    public string? ExePath { get; init; }
    public HashSet<string> AppIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static AppIdentity Resolve(int rootPid, ProcessCatalog catalog, string? sessionDisplayName)
    {
        var path = Win32.ImagePath((uint)rootPid);
        var exe = path != null ? Path.GetFileName(path) : catalog.ExeName(rootPid);
        var identity = new AppIdentity { Name = DisplayName(path, exe, sessionDisplayName), ExePath = path };
        if (exe != null)
        {
            identity.AppIds.Add(exe);
            identity.AppIds.Add(Path.GetFileNameWithoutExtension(exe));
        }
        if (Win32.PackagedAumid((uint)rootPid) is { } aumid) identity.AppIds.Add(aumid);
        return identity;
    }

    static string DisplayName(string? path, string? exe, string? sessionDisplayName)
    {
        // Session names are often resource references ("@%SystemRoot%\...") or empty.
        if (!string.IsNullOrWhiteSpace(sessionDisplayName) && !sessionDisplayName.StartsWith('@')) return sessionDisplayName;
        if (path != null)
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrWhiteSpace(info.FileDescription)) return info.FileDescription.Trim();
                if (!string.IsNullOrWhiteSpace(info.ProductName)) return info.ProductName.Trim();
            }
            catch (IOException) { }
        }
        return exe != null ? Path.GetFileNameWithoutExtension(exe) : "Unbekannte App";
    }
}

/// <summary>
/// Win32 apps such as Firefox set an explicit AppUserModelId on their windows and use it for
/// their media session ("308046B0AF4A39CB"), so we read it from every visible top-level window.
/// </summary>
internal static class WindowAppIds
{
    public static Dictionary<int, HashSet<string>> Scan()
    {
        var result = new Dictionary<int, HashSet<string>>();
        var iid = typeof(IPropertyStore).GUID;
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd)) return true;
            Win32.GetWindowThreadProcessId(hwnd, out uint pid);
            if (Win32.SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store == null) return true;
            try
            {
                if (CoreAudio.GetString(store, CoreAudio.PKEY_AppUserModel_ID) is { Length: > 0 } id)
                {
                    if (!result.TryGetValue((int)pid, out var set)) result[(int)pid] = set = new(StringComparer.OrdinalIgnoreCase);
                    set.Add(id);
                }
            }
            finally { CoreAudio.Release(store); }
            return true;
        }, IntPtr.Zero);
        return result;
    }
}
