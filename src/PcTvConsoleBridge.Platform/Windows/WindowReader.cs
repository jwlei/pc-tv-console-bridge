using System.Runtime.InteropServices;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Native;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.Platform.Windows;

/// <summary>Reads top-level windows into <see cref="WindowInfo"/> snapshots. Read-only.</summary>
public sealed unsafe class WindowReader
{
    private readonly Lock _lock = new();
    private readonly Dictionary<uint, string> _exePaths = [];

    /// <summary>All top-level windows, front to back.</summary>
    public IReadOnlyList<WindowInfo> ReadAll(ScreenSnapshot screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        var handles = new List<nint>();
        GCHandle box = GCHandle.Alloc(handles);
        try
        {
            User32.EnumWindows(&OnWindow, GCHandle.ToIntPtr(box));
        }
        finally
        {
            box.Free();
        }

        lock (_lock)
        {
            if (_exePaths.Count > 500)
            {
                _exePaths.Clear();   // process IDs get reused; start over now and then
            }
        }
        var result = new List<WindowInfo>(handles.Count);
        foreach (nint h in handles)
        {
            if (Read(h, screens) is WindowInfo w)
            {
                result.Add(w);
            }
        }
        return result;
    }

    /// <summary>The top-level windows of one window class, front to back. Cheap enough for frequent checks: other
    /// windows are skipped by their class name before anything else about them is read.</summary>
    public IReadOnlyList<WindowInfo> ReadClass(ScreenSnapshot screens, string className)
    {
        ArgumentNullException.ThrowIfNull(screens);
        ArgumentException.ThrowIfNullOrEmpty(className);
        var handles = new List<nint>();
        GCHandle box = GCHandle.Alloc(handles);
        try
        {
            User32.EnumWindows(&OnWindow, GCHandle.ToIntPtr(box));
        }
        finally
        {
            box.Free();
        }
        var result = new List<WindowInfo>();
        foreach (nint h in handles)
        {
            if (string.Equals(Text(h, title: false), className, StringComparison.Ordinal) && Read(h, screens) is WindowInfo w)
            {
                result.Add(w);
            }
        }
        return result;
    }

    /// <summary>One window, or null when it is gone.</summary>
    public WindowInfo? Read(nint hwnd, ScreenSnapshot screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        if (!User32.IsWindow(hwnd))
        {
            return null;
        }
        uint style = (uint)User32.GetWindowLongPtr(hwnd, User32.GWL_STYLE);
        uint exStyle = (uint)User32.GetWindowLongPtr(hwnd, User32.GWL_EXSTYLE);
        uint pid;
        if (User32.GetWindowThreadProcessId(hwnd, &pid) == 0)
        {
            return null;   // closed meanwhile
        }

        RECT rect;
        User32.GetWindowRect(hwnd, &rect);
        WINDOWPLACEMENT wp = default;
        wp.length = (uint)sizeof(WINDOWPLACEMENT);
        User32.GetWindowPlacement(hwnd, &wp);

        bool minimized = User32.IsIconic(hwnd);
        bool zoomed = User32.IsZoomed(hwnd);
        ScreenRect bounds = ScreenReader.ToRect(rect);
        // Normal windows: the real rectangle. Minimised/maximised: where they restore to (workspace → screen coordinates).
        ScreenRect restore = !minimized && !zoomed
            ? bounds
            : Workspace.ToScreen(ScreenReader.ToRect(wp.rcNormalPosition), screens, (exStyle & User32.WS_EX_TOOLWINDOW) != 0);

        int cloaked = 0;
        _ = Dwmapi.DwmGetWindowAttribute(hwnd, Dwmapi.DWMWA_CLOAKED, &cloaked, sizeof(int));

        return new WindowInfo
        {
            Handle = hwnd,
            ProcessId = (int)pid,
            ExePath = ExePathOf(pid),
            Title = Text(hwnd, title: true),
            ClassName = Text(hwnd, title: false),
            IsVisible = (style & User32.WS_VISIBLE) != 0,
            IsToolWindow = (exStyle & User32.WS_EX_TOOLWINDOW) != 0,
            HasOwner = User32.GetWindow(hwnd, User32.GW_OWNER) != 0,
            IsCloaked = cloaked != 0,
            IsMinimized = minimized,
            IsMaximized = zoomed || (minimized && (wp.flags & User32.WPF_RESTORETOMAXIMIZED) != 0),
            IsTopmost = (exStyle & User32.WS_EX_TOPMOST) != 0,
            IsLayered = (exStyle & User32.WS_EX_LAYERED) != 0,
            Bounds = bounds,
            RestoreBounds = restore,
            ScreenId = screens.IdOf(User32.MonitorFromWindow(hwnd, User32.MONITOR_DEFAULTTONEAREST)),
        };
    }

    /// <summary>Full path of a process's program; "" when it can't be read (e.g. an admin process).</summary>
    public string ExePathOf(uint pid)
    {
        lock (_lock)
        {
            if (_exePaths.TryGetValue(pid, out string? cached))
            {
                return cached;
            }
        }
        string path = "";
        nint process = Kernel32.OpenProcess(Kernel32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process != 0)
        {
            try
            {
                char* buffer = stackalloc char[1024];
                uint size = 1024;
                if (Kernel32.QueryFullProcessImageName(process, 0, buffer, &size))
                {
                    path = new string(buffer, 0, (int)size);
                }
            }
            finally
            {
                Kernel32.CloseHandle(process);
            }
        }
        if (path.Length > 0)
        {
            lock (_lock)
            {
                _exePaths[pid] = path;
            }
        }
        return path;
    }

    private static string Text(nint hwnd, bool title)
    {
        char* buffer = stackalloc char[512];
        int n = title ? User32.GetWindowText(hwnd, buffer, 512) : User32.GetClassName(hwnd, buffer, 512);
        return n > 0 ? new string(buffer, 0, n) : "";
    }

    [UnmanagedCallersOnly]
    private static int OnWindow(nint hwnd, nint state)
    {
        ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(hwnd);
        return 1;
    }
}

/// <summary>
/// GetWindowPlacement/SetWindowPlacement use "workspace" coordinates: screen coordinates shifted by how far the main
/// display's work area starts from its corner (a taskbar on the top or left). Tool windows use screen coordinates.
/// </summary>
internal static class Workspace
{
    public static ScreenRect ToScreen(ScreenRect r, ScreenSnapshot screens, bool toolWindow) => Shift(r, screens, toolWindow, +1);

    public static ScreenRect FromScreen(ScreenRect r, ScreenSnapshot screens, bool toolWindow) => Shift(r, screens, toolWindow, -1);

    private static ScreenRect Shift(ScreenRect r, ScreenSnapshot screens, bool toolWindow, int sign)
    {
        DisplayScreen? p = screens.Primary?.Screen;
        if (toolWindow || p is null)
        {
            return r;
        }
        int dx = (p.WorkArea.Left - p.Bounds.Left) * sign, dy = (p.WorkArea.Top - p.Bounds.Top) * sign;
        return new ScreenRect(r.Left + dx, r.Top + dy, r.Right + dx, r.Bottom + dy);
    }
}
