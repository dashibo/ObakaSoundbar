using System.IO;

namespace ObakaSoundbar.App.Shell;

/// <summary>Small diagnostic log (soundbar.log next to the EXE), capped at about 512 KB.</summary>
internal static class AppLog
{
    static readonly object Gate = new();
    static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "soundbar.log");

    public static void Write(string message)
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 512 * 1024) File.Delete(FilePath);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
