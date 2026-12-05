using PcTvConsoleBridge.Core.Games;

namespace PcTvConsoleBridge.Core.Tests;

public class LauncherGuessTests
{
    private const string Steam = @"D:\SteamLibrary\steamapps\common\";
    private const string Epic = @"E:\Epic\SomeGame\";   // Epic: every game's own folder is a game folder
    private static readonly GameCatalog Games = new([Steam, Epic]);
    private static readonly TimeSpan T0 = TimeSpan.FromMinutes(3);

    [Theory]
    [InlineData(Steam + @"Kart\launcher.exe", Steam + @"Kart\bin\kart.exe", true)]     // same game, sub-folder
    [InlineData(Steam + @"Kart\launcher\l.exe", Steam + @"Kart\game\g.exe", true)]     // same game, sibling folders
    [InlineData(Epic + "Launcher.exe", Epic + @"Binaries\Win64\Game.exe", true)]       // right in the game folder
    [InlineData(Steam + @"Kart\kart.exe", Steam + @"Racer\racer.exe", false)]          // two games in one library
    [InlineData(Steam + @"Kart\kart.exe", Epic + "Launcher.exe", false)]               // different game folders
    [InlineData(@"C:\Tools\launcher.exe", Steam + @"Kart\kart.exe", false)]            // not in a game folder
    public void Same_game_is_decided_by_the_folder_below_the_game_folder(string a, string b, bool same)
    {
        Assert.Equal(same, Games.SameGame(a, b));
        Assert.Equal(same, Games.SameGame(b, a));
    }

    [Fact]
    public void Another_program_of_the_same_game_opening_soon_after_points_at_its_launcher()
    {
        var guess = new LauncherGuess();
        Assert.Null(guess.GameWindowOpened(Games, Steam + @"Harry\launcher.exe", T0));
        Assert.Equal(Steam + @"Harry\launcher.exe", guess.GameWindowOpened(Games, Steam + @"Harry\game.exe", T0 + TimeSpan.FromSeconds(14)));
    }

    [Fact]
    public void Too_late_another_game_or_the_same_program_points_at_nothing()
    {
        var late = new LauncherGuess();
        late.GameWindowOpened(Games, Steam + @"Harry\launcher.exe", T0);
        Assert.Null(late.GameWindowOpened(Games, Steam + @"Harry\game.exe", T0 + LauncherGuess.Within + TimeSpan.FromSeconds(1)));

        var other = new LauncherGuess();
        other.GameWindowOpened(Games, Steam + @"Kart\kart.exe", T0);
        Assert.Null(other.GameWindowOpened(Games, Steam + @"Racer\racer.exe", T0 + TimeSpan.FromSeconds(5)));

        var together = new LauncherGuess();   // both first seen in the same check: which started which is unknown
        together.GameWindowOpened(Games, Steam + @"Harry\launcher.exe", T0);
        Assert.Null(together.GameWindowOpened(Games, Steam + @"Harry\game.exe", T0 + TimeSpan.FromMilliseconds(20)));

        var same = new LauncherGuess();
        same.GameWindowOpened(Games, Steam + @"Kart\kart.exe", T0);
        Assert.Null(same.GameWindowOpened(Games, Steam + @"Kart\kart.exe", T0 + TimeSpan.FromSeconds(5)));   // its second window
    }
}
