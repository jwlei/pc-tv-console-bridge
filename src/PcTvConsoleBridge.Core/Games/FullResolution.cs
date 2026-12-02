namespace PcTvConsoleBridge.Core.Games;

/// <summary>How a program handles screen scaling (Windows "DPI awareness").</summary>
public enum DpiAwareness
{
    /// <summary>Windows scales it on every screen above 100 %.</summary>
    Unaware,

    /// <summary>Scales itself for the main display only; Windows scales it on screens with other scaling.</summary>
    System,

    /// <summary>Handles every screen itself: always sees real pixels.</summary>
    PerMonitor,

    Unknown,
}

/// <summary>
/// Games on a TV with other scaling than the main display (a 4K TV at 300 % next to a 100 % monitor) are shown a
/// scaled-down screen (1280×720 instead of 3840×2160): they can't pick 4K and look blurry. Windows' per-program
/// compatibility setting "Override high DPI scaling → Application" (HIGHDPIAWARE) lets them see the real pixels; it
/// applies from the game's next start.
/// </summary>
public static class FullResolution
{
    public const string Flag = "HIGHDPIAWARE";

    /// <summary>Does this game see a scaled-down TV?</summary>
    public static bool IsScaledDown(DpiAwareness awareness, int tvScalePercent, int mainScalePercent) => awareness switch
    {
        DpiAwareness.Unaware => tvScalePercent > 100,
        DpiAwareness.System => tvScalePercent != mainScalePercent,
        _ => false,
    };

    /// <summary>Windows' compatibility value ("~ FLAG FLAG", the "~" = no other mode) with the flag added; null when it
    /// is already there. Keeps every other flag.</summary>
    public static string? WithFlag(string? layers)
    {
        List<string> parts = Split(layers);
        if (parts.Contains(Flag, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }
        // Another scaling override the user chose themselves: respect it.
        if (parts.Any(p => p.Equals("DPIUNAWARE", StringComparison.OrdinalIgnoreCase) || p.Equals("GDIDPISCALING", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        parts.Add(Flag);
        return Join(parts);
    }

    /// <summary>The value without the flag; "" when nothing else is left (then the value is deleted).</summary>
    public static string WithoutFlag(string? layers)
    {
        List<string> parts = Split(layers);
        parts.RemoveAll(p => p.Equals(Flag, StringComparison.OrdinalIgnoreCase));
        return parts.Count == 0 ? "" : Join(parts);
    }

    private static List<string> Split(string? layers) =>
        [.. (layers ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p != "~")];

    private static string Join(List<string> parts) => "~ " + string.Join(' ', parts);
}
