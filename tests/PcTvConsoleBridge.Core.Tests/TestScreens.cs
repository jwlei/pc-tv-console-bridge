using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.Core.Tests;

/// <summary>
/// A typical setup: side screen (1920×1200) left of the main desk screen (2560×1440, Windows' main display, taskbar
/// 48 px), and a 4K TV to the right.
/// </summary>
internal static class TestScreens
{
    public const string TvId = "TVX0001", DeskId = "DSK0001", SideId = "SID0001";

    public static readonly DisplayScreen SideScreen = new(SideId, new(-1920, 0, 0, 1200), new(-1920, 0, 0, 1200));
    public static readonly DisplayScreen DeskScreen = new(DeskId, new(0, 0, 2560, 1440), new(0, 0, 2560, 1392), IsPrimary: true);
    public static readonly DisplayScreen TvScreen = new(TvId, new(2560, 0, 6400, 2160), new(2560, 0, 6400, 2160));

    public static ScreenLayout Layout(bool tvConnected = true, string? deskMain = DeskId) =>
        new(tvConnected ? [SideScreen, DeskScreen, TvScreen] : [SideScreen, DeskScreen], TvId, deskMain);

    public const string GamesRoot = @"D:\Games\";

    /// <summary>A visible, normal window of <paramref name="exePath"/> at <paramref name="bounds"/> on <paramref name="screen"/>.</summary>
    public static WindowInfo Window(string exePath, ScreenRect bounds, DisplayScreen screen, nint handle = 1, int pid = 100) => new()
    {
        Handle = handle,
        ProcessId = pid,
        ExePath = exePath,
        Title = "Window",
        ClassName = "SomeClass",
        IsVisible = true,
        Bounds = bounds,
        RestoreBounds = bounds,
        ScreenId = screen.HardwareId,
    };

    public static WindowInfo GameOnDesk(nint handle = 1, int pid = 100) =>
        Window(@"D:\Games\Foo\foo.exe", ScreenRect.FromSize(200, 100, 1280, 720), DeskScreen, handle, pid);

    public static WindowInfo GameOnTv(nint handle = 2, int pid = 200) =>
        Window(@"D:\Games\Foo\foo.exe", ScreenRect.FromSize(3000, 200, 1280, 720), TvScreen, handle, pid);

    public static WindowInfo AppOnDesk(string exe = @"C:\Program Files\Editor\editor.exe", nint handle = 3, int pid = 300) =>
        Window(exe, ScreenRect.FromSize(100, 100, 800, 600), DeskScreen, handle, pid);

    public static WindowInfo AppOnTv(string exe = @"C:\Program Files\Editor\editor.exe", nint handle = 4, int pid = 400) =>
        Window(exe, ScreenRect.FromSize(3000, 100, 800, 600), TvScreen, handle, pid);
}
