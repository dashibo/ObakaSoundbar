using System.IO;
using ObakaSoundbar.Core.Interop;

namespace ObakaSoundbar.Core.Headset;

/// <summary>
/// SteelSeries Arctis Nova wireless dongles: vendor HID interface (usage page 0xFFC0), status query 0xB0.
/// Verified on an Arctis Nova 5 (PID 0x2232): reply 00 B0 03 03 62 03 … while GG showed 98 %, not charging.
/// </summary>
public static class ArctisNovaProtocol
{
    public const byte StatusCommand = 0xB0;

    /// <summary>
    /// Parses a status reply (index 0 = report id). Byte 4 is the battery in percent (confirmed).
    /// Byte 3 is read as status like on the Arctis Nova 7: 0x00 headset off, 0x01 charging, else on
    /// (0x03 seen while on and discharging). The charging/off values are not yet confirmed for the Nova 5.
    /// </summary>
    public static (int? Battery, bool Connected, bool Charging)? Parse(ReadOnlySpan<byte> report)
    {
        if (report.Length < 5 || report[1] != StatusCommand) return null;
        byte status = report[3], level = report[4];
        bool connected = status != 0x00;
        bool charging = status == 0x01;
        int? battery = connected && level <= 100 ? level : null;
        return (battery, connected, charging);
    }
}

internal sealed class SteelSeriesHidProvider : IBatteryProvider
{
    const ushort VendorId = 0x1038;
    const ushort VendorUsagePage = 0xFFC0;

    // Only models whose reply was checked on real hardware.
    static readonly Dictionary<ushort, string> Models = new() { [0x2232] = "Arctis Nova 5" };

    public string Name => "SteelSeries HID";

    public async Task<HeadsetState?> ReadAsync(CancellationToken ct)
    {
        foreach (var path in Hid.DevicePaths())
        {
            if (!TryParseIds(path, out ushort vid, out ushort pid) || vid != VendorId || !Models.TryGetValue(pid, out var model)) continue;
            using var handle = Hid.Open(path);
            if (handle.IsInvalid) continue;
            var caps = Hid.Caps(handle);
            if (caps.UsagePage != VendorUsagePage || caps.OutputReportByteLength < 2) continue;

            using var stream = new FileStream(handle, FileAccess.ReadWrite, 0, isAsync: true);
            var request = new byte[caps.OutputReportByteLength];
            request[1] = ArctisNovaProtocol.StatusCommand;
            await stream.WriteAsync(request, ct);

            // Other software may talk to the dongle too; wait for the reply to our command.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(1.5));
            var reply = new byte[caps.InputReportByteLength];
            try
            {
                while (true)
                {
                    int n = await stream.ReadAsync(reply, timeout.Token);
                    if (ArctisNovaProtocol.Parse(reply.AsSpan(0, n)) is { } r)
                        return new HeadsetState($"SteelSeries {model}", r.Battery, r.Charging, r.Connected, "2,4 GHz", Name,
                            Convert.ToHexString(reply, 0, Math.Min(8, n)));
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        }
        return null;
    }

    /// <summary>"\\?\hid#vid_1038&amp;pid_2232&amp;mi_03#…" → 0x1038, 0x2232.</summary>
    internal static bool TryParseIds(string path, out ushort vid, out ushort pid)
    {
        vid = pid = 0;
        int v = path.IndexOf("vid_", StringComparison.OrdinalIgnoreCase);
        int p = path.IndexOf("pid_", StringComparison.OrdinalIgnoreCase);
        return v >= 0 && p >= 0 && v + 8 <= path.Length && p + 8 <= path.Length
            && ushort.TryParse(path.AsSpan(v + 4, 4), System.Globalization.NumberStyles.HexNumber, null, out vid)
            && ushort.TryParse(path.AsSpan(p + 4, 4), System.Globalization.NumberStyles.HexNumber, null, out pid);
    }
}
