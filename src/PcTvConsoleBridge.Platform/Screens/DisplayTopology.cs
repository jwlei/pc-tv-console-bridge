using System.Runtime.InteropServices;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.Platform.Screens;

/// <summary>
/// Changes which screens are on and which is the main display, and HDR on a screen, through Windows' display
/// configuration API (the same one Settings → Display uses). Changes are applied <b>without saving</b> them to Windows'
/// display settings, so <see cref="RestoreSaved"/> always brings back the user's own layout — also after a crash.
/// </summary>
public static unsafe partial class DisplayTopology
{
    private const uint QDC_ONLY_ACTIVE_PATHS = 0x2;
    private const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x20, SDC_APPLY = 0x80, SDC_ALLOW_CHANGES = 0x400;
    private const uint SDC_USE_DATABASE_CURRENT = 0xF;
    private const uint ModeSource = 1, ModeTarget = 2;
    private const int GetSourceName = 1, GetTargetName = 2, GetAdvancedColorInfo = 9, SetAdvancedColorState = 10;

    /// <summary>The hardware IDs of the screens that are on now.</summary>
    public static IReadOnlyList<string> ActiveScreens()
    {
        if (!Query(out PathInfo[] paths, out _))
        {
            return [];
        }
        return [.. paths.Select(p => IdOf(p)).OfType<string>()];
    }

    /// <summary>
    /// Makes the TV the main display (<paramref name="makeMain"/>) and/or turns every other screen off
    /// (<paramref name="othersOff"/>). Returns null when done, else why not.
    /// </summary>
    public static string? Apply(string tvHardwareId, bool makeMain, bool othersOff)
    {
        if (!Query(out PathInfo[] paths, out ModeInfo[] modes))
        {
            return "couldn't read the display configuration";
        }
        int tv = Array.FindIndex(paths, p => string.Equals(IdOf(p), tvHardwareId, StringComparison.OrdinalIgnoreCase));
        if (tv < 0)
        {
            return "the TV isn't an active screen";
        }
        uint tvSource = paths[tv].SourceModeIndex;
        if (tvSource >= modes.Length || modes[tvSource].InfoType != ModeSource)
        {
            return "the TV's screen mode wasn't found";
        }
        if (othersOff)
        {
            // Keep only the TV's path, with its two modes, at position 0,0 (which makes it the main display).
            PathInfo path = paths[tv];
            ModeInfo source = modes[tvSource];
            source.PositionX = 0;
            source.PositionY = 0;
            var kept = new List<ModeInfo> { source };
            path.SourceModeIndex = 0;
            if (path.TargetModeIndex < modes.Length && modes[path.TargetModeIndex].InfoType == ModeTarget)
            {
                kept.Add(modes[path.TargetModeIndex]);
                path.TargetModeIndex = 1;
            }
            else
            {
                path.TargetModeIndex = uint.MaxValue;   // DISPLAYCONFIG_PATH_MODE_IDX_INVALID: Windows picks
            }
            return Set([path], [.. kept]);
        }
        if (makeMain)
        {
            // The main display is the one at 0,0: shift every screen so the TV is there.
            int dx = modes[tvSource].PositionX, dy = modes[tvSource].PositionY;
            if (dx == 0 && dy == 0)
            {
                return null;   // already the main display
            }
            for (int i = 0; i < modes.Length; i++)
            {
                if (modes[i].InfoType == ModeSource)
                {
                    modes[i].PositionX -= dx;
                    modes[i].PositionY -= dy;
                }
            }
            return Set(paths, modes);
        }
        return null;
    }

