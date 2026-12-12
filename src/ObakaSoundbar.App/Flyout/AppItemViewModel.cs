using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ObakaSoundbar.Core.Media;
using ObakaSoundbar.Core.Mixer;
using ObakaSoundbar.Ui;

namespace ObakaSoundbar.App.Flyout;

/// <summary>One app row in the flyout.</summary>
public sealed partial class AppItemViewModel(string key, long order, MixerService mixer) : ObservableObject
{
    bool applying;
    DateTime userTouchedUntil;
    string? mediaSessionId;

    public string Key { get; } = key;
    /// <summary>First-seen order: rows stay where they are instead of jumping around while you use them.</summary>
    public long Order { get; } = order;
    public bool IsSystem => Key == "system";

    [ObservableProperty] private string name = "";
    [ObservableProperty] private string initial = "";
    [ObservableProperty] private string subtitle = "";
    [ObservableProperty] private ImageSource? icon;
    [ObservableProperty] private ImageSource? cover;
    [ObservableProperty] private bool hasCover;
    [ObservableProperty] private bool hasMedia;
    [ObservableProperty] private bool mediaPlaying;
    [ObservableProperty] private bool canPrevious;
    [ObservableProperty] private bool canNext;
    [ObservableProperty] private double volume;
    [ObservableProperty] private bool muted;
    [ObservableProperty] private double peak;
    [ObservableProperty] private bool isAudible;
    [ObservableProperty] private bool isActive;
    [ObservableProperty] private bool isShown = true;

    public void Apply(MixerApp app, bool showAll)
    {
        var a = app.Audio;
        var m = app.Media;
        applying = true;
        try
        {
            Name = a.Name;
            Initial = a.Name.Length > 0 ? a.Name[..1].ToUpperInvariant() : "?";
            Icon ??= ImageLoader.Icon(a.ExePath, a.IconPath);
            if (DateTime.Now >= userTouchedUntil)
            {
                Volume = Math.Round(a.Volume * 100);
                Muted = a.Muted;
            }
            Peak = Muted ? 0 : a.Peak * 100;
            IsAudible = a.IsAudible;
            IsActive = a.IsActive;
            IsShown = showAll || a.IsActive;

            HasMedia = m != null;
            mediaSessionId = m?.SessionId;
            MediaPlaying = m?.IsPlaying ?? false;
            CanPrevious = m?.CanPrevious ?? false;
            CanNext = m?.CanNext ?? false;
            Cover = ImageLoader.Cover(m?.ThumbnailKey, m?.Thumbnail);
            HasCover = Cover != null;
            Subtitle = BuildSubtitle(a.IsSystemSounds, a.IsAudible, a.IsActive, m);
        }
        finally { applying = false; }
    }

    static string BuildSubtitle(bool system, bool audible, bool active, MediaSnapshot? m)
    {
        if (m != null && (m.Title.Length > 0 || m.Artist.Length > 0))
        {
            var track = m.Artist.Length > 0 && m.Title.Length > 0 ? $"{m.Title} · {m.Artist}" : m.Title + m.Artist;
            return m.Playback == MediaPlayback.Paused ? $"Pausiert · {track}" : track;
        }
        if (system) return audible ? "Windows · spielt gerade" : "Windows";
        return audible ? "Spielt gerade" : active ? "Gerade still" : "Keine Wiedergabe";
    }

    partial void OnVolumeChanged(double value)
    {
        if (applying) return;
        userTouchedUntil = DateTime.Now.AddMilliseconds(600);
        mixer.Audio.SetVolume(Key, (float)(value / 100));
    }

    [RelayCommand]
    void ToggleMute()
    {
        userTouchedUntil = DateTime.Now.AddMilliseconds(600);
        Muted = !Muted;
        mixer.Audio.SetMute(Key, Muted);
    }

    [RelayCommand] Task PlayPause() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.PlayPauseAsync(mediaSessionId);
    [RelayCommand] Task Next() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.NextAsync(mediaSessionId);
    [RelayCommand] Task Previous() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.PreviousAsync(mediaSessionId);
}
