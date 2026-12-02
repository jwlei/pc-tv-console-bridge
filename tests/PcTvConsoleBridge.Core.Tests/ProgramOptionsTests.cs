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
}
