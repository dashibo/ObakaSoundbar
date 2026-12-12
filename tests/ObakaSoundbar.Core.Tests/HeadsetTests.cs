using ObakaSoundbar.Core.Headset;

namespace ObakaSoundbar.Core.Tests;

public class HeadsetTests
{
    [Fact]
    public void Parses_reply_captured_from_arctis_nova_5()
    {
        // Real reply while SteelSeries GG showed 98 %, not charging, 2,4 GHz (first 8 bytes;
        // the rest of the report looks like device-specific ASCII and is left out on purpose).
        byte[] reply = Convert.FromHexString("00B0030362030000");
        var r = ArctisNovaProtocol.Parse(reply);
        Assert.Equal((98, true, false), r);
    }

    [Theory]
    [InlineData("00B0030155", 85, true, true)]     // charging
    [InlineData("00B0030000", null, false, false)] // headset off
    public void Reads_status_byte(string hex, int? battery, bool connected, bool charging) =>
        Assert.Equal((battery, connected, charging), ArctisNovaProtocol.Parse(Convert.FromHexString(hex)));

    [Fact]
    public void Ignores_replies_to_other_commands() =>
        Assert.Null(ArctisNovaProtocol.Parse(Convert.FromHexString("00A0030362")));

    [Fact]
    public void Reads_vendor_and_product_from_device_path()
    {
        Assert.True(SteelSeriesHidProvider.TryParseIds(@"\\?\hid#vid_1038&pid_2232&mi_03#9&2725c7d&0&0000#{4d1e55b2}", out var vid, out var pid));
        Assert.Equal((0x1038, 0x2232), (vid, pid));
    }
}
