using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ObakaSoundbar.App.Shell;
using ObakaSoundbar.Core.Mixer;
using ObakaSoundbar.Core.Updates;

namespace ObakaSoundbar.App.Options;

public enum HotkeyAction { Mixer, Mic, NextDevice, MuteAll }

/// <summary>What the settings window needs from the running app.</summary>
internal interface ISettingsHost
{
    Shell.Settings Settings { get; }
    void Save();
    void ApplyWidget();
    void ApplyAccent();
    bool SetAutostart(bool enabled);
    /// <summary>Registers all hotkeys from the settings; returns the actions whose combination is taken.</summary>
    IReadOnlySet<HotkeyAction> ApplyHotkeys();
    void SuspendHotkeys();
    IReadOnlyDictionary<string, RememberedVolume> SavedVolumes { get; }
    void ForgetVolume(string exe);
    void ForgetAllVolumes();
    string Version { get; }
    void OpenLogFolder();

    ReleaseInfo? AvailableUpdate { get; }
    /// <summary>Asks GitHub for the latest release; returns a message for the user.</summary>
    Task<string> CheckForUpdateAsync();
    /// <summary>Asks for confirmation, downloads, verifies and restarts. Returns an error message or null.</summary>
    Task<string?> InstallUpdateAsync(IProgress<int> progress);
    void OpenReleasePage();
}

public sealed record SavedVolumeItem(string Exe, string Text);

public sealed partial class SettingsViewModel : ObservableObject
{
    readonly ISettingsHost host;
    readonly Shell.Settings s;
    bool loading;

    [ObservableProperty] private bool autostart;
    [ObservableProperty] private bool batteryNotifications;
    [ObservableProperty] private bool widgetEnabled;
    [ObservableProperty] private WidgetSize widgetSize;
    [ObservableProperty] private bool widgetShowsBattery;
    [ObservableProperty] private bool overlayMode;
    [ObservableProperty] private bool rememberVolumes;
    [ObservableProperty] private bool accentFromCover;

    [ObservableProperty] private string hotkeyMixer = "";
    [ObservableProperty] private string hotkeyMic = "";
    [ObservableProperty] private string hotkeyNextDevice = "";
    [ObservableProperty] private string hotkeyMuteAll = "";
    [ObservableProperty] private string hotkeyMixerStatus = "";
    [ObservableProperty] private string hotkeyMicStatus = "";
    [ObservableProperty] private string hotkeyNextDeviceStatus = "";
    [ObservableProperty] private string hotkeyMuteAllStatus = "";
    [ObservableProperty] private HotkeyAction? recording;

    public ObservableCollection<SavedVolumeItem> SavedVolumes { get; } = [];
    public string Version => host.Version;

    internal SettingsViewModel(ISettingsHost host)
    {
        this.host = host;
        s = host.Settings;
        loading = true;
        Autostart = Shell.Autostart.IsEnabled;
        BatteryNotifications = s.BatteryNotifications;
        WidgetEnabled = s.WidgetEnabled;
        WidgetSize = s.WidgetSize;
        WidgetShowsBattery = s.WidgetShowsBattery;
        OverlayMode = s.WidgetMode == HostMode.Overlay;
        RememberVolumes = s.RememberVolumes;
        AccentFromCover = s.AccentFromCover;
        loading = false;
        RefreshHotkeys(host.ApplyHotkeys());
        RefreshVolumes();
        InitUpdates();
    }

    partial void OnAutostartChanged(bool value)
    {
        if (loading) return;
        if (!host.SetAutostart(value)) { loading = true; Autostart = !value; loading = false; }
    }

    partial void OnBatteryNotificationsChanged(bool value) => Store(() => s.BatteryNotifications = value);
    partial void OnWidgetEnabledChanged(bool value) => Store(() => s.WidgetEnabled = value, host.ApplyWidget);
    partial void OnWidgetSizeChanged(WidgetSize value) => Store(() => s.WidgetSize = value, host.ApplyWidget);
    partial void OnWidgetShowsBatteryChanged(bool value) => Store(() => s.WidgetShowsBattery = value, host.ApplyWidget);
    partial void OnOverlayModeChanged(bool value) => Store(() => s.WidgetMode = value ? HostMode.Overlay : HostMode.Embedded, host.ApplyWidget);
    partial void OnRememberVolumesChanged(bool value) => Store(() => s.RememberVolumes = value);
    partial void OnAccentFromCoverChanged(bool value) => Store(() => s.AccentFromCover = value, host.ApplyAccent);

    void Store(Action write, Action? apply = null)
    {
        if (loading) return;
        write();
        host.Save();
        apply?.Invoke();
    }

    // ---- Hotkeys -------------------------------------------------------------------------

    public void StartRecording(HotkeyAction action)
    {
        host.SuspendHotkeys();   // otherwise the current combination would trigger instead of reaching the window
        Recording = action;
        SetText(action, "Tastenkombination drücken …");
        SetStatus(action, "Esc bricht ab, Entf löscht das Kürzel.");
    }

