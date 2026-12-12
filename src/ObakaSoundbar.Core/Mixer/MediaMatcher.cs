using ObakaSoundbar.Core.Audio;
using ObakaSoundbar.Core.Media;

namespace ObakaSoundbar.Core.Mixer;

/// <summary>An app in the mixer together with its media session, if one could be matched.</summary>
public sealed record MixerApp(AudioAppSnapshot Audio, MediaSnapshot? Media);

public sealed record MixerSnapshot(
    IReadOnlyList<MixerApp> Apps,
    IReadOnlyList<MediaSnapshot> UnmatchedMedia,
    MasterSnapshot? Master = null,
    IReadOnlyList<OutputDevice>? Devices = null,
    MicSnapshot? Mic = null);

/// <summary>
/// Links media sessions (identified by an AppUserModelId) to audio apps (identified by process).
/// Known id shapes: "Spotify.exe" (exe name), "MSEdge"/"Chrome" (window AUMID or exe without
/// extension), "308046B0AF4A39CB" (Firefox window AUMID), "Pkg_hash!App" (packaged app).
/// </summary>
public static class MediaMatcher
{
    public static MixerSnapshot Merge(IReadOnlyList<AudioAppSnapshot> apps, IReadOnlyList<MediaSnapshot> media)
    {
        var byApp = new Dictionary<string, MediaSnapshot>();
        var unmatched = new List<MediaSnapshot>();

        foreach (var m in media)
        {
            var app = apps.FirstOrDefault(a => Matches(a, m.SourceAppId));
            if (app == null) { unmatched.Add(m); continue; }
            // Several sessions per app (browser tabs): prefer the one that is playing.
            if (!byApp.TryGetValue(app.Key, out var existing) || (!existing.IsPlaying && m.IsPlaying)) byApp[app.Key] = m;
        }

        var merged = apps.Select(a => new MixerApp(a, byApp.GetValueOrDefault(a.Key))).ToList();
        return new MixerSnapshot(merged, unmatched);
    }

    public static bool Matches(AudioAppSnapshot app, string sourceAppId)
    {
        if (app.IsSystemSounds || string.IsNullOrWhiteSpace(sourceAppId)) return false;
        var id = Normalize(sourceAppId);
        foreach (var candidate in app.AppIds)
        {
            if (string.Equals(candidate, sourceAppId, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(Normalize(candidate), id, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>"C:\x\Spotify.exe" → "spotify", "Pkg_8wekyb3d8bbwe!App" → "pkg_8wekyb3d8bbwe".</summary>
    static string Normalize(string id)
    {
        var s = id.Trim();
        int bang = s.IndexOf('!');
        if (bang > 0) s = s[..bang];
        int slash = s.LastIndexOfAny(['\\', '/']);
        if (slash >= 0) s = s[(slash + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        return s.ToLowerInvariant();
    }
}
