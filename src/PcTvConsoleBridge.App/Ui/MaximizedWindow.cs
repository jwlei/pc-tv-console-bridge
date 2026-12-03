using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// Borderless windows (WindowStyle None) cover the taskbar when maximised. This answers Windows' "how big may you get"
/// question (WM_GETMINMAXINFO) with the work area of the screen the window is on, in that screen's pixels, and keeps the
/// window's minimum size.
/// </summary>
internal static unsafe partial class MaximizedWindow
{
    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    public static void KeepInWorkArea(Window w)
    {
        nint handle = new WindowInteropHelper(w).Handle;
        HwndSource.FromHwnd(handle)?.AddHook((nint hwnd, int msg, nint wParam, nint lParam, ref bool handled) =>
        {
            if (msg == WM_GETMINMAXINFO)
            {
                Fill(w, hwnd, (MinMaxInfo*)lParam);
                handled = true;
            }
            return 0;
        });
    }

    private static void Fill(Window w, nint hwnd, MinMaxInfo* info)
    {
        nint monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        MonitorInfo mi = default;
        mi.Size = (uint)sizeof(MonitorInfo);
        if (monitor == 0 || !GetMonitorInfoW(monitor, &mi))
        {
            return;
        }
        // Position is relative to the monitor's corner.
        info->MaxPosition = new Point32 { X = mi.Work.Left - mi.Monitor.Left, Y = mi.Work.Top - mi.Monitor.Top };
        info->MaxSize = new Point32 { X = mi.Work.Right - mi.Work.Left, Y = mi.Work.Bottom - mi.Work.Top };
        double scale = GetDpiForWindow(hwnd) / 96.0;
        if (scale <= 0)
        {
            scale = 1;
        }
        info->MinTrackSize = new Point32 { X = (int)(w.MinWidth * scale), Y = (int)(w.MinHeight * scale) };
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
    private struct MinMaxInfo
    {
        public Point32 Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect32 Monitor, Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint hwnd, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint monitor, MonitorInfo* info);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);
}
