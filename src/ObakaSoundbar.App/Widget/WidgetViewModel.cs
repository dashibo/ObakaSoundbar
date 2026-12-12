using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ObakaSoundbar.App.Flyout;
using ObakaSoundbar.App.Shell;
using ObakaSoundbar.Core.Media;
using ObakaSoundbar.Core.Mixer;

namespace ObakaSoundbar.App.Widget;

/// <summary>
/// What the taskbar widget shows: the app in focus (playing media first, else the loudest audible
/// app, else paused media) with a small level meter. Volume is not shown in the widget; the mouse
/// wheel still changes it and reports the new value via <see cref="Feedback"/>.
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
    string? focusKey, focusName;
    float focusVolume, masterVolume;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowArtist), nameof(ShowControls), nameof(TextWidth))]
    private WidgetSize size = WidgetSize.Standard;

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

    /// <summary>Kompakt: title only · Standard: title and artist · Erweitert: plus playback buttons.</summary>
    public bool ShowArtist => Size != WidgetSize.Compact;
    public bool ShowControls => Size == WidgetSize.Extended;
    public double TextWidth => Size == WidgetSize.Compact ? 120 : 140;

    /// <summary>Short feedback for wheel and middle click (glyph, text), shown by the app as an overlay.</summary>
    public event Action<string, string>? Feedback;

    public WidgetViewModel(MixerService mixer, Dispatcher ui)
    {
        this.mixer = mixer;
        mixer.Updated += s =>
        {
            latest = s;
            if (Interlocked.Exchange(ref pending, 1) == 0) ui.BeginInvoke(Apply, DispatcherPriority.Background);
        };
    }

    void Apply()
    {
        Interlocked.Exchange(ref pending, 0);
        if (latest is not { } s) return;
        masterVolume = s.Master?.Volume ?? 0;

        // App in focus
        var apps = s.Apps.Where(a => !a.Audio.IsSystemSounds).ToList();
        var focus = apps.FirstOrDefault(a => a.Media is { IsPlaying: true } && !a.Audio.Muted)
                    ?? apps.Where(a => a.Audio.IsAudible && !a.Audio.Muted).MaxBy(a => a.Audio.Peak)
                    ?? apps.FirstOrDefault(a => a.Media != null);
        focusKey = focus?.Audio.Key;
        focusName = focus?.Audio.Name;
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

        var volume = s.Master is { } m ? (m.Muted ? "stumm" : $"{Math.Round(m.Volume * 100)} %") : "–";
        Tooltip = $"{(focus == null ? "Nichts läuft" : $"{Title} – {Artist}")}\n" +
                  $"Lautstärke {volume}" +
                  (s.Master != null ? $" · {MixerViewModel.ShortDeviceName(s.Master.DeviceName)}" : "") + "\n\n" +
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
            Feedback?.Invoke("", $"{focusName} {Math.Round(focusVolume * 100)} %");
        }
        else
        {
            masterVolume = Math.Clamp(masterVolume + step, 0f, 1f);
            mixer.Audio.SetMasterVolume(masterVolume);
            Feedback?.Invoke("", $"Lautstärke {Math.Round(masterVolume * 100)} %");
        }
    }

    public void ToggleMute()
    {
        bool muted = latest?.Master?.Muted ?? false;
        mixer.Audio.SetMasterMute(!muted);
        Feedback?.Invoke(muted ? "" : "", muted ? "Ton an" : "Alles stumm");
    }

    [RelayCommand] Task PlayPause() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.PlayPauseAsync(mediaSessionId);
    [RelayCommand] Task Next() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.NextAsync(mediaSessionId);
    [RelayCommand] Task Previous() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.PreviousAsync(mediaSessionId);
}
