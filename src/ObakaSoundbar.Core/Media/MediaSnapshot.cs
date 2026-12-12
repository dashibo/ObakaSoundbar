namespace ObakaSoundbar.Core.Media;

public enum MediaPlayback { Unknown, Stopped, Paused, Playing }

/// <summary>One session of the Windows media controls (what the volume flyout shows).</summary>
/// <param name="SourceAppId">AppUserModelId the app announces, e.g. "Spotify.exe", "MSEdge", "308046B0AF4A39CB".</param>
/// <param name="ThumbnailKey">Changes whenever the cover changes; lets the UI cache decoded images.</param>
public sealed record MediaSnapshot(
    string SessionId,
    string SourceAppId,
    string Title,
    string Artist,
    string AlbumTitle,
    MediaPlayback Playback,
    bool CanPlayPause,
    bool CanNext,
    bool CanPrevious,
    byte[]? Thumbnail,
    string? ThumbnailKey)
{
    public bool IsPlaying => Playback == MediaPlayback.Playing;
}
