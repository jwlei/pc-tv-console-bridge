namespace PcTvConsoleBridge.Core.Sound;

/// <summary>
/// Web browsers keep sound that is already playing on the output it started on: Windows' per-app setting only applies
/// to new sound. After a move the app checks where a browser really plays and, when its sound stayed behind,
/// reloads the tab in front (F5) so it starts again on the new output.
/// </summary>
public static class Browsers
{
    /// <summary>The usual browsers' program files (Chromium- and Firefox-based).</summary>
    public static readonly IReadOnlyList<string> Known =
    [
        "firefox.exe", "chrome.exe", "msedge.exe", "brave.exe", "opera.exe", "vivaldi.exe", "chromium.exe",
        "librewolf.exe", "waterfox.exe", "floorp.exe", "zen.exe", "thorium.exe", "arc.exe", "mullvadbrowser.exe",
    ];

    /// <summary>A browser that does move its sound by itself has done so by then; one that didn't won't.</summary>
    public static readonly TimeSpan CheckAfter = TimeSpan.FromSeconds(2);
}
