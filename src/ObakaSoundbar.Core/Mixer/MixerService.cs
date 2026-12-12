using ObakaSoundbar.Core.Audio;
using ObakaSoundbar.Core.Media;

namespace ObakaSoundbar.Core.Mixer;

/// <summary>
/// Combines <see cref="AudioSessionService"/> and <see cref="MediaService"/> into one mixer state.
/// <see cref="Updated"/> fires on background threads, at the audio sample rate.
/// </summary>
public sealed class MixerService : IDisposable
{
    readonly object gate = new();
    AudioState audio = new([], null);
    IReadOnlyList<MediaSnapshot> media = [];

    public AudioSessionService Audio { get; } = new();
    public MediaService Media { get; } = new();
    public Headset.HeadsetService Headset { get; } = new();

    public event Action<MixerSnapshot>? Updated;
    public event Action<string>? Error;

    public MixerService()
    {
        Audio.Updated += state => { lock (gate) audio = state; Publish(); };
        Media.Updated += list => { lock (gate) media = list; Publish(); };
        Audio.Error += ex => Error?.Invoke($"Audio: {ex.Message}");
        Media.Error += ex => Error?.Invoke($"Medien: {ex.Message}");
    }

    public async Task StartAsync()
    {
        Headset.Start();
        try { await Media.StartAsync(); }
        catch (Exception ex) { Error?.Invoke($"Mediensteuerung nicht verfügbar: {ex.Message}"); }
    }

    void Publish()
    {
        MixerSnapshot snapshot;
        lock (gate) snapshot = MediaMatcher.Merge(audio.Apps, media) with { Master = audio.Master, Devices = audio.Devices, Mic = audio.Mic };
        Updated?.Invoke(snapshot);
    }

    public void Dispose()
    {
        Audio.Dispose();
        Media.Dispose();
        Headset.Dispose();
    }
}
