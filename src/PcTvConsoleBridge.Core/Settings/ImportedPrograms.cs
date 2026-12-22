using PcTvConsoleBridge.Core.Launchers;

namespace PcTvConsoleBridge.Core.Settings;

/// <summary>
/// The programs a settings file makes the app start. An exported file is meant to be shared, so before one is imported
/// the user sees what it would start that their own settings don't.
/// </summary>
public static class ImportedPrograms
{
    private const int MaxLength = 300;

    /// <summary>One line per program in <paramref name="imported"/> that <paramref name="current"/> doesn't have, with
    /// its arguments. Programs behind a choice that is off now count too: switching it on later asks nothing.</summary>
    public static IReadOnlyList<string> NewIn(AppSettings imported, AppSettings current)
    {
        ArgumentNullException.ThrowIfNull(imported);
        ArgumentNullException.ThrowIfNull(current);
        return [.. All(imported).Except(All(current), StringComparer.OrdinalIgnoreCase)
            .Select(p => p.Length > MaxLength ? $"{p[..MaxLength]}… ({p.Length - MaxLength} more characters)" : p)];
    }

    private static IEnumerable<string> All(AppSettings s)
    {
        string playnite = s.Launcher.Playnite.InstallFolder;
        string custom = s.Launcher.Custom.ExePath;
        return new[]
        {
            s.Tv.AdbPath,
            s.Tv.CecClientPath,
            s.Sound.SvclPath,
            s.Launcher.Steam.ExePath,
            playnite.Length == 0 ? "" : Path.Combine(playnite, PlayniteRules.FullscreenExe),
            custom.Length == 0 ? "" : $"{custom} {ArgumentLine.Join(s.Launcher.Custom.Arguments)}".TrimEnd(),
        }.Where(p => !string.IsNullOrWhiteSpace(p));
    }
}
