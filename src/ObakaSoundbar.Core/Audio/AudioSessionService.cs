using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using ObakaSoundbar.Core.Apps;
using ObakaSoundbar.Core.Interop;

namespace ObakaSoundbar.Core.Audio;

/// <summary>
/// Watches the audio sessions of all active output devices and groups them per app.
/// All COM calls run on one dedicated MTA thread: sessions are rescanned every
/// <see cref="RescanInterval"/>, peak/volume/mute sampled every <see cref="SampleInterval"/>.
/// Polling instead of session notifications keeps the code simple and robust; at 30 Hz it costs
/// a few COM calls per session.
/// </summary>
public sealed class AudioSessionService : IDisposable
{
    static readonly TimeSpan WindowScanInterval = TimeSpan.FromSeconds(5);
    Guid eventContext = new("6C3F6E0B-5C2B-4B8E-9C37-0B5A4D2F3B11");   // marks changes made by us

    readonly Thread worker;
    readonly ConcurrentQueue<Action> commands = new();
    readonly AutoResetEvent wake = new(false);
    volatile bool running = true;

    readonly Dictionary<string, DeviceEntry> devices = [];
    readonly Dictionary<string, SessionEntry> sessions = [];
    readonly Dictionary<string, AppEntry> apps = [];
    Dictionary<int, HashSet<string>> windowAppIds = [];
    DateTime lastRescan, lastWindowScan;
    bool rescanRequested = true;

    // Default output device ("Gesamtlautstärke").
    string? defaultId;
    string defaultName = "";
    IAudioEndpointVolume? endpointVolume;
    IAudioMeterInformation? endpointMeter;
    IReadOnlyList<OutputDevice> deviceList = [];

    // Default recording device.
    string? micId;
    string micName = "";
    IAudioEndpointVolume? micVolume;

    /// <summary>Raised on the audio thread after every sample with the full app list and master volume.</summary>
    public event Action<AudioState>? Updated;
    public event Action<Exception>? Error;

    public TimeSpan SampleInterval { get; set; } = TimeSpan.FromMilliseconds(33);
    public TimeSpan RescanInterval { get; set; } = TimeSpan.FromSeconds(1);
    public double LastCycleMilliseconds { get; private set; }
    public int SessionCount { get; private set; }

    public AudioSessionService()
    {
        worker = new Thread(Run) { IsBackground = true, Name = "ObakaSoundbar.Audio" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    public void SetVolume(string appKey, float level) =>
        Post(() => ForEachSession(appKey, s => s.Volume.SetMasterVolume(Math.Clamp(level, 0f, 1f), ref eventContext)));

    public void SetMute(string appKey, bool mute) =>
        Post(() => ForEachSession(appKey, s => s.Volume.SetMute(mute, ref eventContext)));

    public void SetMasterVolume(float level) =>
        Post(() => TryMaster(() => endpointVolume?.SetMasterVolumeLevelScalar(Math.Clamp(level, 0f, 1f), ref eventContext)));

    public void SetMasterMute(bool mute) =>
        Post(() => TryMaster(() => endpointVolume?.SetMute(mute, ref eventContext)));

    public void SetMicMute(bool mute) =>
        Post(() => TryMaster(() => micVolume?.SetMute(mute, ref eventContext)));

    /// <summary>Makes a device the Windows default for all roles (multimedia, console, communications).</summary>
    public void SetDefaultDevice(string deviceId) => Post(() =>
    {
        IPolicyConfig? policy = null;
        try
        {
            policy = CoreAudio.CreatePolicyConfig();
            foreach (var role in new[] { ERole.Console, ERole.Multimedia, ERole.Communications })
                Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(deviceId, role));
        }
        catch (Exception ex) { Error?.Invoke(ex); }
        finally { CoreAudio.Release(policy); }
        rescanRequested = true;
    });

    public void RequestRescan() => Post(() => rescanRequested = true);

    void Post(Action command)
    {
        commands.Enqueue(command);
        wake.Set();
    }

    void ForEachSession(string appKey, Action<SessionEntry> action)
    {
        if (!apps.TryGetValue(appKey, out var app)) return;
        foreach (var s in app.Sessions) Try(s, () => action(s));
    }

    void Run()
    {
        IMMDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = CoreAudio.CreateEnumerator();
            var clock = new Stopwatch();
            while (running)
            {
                clock.Restart();
                try
                {
                    while (commands.TryDequeue(out var command)) command();
                    var now = DateTime.Now;
                    if (rescanRequested || now - lastRescan >= RescanInterval)
                    {
                        Rescan(enumerator, now);
                        lastRescan = now;
                        rescanRequested = false;
                    }
                    Publish(new AudioState(Sample(now), SampleMaster(), deviceList, SampleMic()));
                }
                catch (Exception ex)
                {
                    Error?.Invoke(ex);
                    rescanRequested = true;
                }
                LastCycleMilliseconds = clock.Elapsed.TotalMilliseconds;
                wake.WaitOne(SampleInterval);
            }
        }
        catch (Exception ex)
        {
            Error?.Invoke(ex);
        }
        finally
        {
            foreach (var s in sessions.Values) CoreAudio.Release(s.Com);
            foreach (var d in devices.Values) CoreAudio.Release(d.Manager);
            ReleaseDefault();
            CoreAudio.Release(micVolume);
            CoreAudio.Release(enumerator);
        }
    }

