using PcTvConsoleBridge.Core.Diagnostics;

namespace PcTvConsoleBridge.Core.Tests;

public class SecondStartTests
{
    private static readonly AppCopy Running = new(@"C:\Programs\PlayBridge\PlayBridge.exe", new Version(1, 0, 7, 0));

    [Fact]
    public void A_downloaded_update_offers_to_switch() =>
        Assert.True(SecondStart.IsOtherVersion(new AppCopy(@"C:\Downloads\PlayBridge-1.1.0-win-x64.exe", new Version(1, 1, 0, 0)), Running));

    [Fact]
    public void Starting_the_same_copy_again_opens_its_settings()
    {
        Assert.False(SecondStart.IsOtherVersion(Running with { ExePath = Running.ExePath.ToUpperInvariant() }, Running));
        Assert.False(SecondStart.IsOtherVersion(Running with { ExePath = @"C:\Downloads\PlayBridge.exe" }, Running));   // same version
        Assert.False(SecondStart.IsOtherVersion(Running, null));                                                      // can't tell
    }

    [Theory]
    [InlineData("PlayBridge", true)]
    [InlineData("playbridge-1.1.0-win-arm64", true)]
    [InlineData("PlayBridge-1.1.0-win-x64 (1)", true)]
    [InlineData("PlayBridgeHelper", false)]
    [InlineData("Playnite.FullscreenApp", false)]
    [InlineData(null, false)]
    public void Release_file_names_are_the_app_too(string? process, bool expected) =>
        Assert.Equal(expected, SecondStart.IsThisApp(process));
}