    /// <summary>
    /// Each active screen output ("\\.\DISPLAY1") → the hardware ID of the monitor it drives right now. Authoritative:
    /// the older device list also names monitors an output drove before (a disconnected TV stays listed, first, under
    /// the output that now drives a desk screen).
    /// </summary>
    public static IReadOnlyDictionary<string, string> MonitorBySource()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Query(out PathInfo[] paths, out _))
        {
            return result;
        }
        foreach (PathInfo path in paths)
        {
            var name = new SourceDeviceName
            {
                Header = new DeviceInfoHeader
                {
                    Type = GetSourceName, Size = (uint)sizeof(SourceDeviceName),
                    AdapterLow = path.SourceAdapterLow, AdapterHigh = path.SourceAdapterHigh, Id = path.SourceId,
                },
            };
            if (DisplayConfigGetDeviceInfo(&name.Header) == 0 && IdOf(path) is string id)
            {
                result.TryAdd(new string(name.ViewGdiDeviceName), id);   // a cloned output: its first monitor
            }
        }
        return result;
    }

    /// <summary>
    /// Takes the TV out of the screen layout (like "Disconnect this display", but not saved): the other screens keep
    /// their places. When the TV is the main display, a desk screen becomes it in the same change
    /// (<see cref="DeskWithoutTv"/>; <paramref name="deskMain"/> = the one that was before). Refused when the TV is
    /// the only screen. Returns null when done, else why not.
    /// </summary>
    public static string? Disconnect(string tvHardwareId, string? deskMain)
    {
        if (!Query(out PathInfo[] paths, out ModeInfo[] modes))
        {
            return "couldn't read the display configuration";
        }
        int tv = Array.FindIndex(paths, p => string.Equals(IdOf(p), tvHardwareId, StringComparison.OrdinalIgnoreCase));
        if (tv < 0)
        {
            return "the TV isn't an active screen";
        }
        if (paths.Length < 2)
        {
            return "the TV is the only screen";
        }
        // The other paths, with the modes they use renumbered (a mode only the TV used is left out).
        var keptModes = new List<ModeInfo>();
        var renumbered = new Dictionary<uint, uint>();
        uint Keep(uint index)
        {
            if (index >= modes.Length)
            {
                return uint.MaxValue;   // DISPLAYCONFIG_PATH_MODE_IDX_INVALID
            }
            if (!renumbered.TryGetValue(index, out uint kept))
            {
                kept = (uint)keptModes.Count;
                keptModes.Add(modes[index]);
                renumbered[index] = kept;
            }
            return kept;
        }
        var keptPaths = new List<PathInfo>();
        var places = new List<(string?, ScreenPoint)>();
        for (int i = 0; i < paths.Length; i++)
        {
            if (i != tv)
            {
                PathInfo path = paths[i];
                if (path.SourceModeIndex < modes.Length && modes[path.SourceModeIndex] is { InfoType: ModeSource } place)
                {
                    places.Add((IdOf(path), new ScreenPoint(place.PositionX, place.PositionY)));
                }
                path.SourceModeIndex = Keep(path.SourceModeIndex);
                path.TargetModeIndex = Keep(path.TargetModeIndex);
                keptPaths.Add(path);
            }
        }
        ScreenPoint shift = DeskWithoutTv.Shift(places, deskMain);
        ModeInfo[] kept = [.. keptModes];
        for (int i = 0; i < kept.Length; i++)
        {
            if (kept[i].InfoType == ModeSource)
            {
                kept[i].PositionX -= shift.X;
                kept[i].PositionY -= shift.Y;
            }
        }
        return Set([.. keptPaths], kept);
    }

    /// <summary>Back to the layout saved in Windows' display settings (the user's own). True when Windows accepted it.</summary>
    public static bool RestoreSaved() => SetDisplayConfig(0, null, 0, null, SDC_APPLY | SDC_USE_DATABASE_CURRENT) == 0;

    /// <summary>HDR ("advanced color") on that screen: null when it doesn't support it or isn't on.</summary>
    public static bool? GetHdr(string hardwareId)
    {
        if (!Find(hardwareId, out PathInfo path))
        {
            return null;
        }
        var info = new AdvancedColorInfo { Header = Header(GetAdvancedColorInfo, sizeof(AdvancedColorInfo), path) };
        if (DisplayConfigGetDeviceInfo(&info.Header) != 0 || (info.Value & 1) == 0)
        {
            return null;   // not supported
        }
        return (info.Value & 2) != 0;
    }

    /// <summary>Turns HDR on that screen on or off. True when Windows accepted it.</summary>
    public static bool SetHdr(string hardwareId, bool on)
    {
        if (!Find(hardwareId, out PathInfo path))
        {
            return false;
        }
        var state = new AdvancedColorState { Header = Header(SetAdvancedColorState, sizeof(AdvancedColorState), path), Value = on ? 1u : 0u };
        return DisplayConfigSetDeviceInfo(&state.Header) == 0;
    }

    private static bool Find(string hardwareId, out PathInfo path)
    {
        path = default;
        if (!Query(out PathInfo[] paths, out _))
        {
            return false;
        }
        int i = Array.FindIndex(paths, p => string.Equals(IdOf(p), hardwareId, StringComparison.OrdinalIgnoreCase));
        if (i < 0)
        {
            return false;
        }
        path = paths[i];
        return true;
    }

    private static string? Set(PathInfo[] paths, ModeInfo[] modes)
    {
        fixed (PathInfo* p = paths)
        fixed (ModeInfo* m = modes)
        {
            int r = SetDisplayConfig((uint)paths.Length, p, (uint)modes.Length, m,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES);
            return r == 0 ? null : $"Windows refused the change (error {r})";
        }
    }

    private static bool Query(out PathInfo[] paths, out ModeInfo[] modes)
    {
        paths = [];
        modes = [];
        for (int attempt = 0; attempt < 3; attempt++)   // the configuration can change between the two calls
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) != 0)
            {
                return false;
            }
            var p = new PathInfo[pathCount];
            var m = new ModeInfo[modeCount];
            int r;
            fixed (PathInfo* pp = p)
            fixed (ModeInfo* mm = m)
            {
                r = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, pp, ref modeCount, mm, 0);
            }
            if (r == 0)
            {
                paths = p[..(int)pathCount];
                modes = m[..(int)modeCount];
                return true;
            }
            if (r != 122)   // ERROR_INSUFFICIENT_BUFFER: try again
            {
                return false;
            }
        }
        return false;
    }

    private static string? IdOf(PathInfo path)
    {
        var name = new TargetDeviceName { Header = Header(GetTargetName, sizeof(TargetDeviceName), path) };
        if (DisplayConfigGetDeviceInfo(&name.Header) != 0)
        {
            return null;
        }
        return HardwareIds.FromMonitorDevicePath(new string(name.MonitorDevicePath));
    }

    private static DeviceInfoHeader Header(int type, int size, PathInfo path) =>
        new() { Type = type, Size = (uint)size, AdapterLow = path.TargetAdapterLow, AdapterHigh = path.TargetAdapterHigh, Id = path.TargetId };

    // ----- native layouts (wingdi.h) -----

    [StructLayout(LayoutKind.Sequential)]
    private struct SourceDeviceName
    {
        public DeviceInfoHeader Header;
        public fixed char ViewGdiDeviceName[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PathInfo
    {
        public uint SourceAdapterLow;
        public int SourceAdapterHigh;
        public uint SourceId;
        public uint SourceModeIndex;
        public uint SourceStatus;
        public uint TargetAdapterLow;
        public int TargetAdapterHigh;
        public uint TargetId;
        public uint TargetModeIndex;
        public int OutputTechnology;
        public int Rotation;
        public int Scaling;
        public uint RefreshNumerator;
        public uint RefreshDenominator;
        public int ScanLineOrdering;
        public int TargetAvailable;
        public uint TargetStatus;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct ModeInfo
    {
        [FieldOffset(0)] public uint InfoType;
        [FieldOffset(4)] public uint Id;
        [FieldOffset(8)] public uint AdapterLow;
        [FieldOffset(12)] public int AdapterHigh;

        // Source mode: width, height, pixel format, then the position on the desktop.
        [FieldOffset(16)] public uint Width;
        [FieldOffset(20)] public uint Height;
        [FieldOffset(24)] public int PixelFormat;
        [FieldOffset(28)] public int PositionX;
        [FieldOffset(32)] public int PositionY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfoHeader
    {
        public int Type;
        public uint Size;
        public uint AdapterLow;
        public int AdapterHigh;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TargetDeviceName
    {
        public DeviceInfoHeader Header;
        public uint Flags;
        public int OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;
        public fixed char FriendlyName[64];
        public fixed char MonitorDevicePath[128];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdvancedColorInfo
    {
        public DeviceInfoHeader Header;
        public uint Value;
        public int ColorEncoding;
        public uint BitsPerColorChannel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdvancedColorState
    {
        public DeviceInfoHeader Header;
        public uint Value;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

    [LibraryImport("user32.dll")]
    private static partial int QueryDisplayConfig(uint flags, ref uint pathCount, PathInfo* paths, ref uint modeCount, ModeInfo* modes, nint topology);

    [LibraryImport("user32.dll")]
    private static partial int SetDisplayConfig(uint pathCount, PathInfo* paths, uint modeCount, ModeInfo* modes, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int DisplayConfigGetDeviceInfo(DeviceInfoHeader* request);

    [LibraryImport("user32.dll")]
    private static partial int DisplayConfigSetDeviceInfo(DeviceInfoHeader* request);
}
