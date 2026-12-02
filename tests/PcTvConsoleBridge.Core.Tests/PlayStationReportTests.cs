using PcTvConsoleBridge.Core.Input;

namespace PcTvConsoleBridge.Core.Tests;

public class PlayStationReportTests
{
    private const ushort DualSense = 0x0CE6, DualShock4 = 0x09CC;

    private static byte[] Report(byte id, int length, int psIndex, bool down)
    {
        var r = new byte[length];
        r[0] = id;
        r[psIndex] = (byte)(down ? 0x01 : 0x06);   // touchpad/mute bits set, PS bit as given
        return r;
    }

    [Theory]
    [InlineData(DualSense, 0x01, 64, 10)]   // USB
    [InlineData(DualSense, 0x01, 10, 7)]    // Bluetooth basic
    [InlineData(DualSense, 0x31, 78, 11)]   // Bluetooth full
    [InlineData(DualShock4, 0x01, 64, 7)]   // USB
    [InlineData(DualShock4, 0x11, 78, 9)]   // Bluetooth full
    public void Ps_button_is_found_in_every_report_kind(ushort product, byte id, int length, int psIndex)
    {
        Assert.True(PlayStationReports.IsPsButtonDown(product, Report(id, length, psIndex, down: true)));
        Assert.False(PlayStationReports.IsPsButtonDown(product, Report(id, length, psIndex, down: false)));
    }

    [Fact]
    public void Unknown_and_short_reports_are_ignored()
    {
        Assert.Null(PlayStationReports.IsPsButtonDown(DualSense, [0x05, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Null(PlayStationReports.IsPsButtonDown(DualSense, [0x31, 0, 0]));
        Assert.Null(PlayStationReports.IsPsButtonDown(DualShock4, [0x01]));
    }

    [Fact]
    public void Only_sony_controllers_are_read()
    {
        Assert.True(PlayStationReports.IsSupported(0x054C, DualSense));
        Assert.False(PlayStationReports.IsSupported(0x045E, DualSense));
        Assert.False(PlayStationReports.IsSupported(0x054C, 0x0001));
    }
}
