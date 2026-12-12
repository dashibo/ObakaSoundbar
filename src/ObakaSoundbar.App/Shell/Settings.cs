using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ObakaSoundbar.Core.Mixer;

namespace ObakaSoundbar.App.Shell;

public enum WidgetSize { Compact, Standard, Extended }

/// <summary>User settings in %APPDATA%\ObakaSoundbar\settings.json. Unknown or broken files fall back to defaults.</summary>
internal sealed class Settings
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ObakaSoundbar", "settings.json");

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    // Taskbar widget
    public bool WidgetEnabled { get; set; } = true;
    public WidgetSize WidgetSize { get; set; } = WidgetSize.Standard;
    public HostMode WidgetMode { get; set; } = HostMode.Embedded;
    public bool WidgetShowsBattery { get; set; } = true;

    // Headset
    public bool BatteryNotifications { get; set; } = true;

    // Hotkeys ("Alt+Win+V"; empty = off). Not Ctrl+Alt: that is AltGr on German keyboards (AltGr+M = µ).
    public string HotkeyMixer { get; set; } = "Alt+Win+V";
    public string HotkeyMic { get; set; } = "Alt+Win+N";   // Win+Alt+M and Win+Alt+K (Windows mic mute) are often taken
    public string HotkeyNextDevice { get; set; } = "Alt+Win+O";
    public string HotkeyMuteAll { get; set; } = "";

    // Volumes per app
    public bool RememberVolumes { get; set; } = true;
    public Dictionary<string, RememberedVolume> Volumes { get; set; } = [];

    // Look
    public bool AccentFromCover { get; set; }

    // Updates (opt-in: nothing is sent to GitHub unless this is on or you click "Jetzt prüfen")
    public bool CheckUpdates { get; set; }
    public DateTime? LastUpdateCheck { get; set; }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            AppLog.Write($"Einstellungen nicht lesbar, nutze Standardwerte: {ex.Message}");
        }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"Einstellungen nicht gespeichert: {ex.Message}");
        }
    }
}
