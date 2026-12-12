using Windows.Devices.Enumeration;

namespace ObakaSoundbar.Core.Headset;

/// <summary>
/// Battery level Windows itself reports for Bluetooth devices (Settings → Bluetooth shows it too),
/// read from the device property DEVPKEY_Bluetooth_Battery. Not yet tested with real hardware.
/// </summary>
internal sealed class BluetoothBatteryProvider : IBatteryProvider
{
    const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    public string Name => "Bluetooth";

    public async Task<HeadsetState?> ReadAsync(CancellationToken ct)
    {
        var devices = await DeviceInformation.FindAllAsync("", [BatteryKey], DeviceInformationKind.Device).AsTask(ct);
        foreach (var d in devices)
        {
            if (!d.Id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)) continue;
            if (d.Properties.TryGetValue(BatteryKey, out var value) && value is byte level && level <= 100)
                return new HeadsetState(d.Name, level, false, true, "Bluetooth", Name);
        }
        return null;
    }
}
