using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class GameLaunchersTests
{
    private const string LauncherExe = @"D:\Games\Kart\kart.exe";
    private static readonly TimeSpan T0 = TimeSpan.FromMinutes(10);

    private static WindowInfo Launcher(nint h = 50, int pid = 500) =>
        Window(LauncherExe, ScreenRect.FromSize(3000, 200, 1296, 759), TvScreen, h, pid) with { Title = "Kart" };

    private static WindowInfo Game(nint h = 60, int pid = 600) =>
        Window(@"D:\Games\Kart\game.exe", TvScreen.Bounds, TvScreen, h, pid) with { Title = "Kart game" };

    private static GameLaunchers Tracker() => new(["KART.exe"]);

    [Fact]
    public void Launcher_still_open_when_its_game_closes_is_closed_once()
    {
        GameLaunchers t = Tracker();
        t.Seen(Launcher());
        t.Seen(Game());
        Assert.True(t.GameWindowClosed(Game().Handle, T0));
        Assert.Equal([Launcher()], t.ToClose([Launcher()], T0 + TimeSpan.FromSeconds(1)));
        Assert.Empty(t.ToClose([Launcher()], T0 + TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void Launcher_shown_again_shortly_after_is_closed_but_not_much_later()
    {
        GameLaunchers t = Tracker();
        t.Seen(Launcher());
        t.GameWindowClosed(Game().Handle, T0);
        Assert.Empty(t.ToClose([Launcher() with { IsVisible = false }], T0 + TimeSpan.FromSeconds(1)));
        Assert.Single(t.ToClose([Launcher()], T0 + TimeSpan.FromSeconds(5)));

        GameLaunchers late = Tracker();
        late.Seen(Launcher());
        late.GameWindowClosed(Game().Handle, T0);
        Assert.Empty(late.ToClose([Launcher()], T0 + GameLaunchers.ReturnWindow + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Nothing_is_closed_before_a_game_closed_or_when_the_launcher_itself_closed()
    {
        GameLaunchers t = Tracker();
        t.Seen(Launcher());
        Assert.Empty(t.ToClose([Launcher()], T0));
        Assert.False(t.GameWindowClosed(Launcher().Handle, T0));
        Assert.Empty(t.ToClose([Launcher()], T0 + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void A_game_in_the_launchers_own_process_counts_as_the_game()
    {
        GameLaunchers t = Tracker();
        t.Seen(Launcher());
        WindowInfo sameProcessGame = Launcher(h: 51) with { Title = "Kart race", Bounds = TvScreen.Bounds };
        t.Seen(sameProcessGame);   // not taken as the launcher window: the process already has one
        Assert.True(t.GameWindowClosed(sameProcessGame.Handle, T0));
        Assert.Equal([Launcher()], t.ToClose([Launcher()], T0 + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Other_programs_and_ended_processes_are_not_launchers()
    {
        GameLaunchers t = Tracker();
        t.Seen(Game());
        t.Seen(Launcher());
        t.ForgetExcept(new HashSet<int> { 600 });
        t.GameWindowClosed(Game().Handle, T0);
        Assert.Empty(t.ToClose([Launcher(), Game()], T0 + TimeSpan.FromSeconds(1)));
        Assert.True(t.IsLauncher("kart.exe"));
        Assert.False(t.IsLauncher("game.exe"));
    }

    [Fact]
    public void Launchers_count_as_games_anywhere_unless_ignored()
    {
        var catalog = new GameCatalog([GamesRoot], ["helper.exe"], ["kart.exe"]);
        Assert.True(catalog.IsGame(@"C:\Elsewhere\Kart.exe"));
        Assert.False(catalog.IsGame(@"C:\Elsewhere\other.exe"));
        Assert.False(new GameCatalog([], ["kart.exe"], ["kart.exe"]).IsGame(@"C:\Elsewhere\kart.exe"));
    }

    [Theory]
    [InlineData("kart.exe", true)]
    [InlineData(@"D:\Games\kart.exe", false)]
    [InlineData("kart", false)]
    [InlineData("", false)]
    public void Launcher_entries_are_program_file_names(string name, bool valid) =>
        Assert.Equal(valid, SettingsValidator.Validate(new AppSettings { Games = new GameSettings { LauncherExes = [name] } }).Count == 0);

    [Fact]
    public void A_program_cant_be_both_ignored_and_a_launcher() =>
        Assert.Contains(SettingsValidator.Validate(new AppSettings { Games = new GameSettings { LauncherExes = ["a.exe"], IgnoredExes = ["A.exe"] } }),
            e => e.Contains("both", StringComparison.Ordinal));
}
