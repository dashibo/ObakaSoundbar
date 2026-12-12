using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ObakaSoundbar.Ui;

/// <summary>App icons (from the exe or the session's icon path) and media covers, cached and frozen.</summary>
internal static class ImageLoader
{
    static readonly Dictionary<string, ImageSource?> icons = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, ImageSource?> covers = [];

    public static ImageSource? Icon(string? exePath, string? iconPath)
    {
        var key = iconPath ?? exePath;
        if (key == null) return null;
        if (!icons.TryGetValue(key, out var image)) icons[key] = image = LoadIcon(exePath, iconPath);
        return image;
    }

    public static ImageSource? Cover(string? key, byte[]? bytes)
    {
        if (key == null || bytes == null) return null;
        if (covers.TryGetValue(key, out var image)) return image;
        if (covers.Count > 64) covers.Clear();
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 96;
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.EndInit();
            bmp.Freeze();
            image = bmp;
        }
        catch (Exception) { image = null; }
        return covers[key] = image;
    }

    static ImageSource? LoadIcon(string? exePath, string? iconPath)
    {
        if (iconPath != null)
        {
            // "@%SystemRoot%\System32\AudioSrv.Dll,-203"
            var path = Environment.ExpandEnvironmentVariables(iconPath.TrimStart('@'));
            int index = 0, comma = path.LastIndexOf(',');
            if (comma > 0 && int.TryParse(path[(comma + 1)..], out index)) path = path[..comma];
            if (FromFile(path, index) is { } fromSession) return fromSession;
        }
        return exePath != null ? FromFile(exePath, 0) : null;
    }

    static ImageSource? FromFile(string path, int index)
    {
        var large = new IntPtr[1];
        if (ExtractIconEx(path, index, large, null, 1) == 0 || large[0] == IntPtr.Zero) return null;
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(large[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally { DestroyIcon(large[0]); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern uint ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);
}
