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

public class NavigationTests
{
    [Theory]
    [InlineData(0x08, NavButtons.None)]
    [InlineData(0x00, NavButtons.Up)]
    [InlineData(0x04, NavButtons.Down)]
    [InlineData(0x06 | 0x20, NavButtons.Left | NavButtons.Confirm)]
    [InlineData(0x08 | 0x40, NavButtons.Back)]
    [InlineData(0x08 | 0x10 | 0x80, NavButtons.None)]   // square and triangle are ignored
    public void PlayStation_dpad_cross_and_circle(int buttons0, NavButtons expected)
    {
        var usb = new byte[64];
        usb[0] = 0x01;
        usb[8] = (byte)buttons0;
        Assert.Equal(expected, PlayStationReports.Nav(0x0CE6, usb));
        var ds4 = new byte[64];
        ds4[0] = 0x01;
        ds4[5] = (byte)buttons0;
        Assert.Equal(expected, PlayStationReports.Nav(0x09CC, ds4));
    }

    [Fact]
    public void Xbox_dpad_stick_and_face_buttons()
    {
        Assert.Equal(NavButtons.Up | NavButtons.Confirm, XInputNav.From(0x0001 | 0x1000, 0, 0));
        Assert.Equal(NavButtons.Right | NavButtons.Down, XInputNav.From(0, 30000, -30000));
        Assert.Equal(NavButtons.None, XInputNav.From(0x4000, 5000, -5000));   // X button and a small stick tilt
        Assert.Equal(NavButtons.Back, XInputNav.From(0x2000, 0, 0));
    }

    [Fact]
    public void Presses_count_once_and_held_directions_repeat()
    {
        var r = new NavRepeater();
        TimeSpan t = TimeSpan.FromSeconds(1);
        Assert.Equal(NavButtons.Down, r.Update(NavButtons.Down, t));
        Assert.Equal(NavButtons.None, r.Update(NavButtons.Down, t + TimeSpan.FromMilliseconds(200)));
        Assert.Equal(NavButtons.Down, r.Update(NavButtons.Down, t + TimeSpan.FromMilliseconds(450)));
        Assert.Equal(NavButtons.None, r.Update(NavButtons.Down, t + TimeSpan.FromMilliseconds(500)));
        Assert.Equal(NavButtons.Down, r.Update(NavButtons.Down, t + TimeSpan.FromMilliseconds(600)));
        Assert.Equal(NavButtons.Confirm, r.Update(NavButtons.Confirm, t + TimeSpan.FromMilliseconds(700)));
        Assert.Equal(NavButtons.None, r.Update(NavButtons.Confirm, t + TimeSpan.FromSeconds(3)));   // A never repeats
    }
}
