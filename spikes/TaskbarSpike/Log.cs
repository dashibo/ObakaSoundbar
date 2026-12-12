using System.IO;

namespace ObakaSoundbar.TaskbarSpike;

/// <summary>Tiny logger: spike.log next to the EXE plus the last lines in memory for the diagnostics window.</summary>
internal static class Log
{
    static readonly object Gate = new();
    static readonly List<string> Recent = [];
    static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "spike.log");

    public static event Action? Changed;

    public static void Write(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff}  {message}";
        lock (Gate)
        {
            Recent.Add(line);
            if (Recent.Count > 60) Recent.RemoveAt(0);
            try { File.AppendAllText(FilePath, line + Environment.NewLine); } catch (IOException) { }
        }
        Changed?.Invoke();
    }

    public static string[] Snapshot()
    {
        lock (Gate) return [.. Recent];
    }
}
