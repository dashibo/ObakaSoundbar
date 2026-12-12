using NAudio.CoreAudioApi;

namespace ObakaSoundbar.TaskbarSpike;

/// <summary>
/// Master volume of the default output device. Device switches are polled every 2 s because
/// NAudio 3.x no longer exposes IMMNotificationClient publicly (the real app will use CsWin32).
/// </summary>
internal sealed class VolumeService : IDisposable
{
    readonly MMDeviceEnumerator enumerator = new();
    readonly System.Windows.Threading.DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(2) };
    MMDevice? device;

    public event Action? Changed;

    public VolumeService()
    {
        Bind();
        poll.Tick += (_, _) => CheckDefault();
        poll.Start();
    }

    void Bind()
    {
        if (device != null)
        {
            device.AudioEndpointVolume.OnVolumeNotification -= OnVolume;
            device.Dispose();
            device = null;
        }
        try
        {
            device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            device.AudioEndpointVolume.OnVolumeNotification += OnVolume;
            Log.Write($"Audio: Standardgerät „{device.FriendlyName}“");
        }
        catch (Exception ex)
        {
            Log.Write($"Audio: kein Ausgabegerät ({ex.Message})");
        }
        Changed?.Invoke();
    }

    void CheckDefault()
    {
        try
        {
            using var current = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (current.ID != device?.ID) Bind();
        }
        catch (Exception)
        {
            if (device != null) Bind();
        }
    }

    void OnVolume(AudioVolumeNotificationData _) => Changed?.Invoke();

    public string DeviceName => device?.FriendlyName ?? "Kein Ausgabegerät";

    public int Volume
    {
        get => device == null ? 0 : (int)Math.Round(device.AudioEndpointVolume.MasterVolumeLevelScalar * 100);
        set { if (device != null) device.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(value, 0, 100) / 100f; }
    }

    public bool Muted
    {
        get => device?.AudioEndpointVolume.Mute ?? false;
        set { if (device != null) device.AudioEndpointVolume.Mute = value; }
    }

    public void Dispose()
    {
        poll.Stop();
        if (device != null) device.AudioEndpointVolume.OnVolumeNotification -= OnVolume;
        device?.Dispose();
        enumerator.Dispose();
    }
}