    void Rescan(IMMDeviceEnumerator enumerator, DateTime now)
    {
        var catalog = ProcessCatalog.Capture();
        if (now - lastWindowScan >= WindowScanInterval)
        {
            windowAppIds = WindowAppIds.Scan();
            lastWindowScan = now;
        }

        // 1. Devices: every active render endpoint, so apps routed to a non-default device show up too.
        var seenDevices = new HashSet<string>();
        enumerator.EnumAudioEndpoints(EDataFlow.Render, CoreAudio.DEVICE_STATE_ACTIVE, out var collection);
        try
        {
            collection.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                collection.Item(i, out var device);
                try
                {
                    device.GetId(out var id);
                    seenDevices.Add(id);
                    if (devices.ContainsKey(id)) continue;
                    devices[id] = OpenDevice(device, id);
                }
                finally { CoreAudio.Release(device); }
            }
        }
        finally { CoreAudio.Release(collection); }

        foreach (var gone in devices.Keys.Where(k => !seenDevices.Contains(k)).ToList())
        {
            CoreAudio.Release(devices[gone].Manager);
            devices.Remove(gone);
        }
        UpdateDefaultDevice(enumerator);
        UpdateDefaultMic(enumerator);
        deviceList = devices.Values
            .Select(d => new OutputDevice(d.Id, d.Name, d.Id == defaultId))
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        // 2. Sessions of every device.
        var seenSessions = new HashSet<string>();
        foreach (var device in devices.Values)
        {
            device.Manager.GetSessionEnumerator(out var list);
            try
            {
                list.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    list.GetSession(i, out var com);
                    var control = (IAudioSessionControl2)com;
                    control.GetSessionInstanceIdentifier(out var instanceId);
                    control.GetState(out var state);
                    if (state == AudioSessionState.Expired || !seenSessions.Add(instanceId) || sessions.ContainsKey(instanceId))
                    {
                        CoreAudio.Release(com);   // balances this marshal; a known session keeps its own reference
                        continue;
                    }
                    if (CreateSession(com, control, instanceId, device) is { } entry) sessions[instanceId] = entry;
                    else CoreAudio.Release(com);
                }
            }
            finally { CoreAudio.Release(list); }
        }

        foreach (var gone in sessions.Keys.Where(k => !seenSessions.Contains(k)).ToList()) DropSession(gone);

        // 3. Group sessions per app (process tree).
        foreach (var app in apps.Values) app.Sessions.Clear();
        foreach (var s in sessions.Values)
        {
            int root = s.IsSystem ? 0 : catalog.RootOf((int)s.Pid);
            string key = s.IsSystem ? "system" : $"pid:{root}";
            if (!apps.TryGetValue(key, out var app))
            {
                app = new AppEntry(key, root, s.IsSystem
                    ? new AppIdentity { Name = "Systemsounds" }
                    : AppIdentity.Resolve(root, catalog, s.DisplayName), s.IconPath);
                apps[key] = app;
            }
            app.Sessions.Add(s);
        }
        foreach (var gone in apps.Where(a => a.Value.Sessions.Count == 0).Select(a => a.Key).ToList()) apps.Remove(gone);

        // 4. Window AppUserModelIds of the whole process tree.
        foreach (var app in apps.Values.Where(a => a.RootPid != 0))
            foreach (var (pid, ids) in windowAppIds)
                if (catalog.RootOf(pid) == app.RootPid) app.Identity.AppIds.UnionWith(ids);

        SessionCount = sessions.Count;
    }

    void UpdateDefaultDevice(IMMDeviceEnumerator enumerator)
    {
        IMMDevice? device = null;
        try
        {
            enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out device);
            device.GetId(out var id);
            if (id == defaultId && endpointVolume != null) return;
            ReleaseDefault();
            var iid = CoreAudio.IID_IAudioEndpointVolume;
            device.Activate(ref iid, CoreAudio.CLSCTX_ALL, IntPtr.Zero, out var vol);
            iid = CoreAudio.IID_IAudioMeterInformation;
            device.Activate(ref iid, CoreAudio.CLSCTX_ALL, IntPtr.Zero, out var meter);
            endpointVolume = (IAudioEndpointVolume)vol;
            endpointMeter = (IAudioMeterInformation)meter;
            defaultId = id;
            defaultName = devices.TryGetValue(id, out var d) ? d.Name : id;
        }
        catch (COMException)
        {
            ReleaseDefault();   // no output device at all
        }
        finally { CoreAudio.Release(device); }
    }

    void UpdateDefaultMic(IMMDeviceEnumerator enumerator)
    {
        IMMDevice? device = null;
        try
        {
            enumerator.GetDefaultAudioEndpoint(EDataFlow.Capture, ERole.Console, out device);
            device.GetId(out var id);
            if (id == micId && micVolume != null) return;
            CoreAudio.Release(micVolume);
            var iid = CoreAudio.IID_IAudioEndpointVolume;
            device.Activate(ref iid, CoreAudio.CLSCTX_ALL, IntPtr.Zero, out var vol);
            micVolume = (IAudioEndpointVolume)vol;
            micId = id;
            micName = CoreAudio.FriendlyName(device, id);
        }
        catch (COMException)
        {
            CoreAudio.Release(micVolume);   // no microphone
            micVolume = null;
            micId = null;
        }
        finally { CoreAudio.Release(device); }
    }

    MicSnapshot? SampleMic()
    {
        if (micVolume == null || micId == null) return null;
        MicSnapshot? result = null;
        TryMaster(() =>
        {
            micVolume.GetMute(out bool muted);
            result = new MicSnapshot(micId, micName, muted);
        });
        return result;
    }

    void ReleaseDefault()
    {
        CoreAudio.Release(endpointVolume);
        CoreAudio.Release(endpointMeter);
        endpointVolume = null;
        endpointMeter = null;
        defaultId = null;
    }

    MasterSnapshot? SampleMaster()
    {
        if (endpointVolume == null || endpointMeter == null || defaultId == null) return null;
        MasterSnapshot? result = null;
        TryMaster(() =>
        {
            endpointVolume.GetMasterVolumeLevelScalar(out float v);
            endpointVolume.GetMute(out bool m);
            endpointMeter.GetPeakValue(out float p);
            result = new MasterSnapshot(defaultId, defaultName, v, m, p);
        });
        return result;
    }

    void TryMaster(Action action)
    {
        try { action(); }
        catch (COMException) { rescanRequested = true; }
        catch (InvalidComObjectException) { rescanRequested = true; }
    }

    static DeviceEntry OpenDevice(IMMDevice device, string id)
    {
        string name = id;
        device.OpenPropertyStore(0 /* STGM_READ */, out var store);
        try { name = CoreAudio.GetString(store, CoreAudio.PKEY_Device_FriendlyName) ?? id; }
        finally { CoreAudio.Release(store); }

        var iid = CoreAudio.IID_IAudioSessionManager2;
        device.Activate(ref iid, CoreAudio.CLSCTX_ALL, IntPtr.Zero, out var manager);
        return new DeviceEntry(id, name, (IAudioSessionManager2)manager);
    }

    static SessionEntry? CreateSession(object com, IAudioSessionControl2 control, string instanceId, DeviceEntry device)
    {
        bool isSystem = control.IsSystemSoundsSession() == 0;
        control.GetProcessId(out uint pid);
        if (pid == 0 && !isSystem) return null;
        control.GetDisplayName(out var displayName);
        control.GetIconPath(out var iconPath);
        return new SessionEntry(instanceId, com, (ISimpleAudioVolume)com, (IAudioMeterInformation)com, pid, isSystem,
            device.Name, displayName, string.IsNullOrEmpty(iconPath) ? null : iconPath);
    }

    void DropSession(string instanceId)
    {
        if (!sessions.Remove(instanceId, out var s)) return;
        CoreAudio.Release(s.Com);
    }

    List<AudioAppSnapshot> Sample(DateTime now)
    {
        var result = new List<AudioAppSnapshot>(apps.Count);
        foreach (var app in apps.Values)
        {
            float peak = 0, volume = 0;
            bool allMuted = true, haveVolume = false;
            foreach (var s in app.Sessions)
            {
                Try(s, () =>
                {
                    s.Meter.GetPeakValue(out float p);
                    s.Volume.GetMasterVolume(out float v);
                    s.Volume.GetMute(out bool m);
                    peak = Math.Max(peak, p);
                    if (!haveVolume || v > volume) volume = v;   // the loudest session represents the app
                    haveVolume = true;
                    allMuted &= m;
                });
            }
            app.Tracker.Update(allMuted ? 0 : peak, now);
            result.Add(new AudioAppSnapshot(
                app.Key, app.RootPid, app.Identity.Name, app.Identity.ExePath, app.IconPath, app.Key == "system",
                volume, haveVolume && allMuted, peak, app.Tracker.IsAudible, app.Tracker.IsActive(now), app.Tracker.LastAudible,
                app.Sessions.Count,
                app.Sessions.Select(s => s.DeviceName).Distinct().ToList(),
                [.. app.Identity.AppIds]));
        }
        return result;
    }

    void Try(SessionEntry s, Action action)
    {
        try { action(); }
        catch (COMException) { rescanRequested = true; }   // session or device went away
        catch (InvalidComObjectException) { rescanRequested = true; }
    }

    void Publish(AudioState state) => Updated?.Invoke(state);

    public void Dispose()
    {
        running = false;
        wake.Set();
        worker.Join(TimeSpan.FromSeconds(2));
        wake.Dispose();
    }

    sealed record DeviceEntry(string Id, string Name, IAudioSessionManager2 Manager);

    sealed record SessionEntry(string InstanceId, object Com, ISimpleAudioVolume Volume, IAudioMeterInformation Meter,
        uint Pid, bool IsSystem, string DeviceName, string? DisplayName, string? IconPath);

    sealed class AppEntry(string key, int rootPid, AppIdentity identity, string? iconPath)
    {
        public string Key { get; } = key;
        public int RootPid { get; } = rootPid;
        public AppIdentity Identity { get; } = identity;
        public string? IconPath { get; } = iconPath;
        public AudibilityTracker Tracker { get; } = new();
        public List<SessionEntry> Sessions { get; } = [];
    }
}
