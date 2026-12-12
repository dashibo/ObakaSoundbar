using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using ObakaSoundbar.Core.Mixer;

namespace ObakaSoundbar.DebugView;

public sealed partial class MainViewModel : ObservableObject
{
    readonly MixerService mixer;
    readonly Dispatcher ui;
    MixerSnapshot? latest;
    int pending;

    public ObservableCollection<AppRowViewModel> Apps { get; } = [];
    public ObservableCollection<string> UnmatchedMedia { get; } = [];

    [ObservableProperty] private bool onlyActive = true;
    [ObservableProperty] private string stats = "Starte…";
    [ObservableProperty] private string lastError = "";
    [ObservableProperty] private bool isEmpty;

    public MainViewModel(MixerService mixer, Dispatcher ui)
    {
        this.mixer = mixer;
        this.ui = ui;
        // Snapshots arrive up to 30×/s from background threads: keep only the newest, apply once per frame.
        mixer.Updated += s =>
        {
            latest = s;
            if (Interlocked.Exchange(ref pending, 1) == 0) ui.BeginInvoke(Apply, DispatcherPriority.Background);
        };
        mixer.Error += message => ui.BeginInvoke(() => LastError = $"{DateTime.Now:HH:mm:ss}  {message}");
    }

    partial void OnOnlyActiveChanged(bool value) => Apply();

    void Apply()
    {
        Interlocked.Exchange(ref pending, 0);
        var snapshot = latest;
        if (snapshot == null) return;
        var now = DateTime.Now;

        var rows = Apps.ToDictionary(r => r.Key);
        foreach (var gone in rows.Keys.Except(snapshot.Apps.Select(a => a.Audio.Key)).ToList()) Apps.Remove(rows[gone]);
        foreach (var app in snapshot.Apps)
        {
            if (!rows.TryGetValue(app.Audio.Key, out var row))
            {
                row = new AppRowViewModel(app.Audio.Key, mixer);
                Apps.Add(row);
            }
            row.Apply(app, OnlyActive, now);
        }

        // Active apps first, then alphabetically; move only what is out of place.
        var ordered = Apps.OrderByDescending(r => r.IsActive).ThenBy(r => r.Key == "system").ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        for (int i = 0; i < ordered.Count; i++)
        {
            int at = Apps.IndexOf(ordered[i]);
            if (at != i) Apps.Move(at, i);
        }

        var unmatched = snapshot.UnmatchedMedia.Select(m => $"{m.SourceAppId} — {m.Title} · {m.Artist} ({m.Playback})").ToList();
        if (!unmatched.SequenceEqual(UnmatchedMedia))
        {
            UnmatchedMedia.Clear();
            foreach (var u in unmatched) UnmatchedMedia.Add(u);
        }

        int active = snapshot.Apps.Count(a => a.Audio.IsActive);
        int media = snapshot.Apps.Count(a => a.Media != null) + snapshot.UnmatchedMedia.Count;
        IsEmpty = !Apps.Any(r => r.IsShown);
        Stats = $"{snapshot.Apps.Count} Apps · {active} aktiv · {mixer.Audio.SessionCount} Sessions · " +
                $"{media} Medien-Sessions ({snapshot.UnmatchedMedia.Count} ohne App) · " +
                $"Zyklus {mixer.Audio.LastCycleMilliseconds:0.0} ms · {1000 / mixer.Audio.SampleInterval.TotalMilliseconds:0} Hz";
    }
}
