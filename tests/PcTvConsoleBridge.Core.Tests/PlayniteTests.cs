using System.Text.Json.Nodes;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Windows;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class PlayniteRulesTests
{
    private const string Fs = @"C:\Users\u\AppData\Local\Playnite\Playnite.FullscreenApp.exe";
    private const string Desk = @"C:\Users\u\AppData\Local\Playnite\Playnite.DesktopApp.exe";
    private readonly ScreenLayout _layout = Layout();

    private static WindowInfo MainWin(DisplayScreen screen, string exe = Fs, nint h = 10) =>
        Window(exe, screen.Bounds, screen, h) with { Title = "Playnite" };

    private static WindowInfo Menu(DisplayScreen screen, string exe = Fs, nint h = 11) =>
        Window(exe, screen.WorkArea.CenterSized(800, 500), screen, h) with { Title = "Game menu" };

    private static WindowInfo Overlay(DisplayScreen screen, nint h = 12) =>
        Window(Desk, screen.Bounds, screen, h) with { Title = "", IsTopmost = true, IsLayered = true };

    [Fact]
    public void Recognises_the_fullscreen_main_window_and_the_overlay()
    {
        Assert.True(PlayniteRules.IsFullscreenMain(MainWin(TvScreen)));
        Assert.False(PlayniteRules.IsFullscreenMain(MainWin(TvScreen, Desk)));
        Assert.True(PlayniteRules.IsOverlay(Overlay(TvScreen)));
        Assert.False(PlayniteRules.IsOverlay(Overlay(TvScreen) with { Title = "x" }));
        Assert.False(PlayniteRules.IsOverlay(Overlay(TvScreen) with { IsLayered = false }));
        Assert.False(PlayniteRules.IsOverlay(Overlay(TvScreen) with { Bounds = ScreenRect.FromSize(0, 0, 400, 300) }));
    }

    [Fact]
    public void Fullscreen_on_the_tv_pulls_its_menus_to_the_tv()
    {
        WindowInfo menu = Menu(DeskScreen);
        IReadOnlyList<WindowInfo> s = PlayniteRules.SatelliteWindows([MainWin(TvScreen), menu], _layout, gameOnTv: false);
        Assert.Equal([menu], s);
    }

    [Fact]
    public void Fullscreen_on_another_screen_is_left_alone()
    {
        Assert.Empty(PlayniteRules.SatelliteWindows([MainWin(DeskScreen), Menu(DeskScreen)], _layout, false));
    }

    [Fact]
    public void Desktop_mode_in_the_tray_only_moves_topmost_windows_while_a_game_is_on_the_tv()
    {
        WindowInfo overlay = Overlay(DeskScreen);
        WindowInfo libraryEditor = Menu(DeskScreen, Desk, 13);
        Assert.Equal([overlay], PlayniteRules.SatelliteWindows([overlay, libraryEditor], _layout, gameOnTv: true));
        Assert.Empty(PlayniteRules.SatelliteWindows([overlay, libraryEditor], _layout, gameOnTv: false));
    }

    [Fact]
    public void Tiny_and_minimised_windows_are_not_satellites()
    {
        WindowInfo tooltip = Menu(DeskScreen) with { Bounds = ScreenRect.FromSize(0, 0, 150, 40) };
        WindowInfo minimised = Menu(DeskScreen, h: 14) with { IsMinimized = true };
        Assert.Empty(PlayniteRules.SatelliteWindows([MainWin(TvScreen), tooltip, minimised], _layout, false));
    }

    [Fact]
    public void Main_window_off_the_tv_is_reported_once_and_not_when_on_the_tv()
    {
        WindowInfo onDesk = MainWin(DeskScreen);
        Assert.Equal(onDesk, PlayniteRules.MainWindowOffTv([onDesk], _layout));
        Assert.Null(PlayniteRules.MainWindowOffTv([MainWin(TvScreen)], _layout));
        Assert.Null(PlayniteRules.MainWindowOffTv([onDesk], _layout, w => true));          // moved by hand
        Assert.Null(PlayniteRules.MainWindowOffTv([onDesk], Layout(tvConnected: false)));
    }

    [Fact]
    public void A_second_window_at_the_desk_doesnt_count_while_one_is_on_the_tv()
    {
        WindowInfo onDesk = MainWin(DeskScreen);
        WindowInfo onTv = MainWin(TvScreen) with { Handle = 99 };
        Assert.Null(PlayniteRules.MainWindowOffTv([onDesk, onTv], _layout));   // whatever the order
        Assert.Null(PlayniteRules.MainWindowOffTv([onTv, onDesk], _layout));
        Assert.Null(HomeWindowRules.MainWindowOffTv([onDesk, onTv], _layout, PlayniteRules.IsFullscreenMain));
        Assert.Equal(onDesk, HomeWindowRules.MainWindowOffTv([onDesk], _layout, PlayniteRules.IsFullscreenMain));
    }

    [Fact]
    public void Satellite_placement_fills_or_centres()
    {
        Assert.Equal(TvScreen.Bounds, SatellitePlacement.Target(Overlay(DeskScreen), _layout));
        Assert.Equal(TvScreen.WorkArea.CenterSized(800, 500), SatellitePlacement.Target(Menu(DeskScreen), _layout));
        Assert.Null(SatellitePlacement.Target(Menu(TvScreen), _layout));
    }
}

