using System.IO;
using ObakaSoundbar.Core.Audio;

namespace ObakaSoundbar.Core.Mixer;

/// <summary>A remembered app volume (0–1) and mute state.</summary>
public sealed record RememberedVolume(float Volume, bool Muted);

/// <summary>
/// Remembers volume and mute per executable (e.g. "firefox.exe") and restores them when the app
/// starts again. Windows keeps per-app volumes itself in many cases; this also covers apps whose
/// sessions come back at full volume (new exe path after updates, browsers, games).
/// <para>
/// Rules: the first look after start only records (what you set while Soundbar was closed wins);
/// an app appearing later gets its remembered values; changes afterwards are recorded again,
/// except for 2 s after restoring, while the change is still on its way.
/// </para>
/// </summary>
public sealed class VolumeMemory(IDictionary<string, RememberedVolume>? initial = null)
{
    static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    readonly Dictionary<string, RememberedVolume> saved = new(initial ?? new Dictionary<string, RememberedVolume>(), StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> seenKeys = [];
    readonly Dictionary<string, DateTime> restoredAt = [];
    bool firstLook = true;

    public bool IsDirty { get; private set; }
    public IReadOnlyDictionary<string, RememberedVolume> Saved => saved;

    public static string? ExeOf(AudioAppSnapshot app) =>
        app.IsSystemSounds || app.ExePath == null ? null : Path.GetFileName(app.ExePath).ToLowerInvariant();

    /// <summary>Feeds the current apps; returns the volumes to restore (app key → values).</summary>
    public List<(string AppKey, RememberedVolume Value)> Observe(IReadOnlyList<AudioAppSnapshot> apps, DateTime now)
    {
        var restore = new List<(string, RememberedVolume)>();
        var present = new HashSet<string>();
        foreach (var app in apps)
        {
            if (ExeOf(app) is not { } exe) continue;
            present.Add(app.Key);
            var current = new RememberedVolume(MathF.Round(app.Volume, 2), app.Muted);

            if (seenKeys.Add(app.Key) && !firstLook && saved.TryGetValue(exe, out var remembered))
            {
                if (remembered != current)
                {
                    restore.Add((app.Key, remembered));
                    restoredAt[app.Key] = now;
                }
                continue;
            }
            if (restoredAt.TryGetValue(app.Key, out var t) && now - t < Settle) continue;
            if (!saved.TryGetValue(exe, out var old) || old != current)
            {
                saved[exe] = current;
                IsDirty = true;
            }
        }
        seenKeys.IntersectWith(present);   // a restarted app (new process) is restored again
        firstLook = false;
        return restore;
    }

    public void Forget(string exe) { if (saved.Remove(exe)) IsDirty = true; }

    public void Clear()
    {
        if (saved.Count == 0) return;
        saved.Clear();
        IsDirty = true;
    }

    public void MarkSaved() => IsDirty = false;
}
