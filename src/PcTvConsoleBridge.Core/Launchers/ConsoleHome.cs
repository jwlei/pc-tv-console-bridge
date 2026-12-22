using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.Core.Launchers;

/// <summary>
/// A "console home" on the TV: Playnite Fullscreen, Steam Big Picture, … Each launcher profile says how to start it,
/// which windows are its own, and how to send it to the background. The app's watchers use this, so adding a launcher
/// never touches the window or sound logic.
/// </summary>
public interface IConsoleHome
{
    string Name { get; }

    /// <summary>Its full-screen main window.</summary>
    bool IsMainWindow(WindowInfo w);

    /// <summary>An overlay over a running game (has the controller while open: games are left alone).</summary>
    bool IsOverlay(WindowInfo w);

    /// <summary>Its other windows that belong on the TV now (menus, dialogs, game splash screens, overlay).</summary>
    IReadOnlyList<WindowInfo> SatelliteWindows(IReadOnlyList<WindowInfo> all, ScreenLayout layout, bool gameOnTv);

    /// <summary>Its main window when it is open on another screen than the TV, else null.</summary>
    WindowInfo? MainWindowOffTv(IReadOnlyList<WindowInfo> all, ScreenLayout layout);

    /// <summary>True when it must be restarted (not moved) to change screens (Playnite: its menus follow its setting).</summary>
    bool MovesByRestart { get; }

    /// <summary>True when its main window always fills the whole screen, so any other size is a mistake to correct
    /// (<see cref="HomeFill"/>). Not for homes the user may run in a window.</summary>
    bool AlwaysFullScreen => false;

    bool IsRunning();

    /// <summary>When the console home didn't appear: a known reason, for the user (null = none known).</summary>
    string? StartProblem() => null;

    /// <summary>Starts it, switches it to its TV mode, or brings it to the front. Returns true when it was a real
    /// start (the loading screen is shown until <see cref="IsMainWindow"/> appears on the TV).</summary>
    Task<bool> OpenAsync(TvScreenSpot tv, CancellationToken cancel);

    /// <summary>Closes and starts it again on the TV (for homes with <see cref="MovesByRestart"/>). False when it
    /// didn't close in time.</summary>
    /// <param name="tv">Asked once it has closed: that takes a while, and the screens may have changed since.</param>
    /// <param name="stillWanted">Asked at the same moment: false = the TV left meanwhile, it goes to the background.</param>
    Task<bool> RestartAsync(Func<TvScreenSpot> tv, Func<bool> stillWanted, CancellationToken cancel);

    /// <summary>Closes the TV mode, back to the tray/background. Never called while a game runs.</summary>
    /// <param name="stillWanted">Asked once it has closed: false = wanted on the TV again, so nothing else is started
    /// that would get in the way.</param>
    Task CloseToBackgroundAsync(Func<bool> stillWanted, CancellationToken cancel);

    /// <summary>Called a few seconds after it stopped: prepare the next start (screen, start filter…).</summary>
    void AfterStopped(TvScreenSpot tv);
}

/// <summary>Where the TV is right now: its position in Windows' screen list (-1 = not connected) and whether it is
/// Windows' main display. Windows reorders the list when the main display changes, so a home that stores a position
/// (Playnite) is better told "the main display" whenever the TV is it.</summary>
public readonly record struct TvScreenSpot(int Index, bool IsMain);

/// <summary>Playnite's window rules (pure; the profile's process and file handling is in the platform layer).</summary>
public static class PlayniteRules
{
    public const string FullscreenExe = "playnite.fullscreenapp.exe";
    public const string DesktopExe = "playnite.desktopapp.exe";
    public const string MainTitle = "Playnite";

    public static bool IsPlaynite(WindowInfo w)
    {
        ArgumentNullException.ThrowIfNull(w);
        return w.ExeName is FullscreenExe or DesktopExe;
    }

    /// <summary>Playnite Fullscreen's own main window.</summary>
    public static bool IsFullscreenMain(WindowInfo w)
    {
        ArgumentNullException.ThrowIfNull(w);
        return w.ExeName == FullscreenExe && w.Title == MainTitle;
    }

    /// <summary>The Playnite Overlay add-on: a visible Playnite window that is always-on-top, transparent (layered),
    /// untitled and screen-sized.</summary>
    public static bool IsOverlay(WindowInfo w)
    {
        ArgumentNullException.ThrowIfNull(w);
        return IsPlaynite(w) && w.IsVisible && w.IsTopmost && w.IsLayered && w.Title.Length == 0
               && w.Bounds.Width >= 800 && w.Bounds.Height >= 600;
    }

