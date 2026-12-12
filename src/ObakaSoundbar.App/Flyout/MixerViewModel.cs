using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ObakaSoundbar.Core.Audio;
using ObakaSoundbar.Core.Headset;
using ObakaSoundbar.Core.Mixer;
using ObakaSoundbar.Ui;

namespace ObakaSoundbar.App.Flyout;

/// <summary>State of the mixer flyout: master volume, filter and the app rows.</summary>
public sealed partial class MixerViewModel : ObservableObject
{
    readonly MixerService mixer;
    readonly Dispatcher ui;
    readonly Dictionary<string, long> firstSeen = [];
    long nextOrder;
    MixerSnapshot? latest;
    int pending;
    bool applyingMaster;
    DateTime masterTouchedUntil;

    public ObservableCollection<AppItemViewModel> Apps { get; } = [];

    /// <summary>When false (flyout hidden) only the summary is updated, not the rows.</summary>
    public bool IsLive { get; set; }

    [ObservableProperty] private bool showAll;
    [ObservableProperty] private double masterVolume;
    [ObservableProperty] private bool masterMuted;
    [ObservableProperty] private double masterPeak;
    [ObservableProperty] private string deviceName = "";
    [ObservableProperty] private string playingText = "Stille";
    [ObservableProperty] private bool isEmpty;
    [ObservableProperty] private int playingCount;

    // Headset and microphone (footer)
    [ObservableProperty] private bool hasHeadset;
    [ObservableProperty] private string headsetName = "";
    [ObservableProperty] private string headsetLine = "";
    [ObservableProperty] private string headsetGlyph = HeadsetText.HeadphoneGlyph;
    [ObservableProperty] private bool headsetLow;
    [ObservableProperty] private bool hasMic;
    [ObservableProperty] private bool micMuted;
    [ObservableProperty] private string micName = "";

    /// <summary>Active output devices, for the device menu.</summary>
    public IReadOnlyList<OutputDevice> Devices => latest?.Devices ?? [];

    /// <summary>Raised on the UI thread when the number of playing apps changes (tray tooltip).</summary>
    public event Action? SummaryChanged;

    public MixerViewModel(MixerService mixer, Dispatcher ui)
    {
        this.mixer = mixer;
        this.ui = ui;
        // Snapshots arrive up to 30×/s from background threads: keep the newest, apply once per frame.
        mixer.Updated += s =>
        {
            latest = s;
            if (Interlocked.Exchange(ref pending, 1) == 0) ui.BeginInvoke(Apply, DispatcherPriority.Background);
        };
        mixer.Headset.Updated += h => ui.BeginInvoke(() => ApplyHeadset(h));
    }

    void ApplyHeadset(HeadsetState? h)
    {
        HasHeadset = h != null;
        HeadsetName = h?.Name ?? "";
        HeadsetLine = HeadsetText.Line(h);
        HeadsetGlyph = HeadsetText.Glyph(h);
        HeadsetLow = HeadsetText.IsLow(h);
    }

    public void SelectDevice(string id) => mixer.Audio.SetDefaultDevice(id);

    [RelayCommand]
    void ToggleMic()
    {
        MicMuted = !MicMuted;
        mixer.Audio.SetMicMute(MicMuted);
    }

    partial void OnShowAllChanged(bool value) => Apply();

    public void Apply()
    {
        Interlocked.Exchange(ref pending, 0);
        var s = latest;
        if (s == null) return;

        int playing = s.Apps.Count(a => a.Audio.IsAudible && !a.Audio.IsSystemSounds);
        if (playing != PlayingCount)
        {
            PlayingCount = playing;
            PlayingText = playing switch { 0 => "Stille", 1 => "1 App spielt", _ => $"{playing} Apps spielen" };
            SummaryChanged?.Invoke();
        }
        if (!IsLive) return;

        ApplyMaster(s);
        HasMic = s.Mic != null;
        MicMuted = s.Mic?.Muted ?? false;
        MicName = s.Mic is { } mic ? ShortDeviceName(mic.DeviceName) : "";

        var rows = Apps.ToDictionary(r => r.Key);
        foreach (var gone in rows.Keys.Except(s.Apps.Select(a => a.Audio.Key)).ToList()) Apps.Remove(rows[gone]);
        foreach (var app in s.Apps)
        {
            if (!rows.TryGetValue(app.Audio.Key, out var row))
            {
                if (!firstSeen.TryGetValue(app.Audio.Key, out long order)) firstSeen[app.Audio.Key] = order = nextOrder++;
                row = new AppItemViewModel(app.Audio.Key, order, mixer);
                InsertSorted(row);
            }
            row.Apply(app, ShowAll);
        }
        IsEmpty = !Apps.Any(r => r.IsShown);
    }

    /// <summary>Order of first appearance, system sounds last.</summary>
    void InsertSorted(AppItemViewModel row)
    {
        int i = 0;
        while (i < Apps.Count && (Apps[i].IsSystem ? 1 : 0, Apps[i].Order).CompareTo((row.IsSystem ? 1 : 0, row.Order)) < 0) i++;
        Apps.Insert(i, row);
    }

    void ApplyMaster(MixerSnapshot s)
    {
        if (s.Master is not { } m) { DeviceName = "Kein Ausgabegerät"; return; }
        applyingMaster = true;
        try
        {
            DeviceName = ShortDeviceName(m.DeviceName);
            if (DateTime.Now >= masterTouchedUntil)
            {
                MasterVolume = Math.Round(m.Volume * 100);
                MasterMuted = m.Muted;
            }
            MasterPeak = m.Muted ? 0 : m.Peak * 100;
        }
        finally { applyingMaster = false; }
    }

    /// <summary>"Kopfhörer (2- SteelSeries Arctis Nova 5)" → "SteelSeries Arctis Nova 5".</summary>
    internal static string ShortDeviceName(string name)
    {
        int a = name.IndexOf('('), b = name.LastIndexOf(')');
        if (a >= 0 && b > a + 1) name = name[(a + 1)..b];
        return System.Text.RegularExpressions.Regex.Replace(name, @"^\d+-\s*", "");
    }

    partial void OnMasterVolumeChanged(double value)
    {
        if (applyingMaster) return;
        masterTouchedUntil = DateTime.Now.AddMilliseconds(600);
        mixer.Audio.SetMasterVolume((float)(value / 100));
    }

    [RelayCommand]
    void ToggleMasterMute()
    {
        masterTouchedUntil = DateTime.Now.AddMilliseconds(600);
        MasterMuted = !MasterMuted;
        mixer.Audio.SetMasterMute(MasterMuted);
    }
}
