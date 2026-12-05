namespace PcTvConsoleBridge.Core.Games;

/// <summary>
/// Notices a game's own launcher that isn't marked as one yet: a game window opens on the TV, and shortly after,
/// another program of the same game opens one (the launcher started the game). The user is then asked whether to mark
/// it as a game launcher (<see cref="GameLaunchers"/>), so quitting the game lands in the console home, not in the
/// launcher, and the launcher closing doesn't look like the game ending.
/// </summary>
public sealed class LauncherGuess
{
    /// <summary>How soon after the launcher the game must open.</summary>
    public static readonly TimeSpan Within = TimeSpan.FromSeconds(60);

    /// <summary>The launcher must have been seen this much earlier: two windows first seen in the same check say
    /// nothing about which one started the other.</summary>
    public static readonly TimeSpan MinGap = TimeSpan.FromSeconds(1);

    private readonly List<(string ExePath, TimeSpan At)> _opened = [];

    /// <summary>A game window opened on the TV (each window once). Returns the full path of the program that is
    /// probably its launcher, or null.</summary>
    public string? GameWindowOpened(GameCatalog games, string exePath, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(games);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        _opened.RemoveAll(o => now - o.At > Within || now < o.At);
        string? launcher = _opened
            .Where(o => now - o.At >= MinGap && !string.Equals(o.ExePath, exePath, StringComparison.OrdinalIgnoreCase)
                        && games.SameGame(o.ExePath, exePath))
            .Select(o => o.ExePath)
            .FirstOrDefault();
        if (!_opened.Any(o => string.Equals(o.ExePath, exePath, StringComparison.OrdinalIgnoreCase)))
        {
            _opened.Add((exePath, now));
        }
        return launcher;
    }
}