    /// <summary>Where the main window of that Playnite exe is: on the TV, elsewhere, or not visible (tray).</summary>
    public static MainWindowPlace MainPlace(IReadOnlyList<WindowInfo> all, ScreenLayout layout, string exe)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(layout);
        WindowInfo? main = all.FirstOrDefault(w => w.ExeName == exe && w.Title == MainTitle && w.IsVisible && !w.IsMinimized);
        return main is null ? MainWindowPlace.NotVisible : layout.IsTv(main.ScreenId) ? MainWindowPlace.OnTv : MainWindowPlace.Elsewhere;
    }

    /// <summary>
    /// Everything Playnite opens belongs on the TV while it is on the TV: menus, dialogs, game splash screens, the
    /// overlay. Fullscreen mode: every window but the main one. Desktop mode (e.g. in the tray while a game runs): only
    /// always-on-top windows (overlay, splash), so editing the library at the desk is left alone. Only when Playnite
    /// itself is on the TV: its main window is there, or (no visible main window) a game runs on the TV.
    /// </summary>
    public static IReadOnlyList<WindowInfo> SatelliteWindows(IReadOnlyList<WindowInfo> all, ScreenLayout layout, bool gameOnTv)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(layout);
        var result = new List<WindowInfo>();
        if (layout.Tv is null)
        {
            return result;
        }
        foreach (string exe in new[] { FullscreenExe, DesktopExe })
        {
            MainWindowPlace place = MainPlace(all, layout, exe);
            if (place == MainWindowPlace.Elsewhere || (place == MainWindowPlace.NotVisible && !gameOnTv))
            {
                continue;
            }
            result.AddRange(all.Where(w => w.ExeName == exe && w.Title != MainTitle && w.IsVisible && !w.IsMinimized
                                           && (exe == FullscreenExe || w.IsTopmost)
                                           && w.Bounds.Width >= 200 && w.Bounds.Height >= 150));
        }
        return result;
    }

    /// <summary>Playnite Fullscreen's main window when it opened on another screen than the TV (windows moved by hand
    /// and small helper windows don't count; one of its windows on the TV means all is well).</summary>
    public static WindowInfo? MainWindowOffTv(IReadOnlyList<WindowInfo> all, ScreenLayout layout, Func<WindowInfo, bool>? movedByHand = null)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Tv is null)
        {
            return null;
        }
        List<WindowInfo> windows = [.. all.Where(w => w.ExeName == FullscreenExe && w.IsMainWindow && !w.IsMinimized
                                                     && w.Bounds.Width >= 400 && w.Bounds.Height >= 300)];
        return windows.Any(w => layout.IsTv(w.ScreenId)) ? null : windows.FirstOrDefault(w => !(movedByHand?.Invoke(w) ?? false));
    }
}

public enum MainWindowPlace
{
    NotVisible,
    OnTv,
    Elsewhere,
}

/// <summary>Whether a console-home window that appeared (menu, dialog, game splash screen, overlay) is brought to the
/// front, so the controller works in it.</summary>
public static class SatelliteFocus
{
    /// <summary>
    /// The overlay always (it is called over a game on purpose). Anything else only when no overlay is open and no
    /// game has the keyboard: taking the foreground from a game that is starting or running minimises exclusive
    /// fullscreen games and leaves others black or muted behind the console home's splash screen.
    /// </summary>
    public static bool Wanted(bool isOverlay, bool overlayOpen, bool alreadyInFront, bool gameInFront) =>
        !alreadyInFront && (isOverlay || (!overlayOpen && !gameInFront));
}

/// <summary>How to put a satellite window (menu, overlay, splash) on the TV.</summary>
public static class SatellitePlacement
{
    /// <summary>Screen-filling windows (±2 px) fill the TV; others are centred on it. Null when already on the TV.</summary>
    public static ScreenRect? Target(WindowInfo w, ScreenLayout layout)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Tv is null || layout.IsTv(w.ScreenId))
        {
            return null;
        }
        DisplayScreen? source = layout.ById(w.ScreenId);
        return source is not null && w.Bounds.Covers(source.Bounds, tolerance: 2)
            ? layout.Tv.Bounds
            : layout.Tv.WorkArea.CenterSized(w.Bounds.Width, w.Bounds.Height);
    }
}
