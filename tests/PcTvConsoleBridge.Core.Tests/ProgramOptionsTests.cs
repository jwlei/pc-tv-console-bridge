using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.Core.Tests;

public class ProgramOptionsTests
{
    private static readonly AppSettings Empty = new()
    {
        Games = new GameSettings { IgnoredExes = [], LauncherExes = [], NoFullResolutionExes = [] },
        Sound = new SoundSettings(),   // Windows' own parts by default: never shown
    };

    [Fact]
    public void Options_are_written_to_and_read_from_the_lists()
    {
        AppSettings s = ProgramOptions.With(Empty, new ProgramOption("kart.exe", false, IsLauncher: true, SoundStays: true, NoFullResolution: false));
        Assert.Equal(["kart.exe"], s.Games.LauncherExes);
        Assert.Contains("kart.exe", s.Sound.IgnoredExes);
        Assert.Equal([new ProgramOption("kart.exe", false, true, true, false)], ProgramOptions.From(s));
        Assert.Empty(SettingsValidator.Validate(s));
    }

    [Fact]
    public void Windows_own_parts_in_the_sound_list_are_not_shown() =>
        Assert.Empty(ProgramOptions.From(Empty));

    [Fact]
    public void Desk_and_launcher_exclude_each_other_the_newest_wins()
    {
        AppSettings launcher = ProgramOptions.With(Empty, new ProgramOption("a.exe", false, true, false, false));
        AppSettings desk = ProgramOptions.With(launcher, new ProgramOption("a.exe", StaysAtDesk: true, IsLauncher: true, false, false));
        Assert.Equal([new ProgramOption("a.exe", true, false, false, false)], ProgramOptions.From(desk));
        AppSettings back = ProgramOptions.With(desk, new ProgramOption("a.exe", true, true, false, false));
        Assert.Equal([new ProgramOption("a.exe", false, true, false, false)], ProgramOptions.From(back));
    }

    [Fact]
    public void All_off_removes_the_program_everywhere_and_case_is_ignored()
    {
        AppSettings s = ProgramOptions.With(Empty, new ProgramOption("Game.exe", true, false, true, true));
        AppSettings removed = ProgramOptions.Remove(s, "game.EXE");
        Assert.Empty(ProgramOptions.From(removed));
        Assert.Equal(new SoundSettings().IgnoredExes, removed.Sound.IgnoredExes);
    }

    [Fact]
    public void Tv_main_screen_is_a_per_program_option()
    {
        AppSettings s = ProgramOptions.With(Empty, new ProgramOption("racer.exe", false, false, false, false, TvMain: true));
        Assert.Equal(["racer.exe"], s.Games.TvMainExes);
        Assert.True(ProgramOptions.From(s).Single().TvMain);
        Assert.Empty(SettingsValidator.Validate(s));
        Assert.Empty(ProgramOptions.Remove(s, "racer.exe").Games.TvMainExes);
    }

    [Fact]
    public void A_desk_program_never_makes_the_tv_the_main_display()
    {
        AppSettings s = ProgramOptions.With(Empty, new ProgramOption("tool.exe", StaysAtDesk: true, false, false, false, TvMain: true));
        Assert.Empty(s.Games.TvMainExes);
        Assert.Equal(["tool.exe"], s.Games.IgnoredExes);
    }

    [Fact]
    public void A_program_chosen_as_game_is_one_wherever_it_is()
    {
        AppSettings s = ProgramOptions.With(Empty, new ProgramOption("indie.exe", false, false, false, false, IsGame: true));
        Assert.Equal(["indie.exe"], s.Games.GameExes);
        Assert.True(ProgramOptions.From(s).Single().IsGame);
        Assert.Empty(SettingsValidator.Validate(s));
        Assert.True(Core.Games.GameCatalog.For([], s.Games).IsGame(@"C:\Tools\indie.exe"));
        Assert.False(Core.Games.GameCatalog.For([], Empty.Games).IsGame(@"C:\Tools\indie.exe"));
        Assert.Empty(ProgramOptions.Remove(s, "indie.exe").Games.GameExes);
    }

    [Fact]
    public void Game_excludes_desk_and_launcher_the_newest_wins()
    {
        AppSettings desk = ProgramOptions.With(Empty, new ProgramOption("a.exe", StaysAtDesk: true, false, false, false));
        AppSettings game = ProgramOptions.With(desk, new ProgramOption("a.exe", StaysAtDesk: true, false, false, false, IsGame: true));
        Assert.Equal([new ProgramOption("a.exe", false, false, false, false, IsGame: true)], ProgramOptions.From(game));
        AppSettings launcher = ProgramOptions.With(game, new ProgramOption("a.exe", false, IsLauncher: true, false, false, IsGame: true));
        Assert.Equal([new ProgramOption("a.exe", false, true, false, false)], ProgramOptions.From(launcher));
        AppSettings both = Empty with { Games = Empty.Games with { GameExes = ["a.exe"], IgnoredExes = ["A.exe"] } };
        Assert.NotEmpty(SettingsValidator.Validate(both));
    }

    [Fact]
    public void Tv_main_screen_names_must_be_program_files()
    {
        AppSettings bad = Empty with { Games = Empty.Games with { TvMainExes = [@"C:\Games\racer.exe"] } };
        Assert.NotEmpty(SettingsValidator.Validate(bad));
    }
}
