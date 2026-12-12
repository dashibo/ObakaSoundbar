namespace ObakaSoundbar.Core.Audio;

/// <summary>One app in the mixer: all audio sessions of one process tree, on every output device.</summary>
/// <param name="Key">Stable id: "system" or "pid:&lt;root process id&gt;".</param>
/// <param name="AppIds">Identifiers used to match media sessions: exe name, exe name without extension, AppUserModelIds.</param>
public sealed record AudioAppSnapshot(
    string Key,
    int ProcessId,
    string Name,
    string? ExePath,
    string? IconPath,
    bool IsSystemSounds,
    float Volume,
    bool Muted,
    float Peak,
    bool IsAudible,
    bool IsActive,
    DateTime? LastAudible,
    int SessionCount,
    IReadOnlyList<string> DeviceNames,
    IReadOnlyList<string> AppIds);

/// <summary>Master volume of the default output device ("Gesamtlautstärke").</summary>
public sealed record MasterSnapshot(string DeviceId, string DeviceName, float Volume, bool Muted, float Peak);

/// <summary>An active output device; <paramref name="IsDefault"/> marks the Windows default.</summary>
public sealed record OutputDevice(string Id, string Name, bool IsDefault);

/// <summary>Default recording device and its mute state.</summary>
public sealed record MicSnapshot(string DeviceId, string DeviceName, bool Muted);

/// <summary>Everything the audio thread publishes per sample.</summary>
public sealed record AudioState(
    IReadOnlyList<AudioAppSnapshot> Apps,
    MasterSnapshot? Master,
    IReadOnlyList<OutputDevice>? Devices = null,
    MicSnapshot? Mic = null);
