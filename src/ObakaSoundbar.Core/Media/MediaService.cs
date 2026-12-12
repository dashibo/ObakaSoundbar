using System.IO;
using System.Runtime.CompilerServices;
using Windows.Media.Control;
using Gsmtc = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using PlaybackStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace ObakaSoundbar.Core.Media;

/// <summary>
/// Title, artist, cover and transport controls of every app that uses the Windows media
/// controls (GlobalSystemMediaTransportControls). Events arrive on thread-pool threads.
/// </summary>
public sealed class MediaService : IDisposable
{
    readonly object gate = new();
    readonly Dictionary<Gsmtc, Entry> entries = new(ReferenceEqualityComparer.Instance);
    readonly ConditionalWeakTable<Gsmtc, string> ids = [];
    GlobalSystemMediaTransportControlsSessionManager? manager;
    int nextId;
    bool disposed;

    public event Action<IReadOnlyList<MediaSnapshot>>? Updated;
    public event Action<Exception>? Error;

    public async Task StartAsync()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += (_, _) => _ = SyncAsync();
        await SyncAsync();
    }

    public IReadOnlyList<MediaSnapshot> Current
    {
        get { lock (gate) return [.. entries.Values.Select(e => e.Snapshot).OfType<MediaSnapshot>()]; }
    }

    public Task PlayPauseAsync(string sessionId) => Run(sessionId, s => s.TryTogglePlayPauseAsync().AsTask());
    public Task NextAsync(string sessionId) => Run(sessionId, s => s.TrySkipNextAsync().AsTask());
    public Task PreviousAsync(string sessionId) => Run(sessionId, s => s.TrySkipPreviousAsync().AsTask());

    async Task Run(string sessionId, Func<Gsmtc, Task<bool>> action)
    {
        Gsmtc? target;
        lock (gate) target = entries.Keys.FirstOrDefault(s => IdOf(s) == sessionId);
        if (target == null) return;
        try { await action(target); }
        catch (Exception ex) { Error?.Invoke(ex); }
    }

    string IdOf(Gsmtc s) => ids.GetValue(s, _ => $"m{Interlocked.Increment(ref nextId)}");

    async Task SyncAsync()
    {
        if (manager == null || disposed) return;
        try
        {
            var current = manager.GetSessions().ToList();
            List<Gsmtc> added = [];
            lock (gate)
            {
                foreach (var gone in entries.Keys.Where(k => !current.Contains(k)).ToList())
                {
                    gone.MediaPropertiesChanged -= OnPropertiesChanged;
                    gone.PlaybackInfoChanged -= OnPlaybackChanged;
                    entries.Remove(gone);
                }
                foreach (var s in current.Where(s => !entries.ContainsKey(s)))
                {
                    entries[s] = new Entry();
                    s.MediaPropertiesChanged += OnPropertiesChanged;
                    s.PlaybackInfoChanged += OnPlaybackChanged;
                    added.Add(s);
                }
            }
            foreach (var s in added) await RefreshAsync(s, withProperties: true);
            Publish();
        }
        catch (Exception ex) { Error?.Invoke(ex); }
    }

    void OnPropertiesChanged(Gsmtc s, MediaPropertiesChangedEventArgs e) => _ = RefreshAndPublishAsync(s, true);
    void OnPlaybackChanged(Gsmtc s, PlaybackInfoChangedEventArgs e) => _ = RefreshAndPublishAsync(s, false);

    async Task RefreshAndPublishAsync(Gsmtc s, bool withProperties)
    {
        await RefreshAsync(s, withProperties);
        Publish();
    }

    async Task RefreshAsync(Gsmtc s, bool withProperties)
    {
        Entry? entry;
        lock (gate) entries.TryGetValue(s, out entry);
        if (entry == null) return;
        try
        {
            if (withProperties || entry.Properties == null)
            {
                var props = await s.TryGetMediaPropertiesAsync();
                string key = $"{props.Title}|{props.Artist}|{props.AlbumTitle}";
                if (key != entry.PropertiesKey)
                {
                    entry.Thumbnail = await ReadThumbnailAsync(props);
                    entry.ThumbnailKey = entry.Thumbnail == null ? null : $"{IdOf(s)}:{key.GetHashCode():x}";
                    entry.PropertiesKey = key;
                }
                entry.Properties = props;
            }

            var playback = s.GetPlaybackInfo();
            var controls = playback?.Controls;
            var p = entry.Properties;
            entry.Snapshot = new MediaSnapshot(
                IdOf(s),
                s.SourceAppUserModelId ?? "",
                p?.Title ?? "",
                p?.Artist ?? "",
                p?.AlbumTitle ?? "",
                playback?.PlaybackStatus switch
                {
                    PlaybackStatus.Playing => MediaPlayback.Playing,
                    PlaybackStatus.Paused => MediaPlayback.Paused,
                    PlaybackStatus.Stopped or PlaybackStatus.Closed => MediaPlayback.Stopped,
                    _ => MediaPlayback.Unknown,
                },
                controls?.IsPlayPauseToggleEnabled ?? false,
                controls?.IsNextEnabled ?? false,
                controls?.IsPreviousEnabled ?? false,
                entry.Thumbnail,
                entry.ThumbnailKey);
        }
        catch (Exception ex) { Error?.Invoke(ex); }   // sessions may vanish between event and query
    }

    static async Task<byte[]?> ReadThumbnailAsync(GlobalSystemMediaTransportControlsSessionMediaProperties props)
    {
        if (props.Thumbnail == null) return null;
        try
        {
            using var winrtStream = await props.Thumbnail.OpenReadAsync();
            using var stream = winrtStream.AsStreamForRead();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            return buffer.Length > 0 ? buffer.ToArray() : null;
        }
        catch (Exception) { return null; }
    }

    void Publish()
    {
        if (!disposed) Updated?.Invoke(Current);
    }

    public void Dispose()
    {
        disposed = true;
        lock (gate)
        {
            foreach (var s in entries.Keys)
            {
                s.MediaPropertiesChanged -= OnPropertiesChanged;
                s.PlaybackInfoChanged -= OnPlaybackChanged;
            }
            entries.Clear();
        }
    }

    sealed class Entry
    {
        public GlobalSystemMediaTransportControlsSessionMediaProperties? Properties;
        public string? PropertiesKey;
        public byte[]? Thumbnail;
        public string? ThumbnailKey;
        public MediaSnapshot? Snapshot;
    }
}
