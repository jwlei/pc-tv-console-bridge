using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.Core.Windows;

public enum NewWindowAction
{
    None,
    MoveToTv,
    MoveToDesk,

    /// <summary>Bigger than the desk screen it opened on: shrink it into that screen (see <see cref="WindowRules.IsTooBigForItsScreen"/>).</summary>
    FitToScreen,
}

/// <summary>
/// Which windows go where. Pure rules over window snapshots; the platform layer reads the windows and does the moves.
/// <paramref name="isConsoleHomeMain"/> (in the methods that take it) recognises the console home's own main window,
/// e.g. Playnite Fullscreen; it comes from the active launcher profile.
/// </summary>
public sealed class WindowRules
{
    /// <summary>Smallest game window that is moved (skips launchers' tiny helper windows).</summary>
    public const int MinGameWidth = 300, MinGameHeight = 200;

    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
    };

    private readonly GameCatalog _games;

    public WindowRules(GameCatalog games) => _games = games ?? throw new ArgumentNullException(nameof(games));

    public GameCatalog Games => _games;

    /// <summary>The desktop and taskbars: never moved.</summary>
    public static bool IsShellWindow(WindowInfo w)
    {
        ArgumentNullException.ThrowIfNull(w);
        return ShellClasses.Contains(w.ClassName);
    }

    /// <summary>TV or desk. Minimised windows count where they will restore to. Without a TV everything is desk.</summary>
    public static Side SideOf(WindowInfo w, ScreenLayout layout)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Tv is null)
        {
            return Side.Desk;
        }
        if (w.IsMinimized)
        {
            return layout.Tv.Bounds.Contains(w.RestoreBounds.Center) ? Side.Tv : Side.Desk;
        }
        return layout.IsTv(w.ScreenId) ? Side.Tv : Side.Desk;
    }

    /// <summary>
    /// A new window appeared (checked a few times while it settles).
    /// TV mode on: games go to the TV. TV mode off: anything opening on the TV goes to the desk (the TV may be off).
    /// Either way, a program (not a game) that opens bigger than its desk screen is fitted into it.
    /// </summary>
    public NewWindowAction DecideNewWindow(WindowInfo w, ScreenLayout layout, bool tvModeOn, bool overlayOpen, bool movedByHand)
    {
        ArgumentNullException.ThrowIfNull(w);
        if (movedByHand || !w.IsMainWindow || IsShellWindow(w))
        {
            return NewWindowAction.None;
        }
        Side side = SideOf(w, layout);
        bool game = _games.IsGame(w.ExePath);
        if (side == Side.Tv)
        {
            return tvModeOn ? NewWindowAction.None : NewWindowAction.MoveToDesk;
        }
        if (tvModeOn && game && !overlayOpen)
        {
            return NewWindowAction.MoveToTv;
        }
        return !game && IsTooBigForItsScreen(w, layout) ? NewWindowAction.FitToScreen : NewWindowAction.None;
    }

    /// <summary>Room for invisible window borders: a window snapped to fill a screen is ~16 px bigger than it.</summary>
    public const int BorderSlack = 32;

    /// <summary>
    /// A normal (not maximised or minimised) window wider or taller than the work area of the screen it is on.
    /// Programs remember their size in pixels: one closed while it was on the TV at 300 % comes back three times too
    /// big on a 100 % desk screen and spreads over several screens. That happens most when the TV was the main
    /// display, because then every program opens on the TV. A window that fills its screen exactly is full screen on
    /// purpose (a borderless game or video player), not too big.
    /// </summary>
    public static bool IsTooBigForItsScreen(WindowInfo w, ScreenLayout layout)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(layout);
        if (w.IsMinimized || w.IsMaximized || layout.ById(w.ScreenId) is not DisplayScreen screen)
        {
            return false;
        }
        bool fullScreen = w.Bounds.Covers(screen.Bounds) &&
                          w.Bounds.Width <= screen.Bounds.Width + BorderSlack && w.Bounds.Height <= screen.Bounds.Height + BorderSlack;
        return !fullScreen && (w.Bounds.Width > screen.WorkArea.Width + BorderSlack || w.Bounds.Height > screen.WorkArea.Height + BorderSlack);
    }

    /// <summary>
    /// Regular sweep while TV mode is on: a game/emulator window that isn't on the TV goes there (emulators open
    /// their game window late or move it back). Never while the overlay is open; windows moved by hand stay put.
    /// </summary>
    public bool ShouldPullToTv(WindowInfo w, ScreenLayout layout, bool tvModeOn, bool overlayOpen, bool movedByHand)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(layout);
        return tvModeOn && !overlayOpen && !movedByHand && layout.Tv is not null
               && w.IsVisible && !w.IsMinimized && !w.IsToolWindow
               && w.Bounds.Width >= MinGameWidth && w.Bounds.Height >= MinGameHeight
               && !layout.IsTv(w.ScreenId)
               && _games.IsGame(w.ExePath);
    }

    /// <summary>TV mode turned off: the windows to send back to their desk spot (minimised ones too).
    /// The console home's main window is left alone: it is closed to the tray separately.</summary>
    public static IEnumerable<WindowInfo> WindowsToReturnToDesk(
        IEnumerable<WindowInfo> windows, ScreenLayout layout, Func<WindowInfo, bool> isConsoleHomeMain)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(isConsoleHomeMain);
        return windows.Where(w => w.IsMainWindow && !w.IsCloaked && !IsShellWindow(w)
                                  && !isConsoleHomeMain(w) && SideOf(w, layout) == Side.Tv);
    }

    /// <summary>Any game has a window (any screen, even minimised).</summary>
    public bool IsGameRunning(IEnumerable<WindowInfo> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        return windows.Any(w => w.IsMainWindow && _games.IsGame(w.ExePath));
    }

    /// <summary>A game has a (not minimised) window on the TV.</summary>
    public bool IsGameOnTv(IEnumerable<WindowInfo> windows, ScreenLayout layout)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(layout);
        return layout.Tv is not null &&
               windows.Any(w => w.IsMainWindow && !w.IsMinimized && layout.IsTv(w.ScreenId) && _games.IsGame(w.ExePath));
    }

    /// <summary>The game windows on the TV right now (not minimised): remembered when TV mode turns off, because the
    /// app then sends them to the desk.</summary>
    public IReadOnlySet<nint> GameWindowsOnTv(IEnumerable<WindowInfo> windows, ScreenLayout layout)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(layout);
        return layout.Tv is null
            ? new HashSet<nint>()
            : windows.Where(w => w.IsMainWindow && !w.IsMinimized && layout.IsTv(w.ScreenId) && _games.IsGame(w.ExePath))
                     .Select(w => w.Handle).ToHashSet();
    }

    /// <summary>A game is on the TV, or was on the TV when TV mode turned off and is still open: the app moved it to
    /// the desk, but the player is still in it (the TV only left the PC for a moment).</summary>
    public bool IsGameOnTv(IEnumerable<WindowInfo> windows, ScreenLayout layout, IReadOnlySet<nint> sentToDesk)
    {
        ArgumentNullException.ThrowIfNull(sentToDesk);
        IReadOnlyCollection<WindowInfo> all = windows as IReadOnlyCollection<WindowInfo> ?? [.. windows];
        return IsGameOnTv(all, layout) ||
               all.Any(w => sentToDesk.Contains(w.Handle) && w.IsMainWindow && _games.IsGame(w.ExePath));
    }

    /// <summary>
    /// Someone activated a window (usually at the desk): the games on the TV, or the console home when no game is
    /// on the TV, that should be told they are still active, so they keep reading the controller. Not while the
    /// overlay has the controller.
    /// </summary>
    public IEnumerable<WindowInfo> KeepActiveTargets(
        IEnumerable<WindowInfo> windows, ScreenLayout layout, int activeProcessId, bool overlayOpen,
        Func<WindowInfo, bool> isConsoleHomeMain)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(isConsoleHomeMain);
        if (overlayOpen || layout.Tv is null)
        {
            return [];
        }
        IReadOnlyCollection<WindowInfo> all = windows as IReadOnlyCollection<WindowInfo> ?? [.. windows];
        // The console home only while no game is on the TV: behind a game it must stay inactive. Playnite told "you
        // are active" there moves its own menus with the game's buttons and passes only some button presses and
        // releases on to its plugins (the overlay then believed View was still held: Menu alone opened it).
        bool gameOnTv = IsGameOnTv(all, layout);
        // Not minimised ones: an exclusive-fullscreen game that was switched away from would try to take the screen
        // back while it isn't in front (a black TV).
        return all.Where(w => w.ProcessId != activeProcessId && w.IsMainWindow && !w.IsMinimized && layout.IsTv(w.ScreenId)
                              && (_games.IsGame(w.ExePath) || (!gameOnTv && isConsoleHomeMain(w))));
    }
}
