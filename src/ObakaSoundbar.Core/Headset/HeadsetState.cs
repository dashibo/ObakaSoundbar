namespace ObakaSoundbar.Core.Headset;

/// <summary>Battery and connection of the headset, from whichever source could read it.</summary>
/// <param name="Battery">0–100, null when unknown (e.g. headset switched off).</param>
/// <param name="Connection">Shown under the battery, e.g. "2,4 GHz" or "Bluetooth".</param>
/// <param name="Raw">Raw status bytes for diagnostics (logged when they change).</param>
public sealed record HeadsetState(
    string Name,
    int? Battery,
    bool Charging,
    bool Connected,
    string Connection,
    string Source,
    string? Raw = null);

internal interface IBatteryProvider
{
    string Name { get; }
    Task<HeadsetState?> ReadAsync(CancellationToken ct);
}
