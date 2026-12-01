using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Placement;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Native;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.Platform.Windows;

/// <summary>Carries out a <see cref="MovePlan"/>. Never takes focus, except that maximising activates a window
/// (Windows does that), which is why the caller must not maximise while an overlay is open.</summary>
public static unsafe class WindowMover
{
    /// <returns>True when the window was moved (or was already there).</returns>
    public static bool Apply(WindowInfo w, MovePlan plan, ScreenSnapshot screens)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(screens);
        return plan switch
        {
            MovePlan.AlreadyThere => true,
            MovePlan.Restore r when !r.KeepMinimized && !r.Maximized && !w.IsMaximized => SetBounds(w.Handle, r.Rect),
            MovePlan.Restore r => Place(w, screens, r.Rect,
                r.KeepMinimized ? User32.SW_SHOWMINNOACTIVE : r.Maximized ? User32.SW_SHOWMAXIMIZED : User32.SW_SHOWNOACTIVATE,
                r.Maximized && r.KeepMinimized),
            MovePlan.Maximize m => Place(w, screens, m.Rect, User32.SW_SHOWMAXIMIZED, false),
            MovePlan.Fill f => SetBounds(w.Handle, f.Rect),
            MovePlan.Center c => SetBounds(w.Handle, c.Rect),
            MovePlan.SetMinimizedRestore s => Place(w, screens, s.Rect, User32.SW_SHOWMINNOACTIVE, false),
            _ => false,
        };
    }

    /// <summary>Moves/resizes a normal window without activating it or changing its z-order.</summary>
    public static bool SetBounds(nint hwnd, ScreenRect r) =>
        User32.SetWindowPos(hwnd, 0, r.Left, r.Top, r.Width, r.Height,
            User32.SWP_NOZORDER | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER);

    /// <summary>Sets the restore position and show state in one call (works for minimised and maximised windows).</summary>
    private static bool Place(WindowInfo w, ScreenSnapshot screens, ScreenRect screenRect, uint showCmd, bool restoreToMax)
    {
        WINDOWPLACEMENT wp = default;
        wp.length = (uint)sizeof(WINDOWPLACEMENT);
        if (!User32.GetWindowPlacement(w.Handle, &wp))
        {
            return false;
        }
        ScreenRect ws = Workspace.FromScreen(screenRect, screens, w.IsToolWindow);
        wp.flags = restoreToMax ? User32.WPF_RESTORETOMAXIMIZED : 0;
        wp.showCmd = showCmd;
        wp.rcNormalPosition = new RECT { Left = ws.Left, Top = ws.Top, Right = ws.Right, Bottom = ws.Bottom };
        return User32.SetWindowPlacement(w.Handle, &wp);
    }
}

/// <summary>
/// Tells a window it is active without making it the foreground window, so a game (or Playnite) on the TV keeps
/// reading the controller while someone works at the desk. Many games accept this; those that check the real
/// foreground window don't.
/// </summary>
public static class ActivationMessages
{
    public static void Send(nint hwnd)
    {
        User32.PostMessage(hwnd, User32.WM_ACTIVATEAPP, 1, 0);
        User32.PostMessage(hwnd, User32.WM_NCACTIVATE, 1, 0);
        User32.PostMessage(hwnd, User32.WM_ACTIVATE, 1, 0);   // WA_ACTIVE
        User32.PostMessage(hwnd, User32.WM_SETFOCUS, 0, 0);
    }
}

/// <summary>Keeps the mouse on the desk screens.</summary>
public static unsafe class CursorClip
{
    /// <summary>Limits the mouse to <paramref name="desk"/>, unless a tighter limit is already set (e.g. by a desk
    /// game). Call it regularly: other programs reset the limit.</summary>
    public static void EnsureWithin(ScreenRect desk)
    {
        RECT cur;
        if (User32.GetClipCursor(&cur) &&
            cur.Left >= desk.Left && cur.Top >= desk.Top && cur.Right <= desk.Right && cur.Bottom <= desk.Bottom)
        {
            return;
        }
        var r = new RECT { Left = desk.Left, Top = desk.Top, Right = desk.Right, Bottom = desk.Bottom };
        User32.ClipCursor(&r);
    }

    public static void Release() => User32.ClipCursor(null);
}

/// <summary>The window that has the keyboard right now.</summary>
public static class Foreground
{
    public static nint Window => User32.GetForegroundWindow();
}
