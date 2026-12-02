using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>Positions the app's own popups in real screen pixels (WPF units differ per screen scaling).</summary>
internal static unsafe partial class WindowPlacement
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000;
    private const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOSIZE = 0x1;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    /// <summary>Never takes focus, not in Alt+Tab, clicks go through (toasts, loading screen).</summary>
    public static void MakePassive(Window w)
    {
        nint h = new WindowInteropHelper(w).EnsureHandle();
        nint ex = GetWindowLongPtr(h, GWL_EXSTYLE);
        SetWindowLongPtr(h, GWL_EXSTYLE, (nint)((long)ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED));
    }

    /// <summary>The window's size in screen pixels.</summary>
    public static (int Width, int Height) PixelSize(Window w)
    {
        nint h = new WindowInteropHelper(w).EnsureHandle();
        Rect32 r;
        GetWindowRect(h, &r);
        return (r.Right - r.Left, r.Bottom - r.Top);
    }

    public static void MoveTo(Window w, int x, int y)
    {
        nint h = new WindowInteropHelper(w).EnsureHandle();
        SetWindowPos(h, 0, x, y, 0, 0, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSIZE);
    }

    public static void SetBounds(Window w, ScreenRect r)
    {
        nint h = new WindowInteropHelper(w).EnsureHandle();
        SetWindowPos(h, 0, r.Left, r.Top, r.Width, r.Height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    public static (int X, int Y) Cursor()
    {
        Point32 p;
        GetCursorPos(&p);
        return (p.X, p.Y);
    }

    /// <summary>Work area (without taskbar) of the screen at a point.</summary>
    public static ScreenRect WorkAreaAt(int x, int y)
    {
        nint mon = MonitorFromPoint(new Point32 { X = x, Y = y }, MONITOR_DEFAULTTONEAREST);
        MonitorInfo mi = default;
        mi.Size = (uint)sizeof(MonitorInfo);
        GetMonitorInfoW(mon, &mi);
        return new ScreenRect(mi.Work.Left, mi.Work.Top, mi.Work.Right, mi.Work.Bottom);
    }

    /// <summary>Places the window with its bottom-right corner at the point (like a menu above the taskbar),
    /// kept inside the screen's work area.</summary>
    public static void PlaceAboveCursor(Window w)
    {
        (int cx, int cy) = Cursor();
        (int width, int height) = PixelSize(w);
        ScreenRect area = WorkAreaAt(cx, cy);
        int x = Math.Clamp(cx - width, area.Left, Math.Max(area.Left, area.Right - width));
        int y = Math.Clamp(cy - height, area.Top, Math.Max(area.Top, area.Bottom - height));
        MoveTo(w, x, y);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect32 Monitor;
        public Rect32 Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, Rect32* rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(Point32* point);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(Point32 point, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint monitor, MonitorInfo* info);
}

internal static class Text
{
    /// <summary>"Hello" → "H E L L O" with thin spaces: the loading screen's wide letter spacing (WPF has none).</summary>
    public static string Spaced(string s) => string.Join(' ', s.ToUpperInvariant().AsEnumerable());
}
