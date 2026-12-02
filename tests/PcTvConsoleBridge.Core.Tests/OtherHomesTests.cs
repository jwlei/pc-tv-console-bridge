using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class SteamBigPictureRulesTests
{
    private const string WebHelper = @"C:\Program Files (x86)\Steam\bin\cef\cef.win7x64\steamwebhelper.exe";

    private static WindowInfo SteamWindow(string title, DisplayScreen screen) =>
        Window(WebHelper, screen.Bounds, screen) with { Title = title, ClassName = "SDL_app" };

    [Fact]
    public void Big_picture_is_the_main_window_but_the_desktop_client_is_not()
    {
        Assert.True(SteamBigPictureRules.IsMain(SteamWindow("Steam Big Picture Mode", TvScreen)));
        Assert.False(SteamBigPictureRules.IsMain(SteamWindow("Steam", DeskScreen)));
        Assert.False(SteamBigPictureRules.IsMain(SteamWindow("Steam Big Picture Mode", TvScreen) with { ClassName = "Other" }));
        Assert.False(SteamBigPictureRules.IsMain(SteamWindow("Steam Big Picture Mode", TvScreen) with { HasOwner = true }));
    }

    [Fact]
    public void Big_picture_on_the_desk_is_off_the_tv()
    {
        ScreenLayout layout = Layout();
        WindowInfo onDesk = SteamWindow("Steam Big Picture Mode", DeskScreen);
        Assert.Equal(onDesk, HomeWindowRules.MainWindowOffTv([SteamWindow("Steam", DeskScreen), onDesk], layout, SteamBigPictureRules.IsMain));
        Assert.Null(HomeWindowRules.MainWindowOffTv([SteamWindow("Steam Big Picture Mode", TvScreen)], layout, SteamBigPictureRules.IsMain));
        Assert.Null(HomeWindowRules.MainWindowOffTv([onDesk with { IsMinimized = true }], layout, SteamBigPictureRules.IsMain));
        Assert.Null(HomeWindowRules.MainWindowOffTv([onDesk], Layout(tvConnected: false), SteamBigPictureRules.IsMain));
    }

    [Theory]
    [InlineData("c:/program files (x86)/steam/steam.exe", @"c:\program files (x86)\steam\steam.exe")]
    [InlineData(" D:/Steam/steam.exe ", @"D:\Steam\steam.exe")]
    [InlineData("steam.exe", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Steam_path_from_the_registry_is_normalised(string? value, string? expected) =>
        Assert.Equal(expected, SteamBigPictureRules.NormalizeSteamExe(value));
}

public class CustomHomeRulesTests
{
    private const string BigBox = @"C:\LaunchBox\BigBox.exe";
    private static readonly CustomLauncherSettings Settings = new() { ExePath = BigBox };

    private static WindowInfo HomeMain(DisplayScreen screen, nint h = 20) => Window(BigBox, screen.Bounds, screen, h) with { Title = "LaunchBox Big Box" };
    private static WindowInfo Dialog(DisplayScreen screen, nint h = 21) => Window(BigBox, screen.WorkArea.CenterSized(600, 400), screen, h) with { Title = "Options" };

    [Fact]
    public void Name_falls_back_to_the_program()
    {
        Assert.Equal("BigBox", CustomHomeRules.DisplayName(Settings));
        Assert.Equal("Big Box", CustomHomeRules.DisplayName(Settings with { Name = " Big Box " }));
        Assert.Equal("your launcher", CustomHomeRules.DisplayName(new CustomLauncherSettings()));
    }

    [Fact]
    public void Main_window_by_title_part_or_by_size()
    {
        Assert.True(CustomHomeRules.IsMain(HomeMain(TvScreen), Settings));
        Assert.True(CustomHomeRules.IsMain(HomeMain(TvScreen), Settings with { MainWindowTitle = "big box" }));
        Assert.False(CustomHomeRules.IsMain(Dialog(TvScreen), Settings with { MainWindowTitle = "big box" }));
        Assert.False(CustomHomeRules.IsMain(HomeMain(TvScreen) with { Bounds = ScreenRect.FromSize(0, 0, 300, 200) }, Settings));
        Assert.False(CustomHomeRules.IsMain(AppOnTv(), Settings));
        Assert.False(CustomHomeRules.IsMain(HomeMain(TvScreen), new CustomLauncherSettings()));
    }

    [Fact]
    public void Dialogs_follow_the_main_window_to_the_tv_only_while_it_is_there()
    {
        ScreenLayout layout = Layout();
        CustomLauncherSettings s = Settings with { MainWindowTitle = "Big Box" };
        WindowInfo dialog = Dialog(DeskScreen);
        Assert.Equal([dialog], CustomHomeRules.SatelliteWindows([HomeMain(TvScreen), dialog, AppOnDesk()], layout, false, s));
        Assert.Empty(CustomHomeRules.SatelliteWindows([HomeMain(DeskScreen), dialog], layout, false, s));
        Assert.Empty(CustomHomeRules.SatelliteWindows([dialog], layout, gameOnTv: false, s));
        Assert.Equal([dialog], CustomHomeRules.SatelliteWindows([dialog], layout, gameOnTv: true, s));
        Assert.Empty(CustomHomeRules.SatelliteWindows([HomeMain(TvScreen), dialog with { Bounds = ScreenRect.FromSize(0, 0, 100, 80) }], layout, false, s));
    }
}

public class ArgumentLineTests
{
    [Theory]
    [InlineData("", new string[0])]
    [InlineData("  --fullscreen  -x ", new[] { "--fullscreen", "-x" })]
    [InlineData("--list \"C:\\My Games\\a.xml\"", new[] { "--list", "C:\\My Games\\a.xml" })]
    [InlineData("\"\" a", new[] { "", "a" })]
    [InlineData("--name=\"two words\"", new[] { "--name=two words" })]
    public void Splits_on_spaces_and_keeps_quoted_parts_together(string line, string[] expected) =>
        Assert.Equal(expected, ArgumentLine.Split(line));

    [Fact]
    public void Join_round_trips()
    {
        string[] args = ["--fullscreen", @"C:\My Games\a.xml", ""];
        Assert.Equal(args, ArgumentLine.Split(ArgumentLine.Join(args)));
    }
}

public class LoadingScreenTextTests
{
    [Fact]
    public void Empty_texts_use_the_defaults_with_the_home_name()
    {
        var l = new LauncherSettings();
        Assert.Equal(("Let's play", "Starting Playnite"), LoadingScreenText.For(l, starting: true, "Playnite"));
        Assert.Equal(("Let's play", "Back to Playnite"), LoadingScreenText.For(l, starting: false, "Playnite"));
    }

    [Fact]
    public void Own_texts_are_used_and_home_is_filled_in()
    {
        var l = new LauncherSettings { StartTitle = " Game on ", StartText = "Opening {HOME}…", ReturnTitle = "See you", ReturnText = "  " };
        Assert.Equal(("Game on", "Opening Big Box…"), LoadingScreenText.For(l, true, "Big Box"));
        Assert.Equal(("See you", "Back to Big Box"), LoadingScreenText.For(l, false, "Big Box"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("Let's play", true)]
    [InlineData("two\nlines", false)]
    [InlineData("1234567890123456789012345678901234567890123456789012345678901", false)]
    public void Texts_are_one_short_line(string text, bool valid)
    {
        Assert.Equal(valid, LoadingScreenText.IsValid(text));
        Assert.Equal(valid, SettingsValidator.Validate(new AppSettings { Launcher = new LauncherSettings { ReturnTitle = text } }).Count == 0);
    }

    [Fact]
    public void Home_names()
    {
        Assert.Null(ConsoleHomeNames.Of(new LauncherSettings()));
        Assert.Equal("Steam Big Picture", ConsoleHomeNames.Of(new LauncherSettings { Kind = LauncherKind.SteamBigPicture }));
        Assert.Equal("ES-DE", ConsoleHomeNames.Of(new LauncherSettings { Kind = LauncherKind.Custom, Custom = new() { ExePath = @"C:\ES-DE\ES-DE.exe" } }));
    }
}
