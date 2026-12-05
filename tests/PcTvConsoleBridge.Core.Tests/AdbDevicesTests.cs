using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

/// <summary>On exit the app stops adb's background service only when no other program has a device connected through
/// it (scrcpy, Android Studio): "adb devices" tells.</summary>
public class AdbDevicesTests
{
    [Fact]
    public void Lists_every_device_whatever_its_state()
    {
        const string output = """
            * daemon not running; starting now at tcp:5037
            * daemon started successfully
            List of devices attached
            192.0.2.10:5555	device
            emulator-5554	offline
            R58M12345	unauthorized

            """;
        Assert.Equal(["192.0.2.10:5555", "emulator-5554", "R58M12345"], AdbTvOutput.DeviceSerials(output));
    }

    [Theory]
    [InlineData("List of devices attached\r\n\r\n")]
    [InlineData("")]
    public void No_devices_gives_an_empty_list(string output)
    {
        Assert.Empty(AdbTvOutput.DeviceSerials(output));
    }
}