    public void StopRecording(Hotkey? result)
    {
        if (Recording is not { } action) return;
        Recording = null;
        if (result is { } hk)
        {
            var text = hk.Serialize();
            switch (action)
            {
                case HotkeyAction.Mixer: s.HotkeyMixer = text; break;
                case HotkeyAction.Mic: s.HotkeyMic = text; break;
                case HotkeyAction.NextDevice: s.HotkeyNextDevice = text; break;
                case HotkeyAction.MuteAll: s.HotkeyMuteAll = text; break;
            }
            host.Save();
        }
        RefreshHotkeys(host.ApplyHotkeys());
    }

    void RefreshHotkeys(IReadOnlySet<HotkeyAction> taken)
    {
        HotkeyMixer = Hotkey.Parse(s.HotkeyMixer).Display;
        HotkeyMic = Hotkey.Parse(s.HotkeyMic).Display;
        HotkeyNextDevice = Hotkey.Parse(s.HotkeyNextDevice).Display;
        HotkeyMuteAll = Hotkey.Parse(s.HotkeyMuteAll).Display;
        foreach (var a in Enum.GetValues<HotkeyAction>())
            SetStatus(a, taken.Contains(a) ? "Schon von einer anderen App belegt. Bitte eine andere Kombination wählen." : "");
    }

    void SetText(HotkeyAction a, string text)
    {
        switch (a)
        {
            case HotkeyAction.Mixer: HotkeyMixer = text; break;
            case HotkeyAction.Mic: HotkeyMic = text; break;
            case HotkeyAction.NextDevice: HotkeyNextDevice = text; break;
            case HotkeyAction.MuteAll: HotkeyMuteAll = text; break;
        }
    }

    void SetStatus(HotkeyAction a, string text)
    {
        switch (a)
        {
            case HotkeyAction.Mixer: HotkeyMixerStatus = text; break;
            case HotkeyAction.Mic: HotkeyMicStatus = text; break;
            case HotkeyAction.NextDevice: HotkeyNextDeviceStatus = text; break;
            case HotkeyAction.MuteAll: HotkeyMuteAllStatus = text; break;
        }
    }

    // ---- Remembered volumes -------------------------------------------------------------

    [ObservableProperty] private bool hasSavedVolumes;

    /// <summary>Called on open and every few seconds while the window is open; only touches the list on change.</summary>
    public void RefreshVolumes()
    {
        var items = host.SavedVolumes.OrderBy(p => p.Key)
            .Select(p => new SavedVolumeItem(p.Key, p.Value.Muted ? $"{p.Value.Volume * 100:0} % · stumm" : $"{p.Value.Volume * 100:0} %"))
            .ToList();
        if (!items.SequenceEqual(SavedVolumes))
        {
            SavedVolumes.Clear();
            foreach (var item in items) SavedVolumes.Add(item);
        }
        HasSavedVolumes = SavedVolumes.Count > 0;
    }

    [RelayCommand]
    void Forget(string exe)
    {
        host.ForgetVolume(exe);
        RefreshVolumes();
    }

    [RelayCommand]
    void ForgetAll()
    {
        host.ForgetAllVolumes();
        RefreshVolumes();
    }

    [RelayCommand]
    void OpenLog() => host.OpenLogFolder();

    // ---- Updates --------------------------------------------------------------------------

    [ObservableProperty] private bool checkUpdates;
    [ObservableProperty] private string updateStatus = "";
    [ObservableProperty] private bool hasUpdate;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(CheckNowCommand), nameof(InstallCommand))]
    private bool updateBusy;

    partial void OnCheckUpdatesChanged(bool value) => Store(() => s.CheckUpdates = value);

    internal void InitUpdates()
    {
        loading = true;
        CheckUpdates = s.CheckUpdates;
        loading = false;
        HasUpdate = host.AvailableUpdate != null;
        UpdateStatus = host.AvailableUpdate is { } r ? $"Version {r.Version.ToString(3)} ist verfügbar."
            : s.LastUpdateCheck is { } t ? $"Zuletzt geprüft am {t:dd.MM.yyyy, HH:mm} Uhr."
            : "Noch nicht geprüft.";
    }

    bool NotBusy() => !UpdateBusy;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    async Task CheckNow()
    {
        UpdateBusy = true;
        UpdateStatus = "Prüfe …";
        UpdateStatus = await host.CheckForUpdateAsync();
        HasUpdate = host.AvailableUpdate != null;
        UpdateBusy = false;
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    async Task Install()
    {
        UpdateBusy = true;
        var progress = new Progress<int>(p => UpdateStatus = $"Lade herunter … {p} %");
        var error = await host.InstallUpdateAsync(progress);
        if (error != null) UpdateStatus = error;
        UpdateBusy = false;
    }

    [RelayCommand]
    void ReleaseNotes() => host.OpenReleasePage();
}
