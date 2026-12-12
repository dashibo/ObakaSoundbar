using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ObakaSoundbar.App.Flyout;
using ObakaSoundbar.App.Shell;
using ObakaSoundbar.Core.Headset;
using ObakaSoundbar.Core.Media;
using ObakaSoundbar.Ui;
using ObakaSoundbar.Core.Mixer;

namespace ObakaSoundbar.App.Widget;

/// <summary>
/// What the taskbar widget shows: the app in focus (playing media first, else the loudest audible
/// app, else paused media), a small level meter for it, and the master volume.
/// </summary>
public sealed partial class WidgetViewModel : ObservableObject
{
    static readonly double[] BarWeights = [0.55, 1.0, 0.75, 0.45];
    const double BarMin = 3, BarMax = 16;

    readonly MixerService mixer;
    readonly double[] bars = new double[4];
    readonly Random jitter = new();
    MixerSnapshot? latest;
    int pending;
    string? mediaSessionId;
    string? focusKey;
    float focusVolume, masterVolume;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNowPlaying), nameof(ShowControls), nameof(ShowVolume), nameof(ShowBatterySeparator), nameof(VolumeLine))]
    private WidgetSize size = WidgetSize.Standard;

    // Headset battery (left segment, like the SteelSeries GG widget)
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowBattery), nameof(ShowVolume), nameof(ShowBatterySeparator))]
    private bool batteryEnabled = true;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowBattery), nameof(ShowVolume), nameof(ShowBatterySeparator))]
    private bool hasHeadset;
    [ObservableProperty] private string batteryText = "";
    [ObservableProperty] private string batteryGlyph = HeadsetText.HeadphoneGlyph;
    [ObservableProperty] private string connectionText = "";
    [ObservableProperty] private bool batteryLow;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(VolumeLine))]
    private bool micMuted;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(VolumeLine))]
    private bool hasMic;

    public bool ShowBattery => BatteryEnabled && HasHeadset;
    /// <summary>"Kompakt" shows the battery when there is a headset, otherwise the volume.</summary>
    public bool ShowVolume => Size != WidgetSize.Compact || !ShowBattery;
    public bool ShowBatterySeparator => ShowBattery && Size != WidgetSize.Compact;
    /// <summary>Second line of the volume segment: microphone state in "Erweitert", else the device.</summary>
    public string VolumeLine => Size == WidgetSize.Extended && HasMic ? (MicMuted ? "Mikro aus" : "Mikro an") : DeviceName;

    [ObservableProperty] private string volumeText = "";
    [ObservableProperty] private string volumeGlyph = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(VolumeLine))]
    private string deviceName = "";
    [ObservableProperty] private string title = "Nichts läuft";
    [ObservableProperty] private string artist = "Stille";
    [ObservableProperty] private bool hasMedia;
    [ObservableProperty] private bool mediaPlaying;
    [ObservableProperty] private bool canPrevious;
    [ObservableProperty] private bool canNext;
    [ObservableProperty] private bool anyAudible;
    [ObservableProperty] private double bar1 = BarMin;
    [ObservableProperty] private double bar2 = BarMin;
    [ObservableProperty] private double bar3 = BarMin;
    [ObservableProperty] private double bar4 = BarMin;
    [ObservableProperty] private string tooltip = "Obaka Soundbar";

    public bool ShowNowPlaying => Size != WidgetSize.Compact;
    public bool ShowControls => Size == WidgetSize.Extended;

    public WidgetViewModel(MixerService mixer, Dispatcher ui)
    {
        this.mixer = mixer;
        mixer.Updated += s =>
        {
            latest = s;
            if (Interlocked.Exchange(ref pending, 1) == 0) ui.BeginInvoke(Apply, DispatcherPriority.Background);
        };
        mixer.Headset.Updated += h => ui.BeginInvoke(() => ApplyHeadset(h));
    }

    HeadsetState? headset;

    void ApplyHeadset(HeadsetState? h)
    {
        headset = h;
        HasHeadset = h != null;
        BatteryText = HeadsetText.Percent(h);
        BatteryGlyph = HeadsetText.Glyph(h);
        ConnectionText = h == null ? "" : h.Charging ? "lädt" : h.Connection;
        BatteryLow = HeadsetText.IsLow(h);
    }

    public void ToggleMic() => mixer.Audio.SetMicMute(!MicMuted);

    void Apply()
    {
        Interlocked.Exchange(ref pending, 0);
        if (latest is not { } s) return;

        // Master volume
        if (s.Master is { } m)
        {
            masterVolume = m.Volume;
            int v = (int)Math.Round(m.Volume * 100);
            VolumeText = m.Muted ? "Stumm" : $"{v} %";
            VolumeGlyph = m.Muted ? "" : v == 0 ? "" : v < 34 ? "" : v < 67 ? "" : "";
            DeviceName = MixerViewModel.ShortDeviceName(m.DeviceName);
        }
        else
        {
            VolumeText = "–";
            VolumeGlyph = "";
            DeviceName = "Kein Ausgabegerät";
        }

        HasMic = s.Mic != null;
        MicMuted = s.Mic?.Muted ?? false;

        // App in focus
        var apps = s.Apps.Where(a => !a.Audio.IsSystemSounds).ToList();
        var focus = apps.FirstOrDefault(a => a.Media is { IsPlaying: true } && !a.Audio.Muted)
                    ?? apps.Where(a => a.Audio.IsAudible && !a.Audio.Muted).MaxBy(a => a.Audio.Peak)
                    ?? apps.FirstOrDefault(a => a.Media != null);
        focusKey = focus?.Audio.Key;
        focusVolume = focus?.Audio.Volume ?? 0;
        var media = focus?.Media;
        mediaSessionId = media?.SessionId;
        HasMedia = media != null;
        MediaPlaying = media?.IsPlaying ?? false;
        CanPrevious = media?.CanPrevious ?? false;
        CanNext = media?.CanNext ?? false;
        AnyAudible = apps.Any(a => a.Audio.IsAudible && !a.Audio.Muted) && !(s.Master?.Muted ?? false);

        if (focus == null) { Title = "Nichts läuft"; Artist = "Stille"; }
        else if (media != null && media.Title.Length > 0)
        {
            Title = media.Title;
            Artist = media.Playback == MediaPlayback.Paused ? $"Pausiert · {focus.Audio.Name}"
                   : media.Artist.Length > 0 ? media.Artist : focus.Audio.Name;
        }
        else
        {
            Title = focus.Audio.Name;
            Artist = focus.Audio.IsAudible ? "spielt gerade" : "still";
        }

        UpdateBars(focus != null && focus.Audio.IsAudible && !focus.Audio.Muted && !(s.Master?.Muted ?? false) ? focus.Audio.Peak : 0);

        Tooltip = (headset != null ? $"{headset.Name}: {HeadsetText.Line(headset)}\n" : "") +
                  $"{(focus == null ? "Nichts läuft" : $"{Title} – {Artist}")}\n" +
                  $"Lautstärke {VolumeText} · {DeviceName}" +
                  (s.Mic != null ? $"\nMikrofon {(s.Mic.Muted ? "stumm" : "an")}" : "") + "\n\n" +
                  "Klick: Mixer · Mausrad: Lautstärke\n" +
                  (focus != null ? $"Strg + Mausrad: nur {focus.Audio.Name}\n" : "") +
                  "Mittelklick: stumm · Rechtsklick: Menü";
    }

    /// <summary>Peak is linear; the square root looks closer to what you hear. A little jitter per bar
    /// makes four bars out of one level, so this is decoration driven by the real signal.</summary>
    void UpdateBars(float peak)
    {
        double level = Math.Sqrt(Math.Clamp(peak, 0f, 1f));
        for (int i = 0; i < bars.Length; i++)
        {
            double target = level * BarWeights[i] * (0.7 + 0.3 * jitter.NextDouble());
            bars[i] = target > bars[i] ? target : bars[i] * 0.6 + target * 0.4;   // fast attack, slow release
        }
        Bar1 = BarMin + bars[0] * (BarMax - BarMin);
        Bar2 = BarMin + bars[1] * (BarMax - BarMin);
        Bar3 = BarMin + bars[2] * (BarMax - BarMin);
        Bar4 = BarMin + bars[3] * (BarMax - BarMin);
    }

    /// <summary>Mouse wheel: master volume ±2 %, with Ctrl only the app in focus.</summary>
    public void Wheel(int delta, bool onlyFocusedApp)
    {
        float step = delta > 0 ? 0.02f : -0.02f;
        if (onlyFocusedApp)
        {
            if (focusKey == null) return;
            focusVolume = Math.Clamp(focusVolume + step, 0f, 1f);
            mixer.Audio.SetVolume(focusKey, focusVolume);
        }
        else
        {
            masterVolume = Math.Clamp(masterVolume + step, 0f, 1f);
            mixer.Audio.SetMasterVolume(masterVolume);
        }
    }

    public void ToggleMute() => mixer.Audio.SetMasterMute(!(latest?.Master?.Muted ?? false));

    [RelayCommand] Task PlayPause() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.PlayPauseAsync(mediaSessionId);
    [RelayCommand] Task Next() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.NextAsync(mediaSessionId);
    [RelayCommand] Task Previous() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.PreviousAsync(mediaSessionId);
}
