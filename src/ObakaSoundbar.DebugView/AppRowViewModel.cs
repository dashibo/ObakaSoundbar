using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ObakaSoundbar.Core.Mixer;
using ObakaSoundbar.Ui;

namespace ObakaSoundbar.DebugView;

public sealed partial class AppRowViewModel(string key, MixerService mixer) : ObservableObject
{
    bool applying;
    DateTime userTouchedUntil;
    string? mediaSessionId;

    public string Key { get; } = key;

    [ObservableProperty] private string name = "";
    [ObservableProperty] private string initial = "";
    [ObservableProperty] private string details = "";
    [ObservableProperty] private ImageSource? icon;
    [ObservableProperty] private double volume;
    [ObservableProperty] private bool muted;
    [ObservableProperty] private double peak;
    [ObservableProperty] private string stateText = "";
    [ObservableProperty] private bool isAudible;
    [ObservableProperty] private bool isActive;
    [ObservableProperty] private bool isShown = true;
    [ObservableProperty] private bool hasMedia;
    [ObservableProperty] private string mediaTitle = "";
    [ObservableProperty] private string mediaArtist = "";
    [ObservableProperty] private ImageSource? mediaCover;
    [ObservableProperty] private bool mediaPlaying;
    [ObservableProperty] private string mediaInfo = "";

    public void Apply(MixerApp app, bool onlyActive, DateTime now)
    {
        var a = app.Audio;
        applying = true;
        try
        {
            Name = a.Name;
            Initial = a.Name.Length > 0 ? a.Name[..1].ToUpperInvariant() : "?";
            Icon ??= ImageLoader.Icon(a.ExePath, a.IconPath);
            if (now >= userTouchedUntil)
            {
                Volume = Math.Round(a.Volume * 100);
                Muted = a.Muted;
            }
            Peak = a.Peak * 100;
            IsAudible = a.IsAudible;
            IsActive = a.IsActive;
            IsShown = !onlyActive || a.IsActive;
            StateText = a.IsAudible ? "spielt"
                : a.IsActive && a.LastAudible is { } t ? $"still seit {(now - t).TotalSeconds:0} s"
                : "inaktiv";
            Details = string.Join(" · ", new[]
            {
                a.IsSystemSounds ? null : $"PID {a.ProcessId}",
                a.SessionCount == 1 ? "1 Session" : $"{a.SessionCount} Sessions",
                string.Join(", ", a.DeviceNames),
                a.IsSystemSounds ? null : $"IDs: {string.Join(", ", a.AppIds)}",
            }.Where(s => !string.IsNullOrEmpty(s)));

            var m = app.Media;
            HasMedia = m != null;
            mediaSessionId = m?.SessionId;
            MediaTitle = m?.Title is { Length: > 0 } title ? title : "Ohne Titel";
            MediaArtist = m?.Artist ?? "";
            MediaPlaying = m?.IsPlaying ?? false;
            MediaCover = ImageLoader.Cover(m?.ThumbnailKey, m?.Thumbnail);
            MediaInfo = m == null ? "" : $"Medien-Session {m.SourceAppId} · {m.Playback}";
        }
        finally { applying = false; }
    }

    partial void OnVolumeChanged(double value)
    {
        if (applying) return;
        userTouchedUntil = DateTime.Now.AddMilliseconds(500);
        mixer.Audio.SetVolume(Key, (float)(value / 100));
    }

    [RelayCommand]
    void ToggleMute()
    {
        userTouchedUntil = DateTime.Now.AddMilliseconds(500);
        Muted = !Muted;
        mixer.Audio.SetMute(Key, Muted);
    }

    [RelayCommand] Task PlayPause() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.PlayPauseAsync(mediaSessionId);
    [RelayCommand] Task Next() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.NextAsync(mediaSessionId);
    [RelayCommand] Task Previous() => mediaSessionId == null ? Task.CompletedTask : mixer.Media.PreviousAsync(mediaSessionId);
}
