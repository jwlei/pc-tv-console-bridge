using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Platform.Native;

namespace PcTvConsoleBridge.Platform.Screens;

/// <summary>A screen as Windows lists it: its position in Windows' list (what Playnite stores as "Monitor"),
/// its current DISPLAYn name (for display only, it changes) and the stable hardware ID.</summary>
public sealed record ScreenDetails(int Index, string DeviceName, nint Handle, DisplayScreen Screen, int ScalePercent);

/// <summary>The screens connected right now.</summary>
public sealed class ScreenSnapshot
{
    internal ScreenSnapshot(IReadOnlyList<ScreenDetails> screens) => Screens = screens;

    public IReadOnlyList<ScreenDetails> Screens { get; }

    public ScreenLayout ToLayout(string tvHardwareId, string? deskMainHardwareId) =>
        new([.. Screens.Select(s => s.Screen)], tvHardwareId, string.IsNullOrEmpty(deskMainHardwareId) ? null : deskMainHardwareId);

    /// <summary>Hardware ID of the screen with this monitor handle.</summary>
    public string? IdOf(nint monitor) => Screens.FirstOrDefault(s => s.Handle == monitor)?.Screen.HardwareId;

    /// <summary>0-based position in Windows' screen list, -1 when not connected.</summary>
    public int IndexOf(string hardwareId) =>
        Screens.FirstOrDefault(s => string.Equals(s.Screen.HardwareId, hardwareId, StringComparison.OrdinalIgnoreCase))?.Index ?? -1;

    public ScreenDetails? Primary => Screens.FirstOrDefault(s => s.Screen.IsPrimary);
}

public static unsafe partial class ScreenReader
{
    public static ScreenSnapshot Read()
    {
        var handles = new List<nint>();
        GCHandle box = GCHandle.Alloc(handles);
        try
        {
            User32.EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(box));
        }
        finally
        {
            box.Free();
        }

        IReadOnlyDictionary<string, string> monitorBySource = DisplayTopology.MonitorBySource();
        var result = new List<ScreenDetails>(handles.Count);
        for (int i = 0; i < handles.Count; i++)
        {
            MONITORINFOEXW info = default;
            info.cbSize = (uint)sizeof(MONITORINFOEXW);
            if (!User32.GetMonitorInfo(handles[i], &info))
            {
                continue;
            }
            string deviceName = new(info.szDevice);
            string id = monitorBySource.GetValueOrDefault(deviceName)
                        ?? HardwareIdOf(deviceName)
                        ?? deviceName;   // no EDID (e.g. remote session): fall back to its name
            uint dpiX = 96, dpiY = 96;
            _ = GetDpiForMonitor(handles[i], 0 /* MDT_EFFECTIVE_DPI */, &dpiX, &dpiY);
            result.Add(new ScreenDetails(i, deviceName, handles[i], new DisplayScreen(
                id, ToRect(info.rcMonitor), ToRect(info.rcWork), (info.dwFlags & User32.MONITORINFOF_PRIMARY) != 0), (int)(dpiX * 100 / 96)));
        }
        return new ScreenSnapshot(result);
    }

    /// <summary>"\\.\DISPLAY2" → its monitor's hardware ID, e.g. "ABC1234" (fallback when the display configuration
    /// can't be read). The list also keeps monitors the output drove before: the active one wins, and with several and
    /// none active there is no answer (guessing named a desk screen as the disconnected TV).</summary>
    private static string? HardwareIdOf(string deviceName)
    {
        const uint DISPLAY_DEVICE_ACTIVE = 0x1;
        DISPLAY_DEVICEW dd = default;
        var seen = new List<string>();
        for (uint i = 0; i < 8; i++)
        {
            dd.cb = (uint)sizeof(DISPLAY_DEVICEW);
            if (!User32.EnumDisplayDevices(deviceName, i, &dd, 0))
            {
                break;
            }
            string? id = HardwareIds.FromMonitorDeviceId(new string(dd.DeviceID));
            if (id is null)
            {
                continue;
            }
            if ((dd.StateFlags & DISPLAY_DEVICE_ACTIVE) != 0)
            {
                return id;
            }
            seen.Add(id);
        }
        return seen.Count == 1 ? seen[0] : null;
    }

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, uint* dpiX, uint* dpiY);

    internal static ScreenRect ToRect(RECT r) => new(r.Left, r.Top, r.Right, r.Bottom);

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint hdc, RECT* rect, nint state)
    {
        ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(monitor);
        return 1;
    }
}
