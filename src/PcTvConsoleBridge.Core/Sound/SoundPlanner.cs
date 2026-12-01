using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.Core.Sound;

/// <summary>Programs (lower-case exe names) whose sound should move now.</summary>
public sealed record SoundPlan(IReadOnlyList<string> ToTv, IReadOnlyList<string> ToDesk)
{
    public bool IsEmpty => ToTv.Count == 0 && ToDesk.Count == 0;
}

/// <summary>
/// Sound follows the windows, per program: a program whose visible windows are ALL on the TV plays on the TV; as soon
/// as one of its windows is on the desk it plays at the desk again (so a browser with windows on both screens keeps
/// its sound at the desk). Minimised, hidden and cloaked windows don't count, so minimising doesn't move sound;
/// programs that are closed or minimised keep their device until they show a window again.
/// </summary>
public static class SoundPlanner
{
    /// <summary>Windows shell programs whose windows say nothing about where sound should go.</summary>
    public static readonly IReadOnlyList<string> DefaultIgnoredExes =
    [
        "explorer.exe", "applicationframehost.exe", "textinputhost.exe", "shellexperiencehost.exe",
        "startmenuexperiencehost.exe", "searchhost.exe", "pctvconsolebridge.exe",
    ];

    /// <param name="routedToTv">Programs whose sound is on the TV now (lower-case exe names).</param>
    public static SoundPlan Plan(
        IEnumerable<WindowInfo> windows, ScreenLayout layout, IReadOnlySet<string> routedToTv, IReadOnlySet<string> ignoredExes)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(routedToTv);
        ArgumentNullException.ThrowIfNull(ignoredExes);

        var onTv = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var onDesk = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (WindowInfo w in windows)
        {
            if (!w.IsMainWindow || w.IsMinimized || w.IsCloaked || string.IsNullOrEmpty(w.ExePath))
            {
                continue;
            }
            string exe = w.ExeName;
            if (ignoredExes.Contains(exe))
            {
                continue;
            }
            (layout.IsTv(w.ScreenId) ? onTv : onDesk).Add(exe);
        }

        var routed = new HashSet<string>(routedToTv, StringComparer.OrdinalIgnoreCase);
        List<string> toTv = [.. onTv.Where(e => !onDesk.Contains(e) && !routed.Contains(e)).Order(StringComparer.Ordinal)];
        List<string> toDesk = [.. routed.Where(onDesk.Contains).Order(StringComparer.Ordinal)];
        return new SoundPlan(toTv, toDesk);
    }
}
