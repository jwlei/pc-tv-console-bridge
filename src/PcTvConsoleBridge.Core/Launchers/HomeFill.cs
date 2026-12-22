using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.Core.Launchers;

/// <summary>
/// Notices a full-screen console home whose window is on the TV but doesn't fill it: half across two screens, or in the
/// wrong size. That happens when it opens while Windows is still moving screens around or changing their scaling.
/// "Which screen is it on" doesn't show it, because Windows answers with the screen that holds most of the window.
/// </summary>
public sealed class HomeFill
{
    /// <summary>The window must have kept the wrong place this long: while it opens it passes through others.</summary>
    public static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(500);

    /// <summary>Borders a full-screen window may have outside the screen.</summary>
    private const int BorderSlack = 40;

    private nint _window;
    private ScreenRect _bounds;
    private TimeSpan _since;

    public static bool Fills(ScreenRect window, ScreenRect tv) =>
        window.Covers(tv, tolerance: 2) && tv.Covers(window, tolerance: BorderSlack);

    /// <summary>True when <paramref name="main"/> should be put back to fill the TV now.</summary>
    public bool ShouldFill(WindowInfo? main, ScreenLayout layout, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (main is null || layout.Tv is not DisplayScreen tv || !main.IsVisible || main.IsMinimized || main.IsMaximized
            || !layout.IsTv(main.ScreenId) || Fills(main.Bounds, tv.Bounds))
        {
            _window = 0;
            return false;
        }
        if (main.Handle != _window || main.Bounds != _bounds)
        {
            (_window, _bounds, _since) = (main.Handle, main.Bounds, now);
            return false;
        }
        return now - _since >= Settled;
    }
}
