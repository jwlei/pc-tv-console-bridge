using System.Runtime.InteropServices;
using PcTvConsoleBridge.Platform.Native;

namespace PcTvConsoleBridge.Platform.Windows;

/// <summary>
/// Tells the app when a top-level window appears, closes or comes to the front, as it happens (instead of checking
/// every few hundred milliseconds). Create it on a thread with a message loop (the UI thread); events are raised there.
/// Only one instance can be active at a time.
/// </summary>
public sealed unsafe class WindowEvents : IDisposable
{
    private static WindowEvents? s_active;
    private readonly nint[] _hooks;

    public WindowEvents()
    {
        if (Interlocked.CompareExchange(ref s_active, this, null) is not null)
        {
            throw new InvalidOperationException("WindowEvents is already active.");
        }
        const uint flags = User32.WINEVENT_OUTOFCONTEXT | User32.WINEVENT_SKIPOWNPROCESS;
        _hooks =
        [
            User32.SetWinEventHook(User32.EVENT_SYSTEM_FOREGROUND, User32.EVENT_SYSTEM_FOREGROUND, 0, &OnEvent, 0, 0, flags),
            User32.SetWinEventHook(User32.EVENT_OBJECT_DESTROY, User32.EVENT_OBJECT_SHOW, 0, &OnEvent, 0, 0, flags),
            User32.SetWinEventHook(User32.EVENT_OBJECT_LOCATIONCHANGE, User32.EVENT_OBJECT_LOCATIONCHANGE, 0, &OnEvent, 0, 0, flags),
        ];
        if (_hooks.Any(h => h == 0))
        {
            Dispose();
            throw new InvalidOperationException("Couldn't watch window events.");
        }
    }

    /// <summary>A top-level window became visible (new window, or shown again).</summary>
    public event EventHandler<nint>? WindowShown;

    /// <summary>A window was destroyed (may also be a child window: just forget the handle).</summary>
    public event EventHandler<nint>? WindowDestroyed;

    /// <summary>Another window came to the front.</summary>
    public event EventHandler<nint>? ForegroundChanged;

    /// <summary>A top-level window moved or changed size (raised many times during a drag: debounce it).</summary>
    public event EventHandler<nint>? WindowMoved;

    public void Dispose()
    {
        foreach (nint h in _hooks ?? [])
        {
            if (h != 0)
            {
                User32.UnhookWinEvent(h);
            }
        }
        Interlocked.CompareExchange(ref s_active, null, this);
    }

    [UnmanagedCallersOnly]
    private static void OnEvent(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        WindowEvents? self = s_active;
        if (self is null || hwnd == 0 || idObject != 0 || idChild != 0)   // OBJID_WINDOW, CHILDID_SELF
        {
            return;
        }
        try
        {
            switch (evt)
            {
                case User32.EVENT_OBJECT_SHOW when User32.GetAncestor(hwnd, User32.GA_ROOT) == hwnd:
                    self.WindowShown?.Invoke(self, hwnd);
                    break;
                case User32.EVENT_OBJECT_DESTROY:
                    self.WindowDestroyed?.Invoke(self, hwnd);
                    break;
                case User32.EVENT_SYSTEM_FOREGROUND:
                    self.ForegroundChanged?.Invoke(self, hwnd);
                    break;
                case User32.EVENT_OBJECT_LOCATIONCHANGE when self.WindowMoved is not null && User32.GetAncestor(hwnd, User32.GA_ROOT) == hwnd:
                    self.WindowMoved.Invoke(self, hwnd);
                    break;
            }
        }
#pragma warning disable CA1031 // an exception must never cross back into Windows
        catch (Exception e)
#pragma warning restore CA1031
        {
            UnhandledInCallback?.Invoke(null, e);
        }
    }

    /// <summary>Errors thrown by handlers (they can't propagate into Windows); the app logs them.</summary>
    public static event EventHandler<Exception>? UnhandledInCallback;
}
