namespace PcTvConsoleBridge.Core.Settings;

/// <summary>The per-program choices, shown together in Settings → Games.</summary>
/// <param name="StaysAtDesk">Never moved or treated as a game (<see cref="GameSettings.IgnoredExes"/>).</param>
/// <param name="IsLauncher">A game's own launcher (<see cref="GameSettings.LauncherExes"/>).</param>
/// <param name="SoundStays">Its sound is never moved (<see cref="SoundSettings.IgnoredExes"/>).</param>
/// <param name="NoFullResolution">Never given the full-resolution setting (<see cref="GameSettings.NoFullResolutionExes"/>).</param>
/// <param name="TvMain">The TV is Windows' main display while it runs (<see cref="GameSettings.TvMainExes"/>).</param>
/// <param name="IsGame">A game wherever it is, not only in a game folder (<see cref="GameSettings.GameExes"/>).</param>
public sealed record ProgramOption(string Exe, bool StaysAtDesk, bool IsLauncher, bool SoundStays, bool NoFullResolution, bool TvMain = false,
    bool IsGame = false)
{
    public bool Any => StaysAtDesk || IsLauncher || SoundStays || NoFullResolution || TvMain || IsGame;
}

/// <summary>
/// One view over the per-program lists in the settings, so each program's choices can be edited in one row. The
/// lists stay the source of truth (and keep working as before); Windows' own parts in the sound list aren't shown.
/// </summary>
public static class ProgramOptions
{
    public static IReadOnlyList<ProgramOption> From(AppSettings s)
    {
        ArgumentNullException.ThrowIfNull(s);
        IEnumerable<string> soundOwn = s.Sound.IgnoredExes.Except(Sound.SoundPlanner.DefaultIgnoredExes, StringComparer.OrdinalIgnoreCase);
        var exes = s.Games.GameExes.Concat(s.Games.IgnoredExes).Concat(s.Games.LauncherExes).Concat(soundOwn).Concat(s.Games.NoFullResolutionExes)
            .Concat(s.Games.TvMainExes).Distinct(StringComparer.OrdinalIgnoreCase);
        return [.. exes.Select(e => new ProgramOption(e,
            Has(s.Games.IgnoredExes, e), Has(s.Games.LauncherExes, e), Has(s.Sound.IgnoredExes, e), Has(s.Games.NoFullResolutionExes, e),
            Has(s.Games.TvMainExes, e), Has(s.Games.GameExes, e)))];
    }

    /// <summary>Writes one program's choices back into the lists. "Stays at the desk", "launcher" and "game" exclude each
    /// other (the one just switched on wins); all off = the program is gone from every list.</summary>
    public static AppSettings With(AppSettings s, ProgramOption o)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(o);
        ProgramOption before = From(s).FirstOrDefault(p => Same(p.Exe, o.Exe)) ?? new ProgramOption(o.Exe, false, false, false, false);
        if (o.StaysAtDesk && o.IsLauncher)
        {
            o = before.IsLauncher ? o with { IsLauncher = false } : o with { StaysAtDesk = false };
        }
        if (o.IsGame && (o.StaysAtDesk || o.IsLauncher))
        {
            o = before.IsGame ? o with { IsGame = false } : o with { StaysAtDesk = false, IsLauncher = false };
        }
        if (o.StaysAtDesk)
        {
            o = o with { TvMain = false };   // a desk program never makes the TV the main display
        }
        return s with
        {
            Games = s.Games with
            {
                GameExes = Set(s.Games.GameExes, o.Exe, o.IsGame),
                IgnoredExes = Set(s.Games.IgnoredExes, o.Exe, o.StaysAtDesk),
                LauncherExes = Set(s.Games.LauncherExes, o.Exe, o.IsLauncher),
                NoFullResolutionExes = Set(s.Games.NoFullResolutionExes, o.Exe, o.NoFullResolution),
                TvMainExes = Set(s.Games.TvMainExes, o.Exe, o.TvMain),
            },
            Sound = s.Sound with { IgnoredExes = Set(s.Sound.IgnoredExes, o.Exe, o.SoundStays) },
        };
    }

    public static AppSettings Remove(AppSettings s, string exe) => With(s, new ProgramOption(exe, false, false, false, false));

    private static bool Has(IReadOnlyList<string> list, string exe) => list.Any(e => Same(e, exe));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<string> Set(IReadOnlyList<string> list, string exe, bool on) =>
        on ? (Has(list, exe) ? list : [.. list, exe]) : [.. list.Where(e => !Same(e, exe))];
}
