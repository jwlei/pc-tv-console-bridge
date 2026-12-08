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

    /// <summary>Never takes focus and not in Alt+Tab. With <paramref name="clickThrough"/> clicks go to whatever is
    /// below (loading screen); without it the window gets clicks but still never becomes the active window (toasts:
    /// a click dismisses them, and the game keeps the focus).</summary>
    public static void MakePassive(Window w, bool clickThrough = true)
    {
        nint h = new WindowInteropHelper(w).EnsureHandle();
        nint ex = GetWindowLongPtr(h, GWL_EXSTYLE);
        long style = (long)ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED;
        SetWindowLongPtr(h, GWL_EXSTYLE, (nint)(clickThrough ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT));
    }

    /// <summary>The whole window's transparency (255 = solid), for fades: WPF's Opacity only works on windows created
    /// with AllowsTransparency. The window must be layered (<see cref="MakePassive"/>).</summary>
    /// <returns>False when Windows refused (the window draws its own transparency).</returns>
    public static bool SetAlpha(Window w, byte alpha)
    {
        nint h = new WindowInteropHelper(w).EnsureHandle();
        return SetLayeredWindowAttributes(h, 0, alpha, LWA_ALPHA);
    }

    private const uint LWA_ALPHA = 0x2;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);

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

    /// <summary>
    /// Puts the window exactly on <paramref name="r"/> (screen pixels). Moving onto a screen with another scaling
    /// makes Windows send a DPI change, and WPF then resizes the window by that factor — a TV-sized window grew across
    /// all screens. So: place, read back, and place again once it is on the target screen (no more DPI change then).
    /// </summary>
    /// <returns>True when the window ended up exactly there.</returns>
    public static bool SetBounds(Window w, ScreenRect r)
    {
        nint h = new WindowInteropHelper(w).EnsureHandle();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            SetWindowPos(h, 0, r.Left, r.Top, r.Width, r.Height, SWP_NOZORDER | SWP_NOACTIVATE);
            Rect32 now;
            GetWindowRect(h, &now);
            if (now.Left == r.Left && now.Top == r.Top && now.Right == r.Right && now.Bottom == r.Bottom)
            {
                return true;
            }
        }
        return false;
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
    /// <summary>Shows <paramref name="s"/> as a spaced heading, and gives screen readers the plain words (they would
    /// read the spaced text letter by letter).</summary>
    public static System.Windows.Controls.TextBlock ShowSpaced(this System.Windows.Controls.TextBlock block, string s)
    {
        ArgumentNullException.ThrowIfNull(block);
        block.Text = Spaced(s);
        System.Windows.Automation.AutomationProperties.SetName(block, s);
        return block;
    }

    /// <summary>"Hello" → "H E L L O" with thin spaces: the loading screen's wide letter spacing (WPF has none).
    /// For a TextBlock use <see cref="ShowSpaced"/>, which also keeps it readable for screen readers.</summary>
    public static string Spaced(string s) => string.Join(' ', s.ToUpperInvariant().AsEnumerable());
}