public class LegacyImportTests
{
    [Fact]
    public void Imports_placements_and_sound_routes_and_keeps_newer_spots()
    {
        const string ini = """
            [Routed]
            Foo.exe=1
            [Placement]
            foo.exe|tv=TVX0001,10,20,1280,720,1
            bar.exe|desk=DSK0001,5,6,800,600,0
            bad.exe|tv=TVX0001,x,0,1,1,0
            zero.exe|tv=TVX0001,0,0,0,10,0
            odd.exe|side=TVX0001,0,0,10,10,0
            """;
        var existing = new Settings.AppState
        {
            Placements = new Dictionary<string, Placement.SavedPlacement> { ["bar.exe|desk"] = new("SID0001", 1, 1, 100, 100, false) },
        };
        Settings.AppState s = Settings.LegacyImport.Merge(existing, ini.Replace("\n", "\r\n", StringComparison.Ordinal));
        Assert.Equal(["foo.exe"], s.SoundOnTv);
        Assert.Equal(new Placement.SavedPlacement("TVX0001", 10, 20, 1280, 720, true), s.Placements["foo.exe|tv"]);
        Assert.Equal("SID0001", s.Placements["bar.exe|desk"].ScreenId);
        Assert.Equal(2, s.Placements.Count);
    }
}

public class PlayniteConfigTests
{
    private const string Preset = "11111111-2222-3333-4444-555555555555";
    private const string Original = """
        {
          "Monitor": 0,
          "SelectedFilterPreset": "99999999-0000-0000-0000-000000000000",
          "FilterSettings": { "IsInstalled": false, "Favorite": true },
          "ViewSettings": { "SortingOrder": 5, "SortingOrderDirection": 1 },
          "SomethingElse": { "Keep": [1, 2, 3] }
        }
        """;

    private static TvScreenSpot At(int index, bool main = false) => new(index, main);

    [Fact]
    public void Sets_the_tv_screen_and_keeps_unknown_fields()
    {
        JsonObject o = JsonNode.Parse(PlayniteConfig.Prepare(Original, At(2), null, false)!)!.AsObject();
        Assert.Equal(2, o["Monitor"]!.GetValue<int>());
        Assert.Null(o["UsePrimaryDisplay"]);   // not added when it isn't needed (older Playnite versions)
        Assert.Equal("99999999-0000-0000-0000-000000000000", o["SelectedFilterPreset"]!.GetValue<string>());
        Assert.Equal(3, o["SomethingElse"]!["Keep"]!.AsArray().Count);
    }

    [Fact]
    public void Tv_as_main_display_uses_playnites_primary_display_setting_whatever_the_screen_order()
    {
        JsonObject main = JsonNode.Parse(PlayniteConfig.Prepare(Original, At(1, main: true), null, false)!)!.AsObject();
        Assert.True(main["UsePrimaryDisplay"]!.GetValue<bool>());

        // Back to the desk layout: the TV is a position in the list again.
        JsonObject desk = JsonNode.Parse(PlayniteConfig.Prepare(main.ToJsonString(), At(2), null, false)!)!.AsObject();
        Assert.False(desk["UsePrimaryDisplay"]!.GetValue<bool>());
        Assert.Equal(2, desk["Monitor"]!.GetValue<int>());
    }

    [Fact]
    public void Sets_the_start_preset_and_optionally_the_installed_filter()
    {
        JsonObject o = JsonNode.Parse(PlayniteConfig.Prepare(Original, At(0), Preset, true)!)!.AsObject();
        Assert.Equal(Preset, o["SelectedFilterPreset"]!.GetValue<string>());
        Assert.True(o["FilterSettings"]!["IsInstalled"]!.GetValue<bool>());
        Assert.Equal(0, o["ViewSettings"]!["SortingOrder"]!.GetValue<int>());

        JsonObject keep = JsonNode.Parse(PlayniteConfig.Prepare(Original, At(0), Preset, false)!)!.AsObject();
        Assert.True(keep["FilterSettings"]!["Favorite"]!.GetValue<bool>());
    }

    [Fact]
    public void Nothing_to_change_returns_null()
    {
        string once = PlayniteConfig.Prepare(Original, At(1), Preset, true)!;
        Assert.Null(PlayniteConfig.Prepare(once, At(1), Preset, true));
        string onceMain = PlayniteConfig.Prepare(Original, At(1, main: true), Preset, true)!;
        Assert.Null(PlayniteConfig.Prepare(onceMain, At(1, main: true), Preset, true));
        Assert.Null(PlayniteConfig.Prepare(Original, At(-1, main: true), null, false));   // TV not connected, no preset
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("")]
    public void Broken_files_are_left_alone(string text)
    {
        Assert.Null(PlayniteConfig.Prepare(text, At(1), Preset, true));
    }
}
