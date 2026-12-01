using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.Core.Windows;

public enum NewWindowAction
{
    None,
    MoveToTv,
    MoveToDesk,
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
    /// </summary>
    public NewWindowAction DecideNewWindow(WindowInfo w, ScreenLayout layout, bool tvModeOn, bool overlayOpen, bool movedByHand)
    {
        ArgumentNullException.ThrowIfNull(w);
        if (movedByHand || !w.IsMainWindow || IsShellWindow(w))
        {
            return NewWindowAction.None;
        }
        Side side = SideOf(w, layout);
        if (!tvModeOn)
        {
            return side == Side.Tv ? NewWindowAction.MoveToDesk : NewWindowAction.None;
        }
        if (overlayOpen || !_games.IsGame(w.ExePath) || side == Side.Tv)
        {
            return NewWindowAction.None;
        }
        return NewWindowAction.MoveToTv;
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

    /// <summary>
    /// Someone activated a window (usually at the desk): the games and the console home on the TV that should be
    /// told they are still active, so they keep reading the controller. Not while the overlay has the controller.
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
        return windows.Where(w => w.ProcessId != activeProcessId && w.IsMainWindow && layout.IsTv(w.ScreenId)
                                  && (isConsoleHomeMain(w) || _games.IsGame(w.ExePath)));
    }
}
