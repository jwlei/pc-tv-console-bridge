using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PcTvConsoleBridge.Core.Input;

namespace PcTvConsoleBridge.Platform.Input;

/// <summary>
/// Controllers read directly as HID devices: PlayStation (DualShock 4, DualSense) and the Switch Pro Controller, only
/// for their console button (PS / Home), the menu buttons and "is one connected". Opened for reading, shared, so Steam,
/// DS4Windows and games keep working with them (unless a tool hides the controller, e.g. HidHide). Nothing is ever
/// written to them. New controllers are found every few seconds; each is read on its own task.
/// </summary>
public sealed partial class HidPads : IDisposable
{
    private static readonly TimeSpan Rescan = TimeSpan.FromSeconds(5);
    private readonly Dictionary<string, Pad> _pads = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _scanLock = new();
    private readonly HashSet<string> _otherDevices = new(StringComparer.OrdinalIgnoreCase);   // checked once: not Sony
    private TimeSpan? _lastScan;
    private long _nextOrder;

    /// <summary>A controller is connected.</summary>
    public bool AnyConnected(TimeSpan now)
    {
        Scan(now);
        lock (_pads)
        {
            return _pads.Count > 0;
        }
    }

    /// <summary>The console button (PS / Home) of each controller, in the order they were connected (the first is
    /// player 1 when no Xbox-style controller is connected).</summary>
    public IReadOnlyList<bool> ConsoleButtons(TimeSpan now)
    {
        Scan(now);
        lock (_pads)
        {
            return [.. _pads.Values.OrderBy(p => p.Order).Select(p => p.ButtonDown)];
        }
    }

    /// <summary>D-pad, ✕ and ○ on any controller (no rescan: cheap, called often).</summary>
    public NavButtons ReadNav()
    {
        lock (_pads)
        {
            return _pads.Values.Aggregate(NavButtons.None, (n, p) => n | (NavButtons)p.Nav);
        }
    }

    public IReadOnlyList<string> ConnectedModels()
    {
        lock (_pads)
        {
            return [.. _pads.Values.OrderBy(p => p.Order).Select(p => p.Model)];
        }
    }

    private void Scan(TimeSpan now)
    {
        lock (_scanLock)   // the button loop and the UI may both ask
        {
            ScanLocked(now);
        }
    }

    private void ScanLocked(TimeSpan now)
    {
        if (_lastScan is TimeSpan last && now - last < Rescan)
        {
            return;
        }
        _lastScan = now;
        foreach ((string path, ushort vendor, ushort product) in FindDevices(_otherDevices))
        {
            lock (_pads)
            {
                if (_pads.ContainsKey(path))
                {
                    continue;
                }
            }
            SafeFileHandle handle = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, 0);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                continue;
            }
            var pad = new Pad(path, vendor, product, handle, _nextOrder++);
            lock (_pads)
            {
                _pads[path] = pad;
            }
            _ = Task.Run(() => ReadLoopAsync(pad));
        }
    }

    private async Task ReadLoopAsync(Pad pad)
    {
        var buffer = new byte[1024];
        try
        {
            using var stream = new FileStream(pad.Handle, FileAccess.Read, 0, isAsync: true);
            while (!_stop.IsCancellationRequested)
            {
                int n = await stream.ReadAsync(buffer, _stop.Token).ConfigureAwait(false);
                if (n <= 0)
                {
                    break;
                }
                if (HidPadReports.IsConsoleButtonDown(pad.Vendor, pad.Product, buffer.AsSpan(0, n)) is bool down)
                {
                    pad.ButtonDown = down;
                    pad.Nav = (int)HidPadReports.Nav(pad.Vendor, pad.Product, buffer.AsSpan(0, n));
                }
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException)
        {
            // Unplugged or switched off: forgotten below, found again when it comes back.
        }
        finally
        {
            lock (_pads)
            {
                _pads.Remove(pad.Path);
            }
            pad.Handle.Dispose();
        }
    }

    /// <summary>Supported controllers among the HID devices: (device path, vendor ID, product ID).</summary>
    private static unsafe List<(string Path, ushort Vendor, ushort Product)> FindDevices(HashSet<string> otherDevices)
    {
        var found = new List<(string, ushort, ushort)>();
        Guid hid;
        HidD_GetHidGuid(&hid);
        nint set = SetupDiGetClassDevsW(&hid, null, 0, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == -1)
        {
            return found;
        }
        try
        {
            var data = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)sizeof(SP_DEVICE_INTERFACE_DATA) };
            byte* detail = stackalloc byte[4096];
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, 0, &hid, i, &data); i++)
            {
                uint needed = 0;
                SetupDiGetDeviceInterfaceDetailW(set, &data, null, 0, &needed, 0);
                if (needed == 0 || needed > 4096)
                {
                    continue;
                }
                *(uint*)detail = (uint)(IntPtr.Size == 8 ? 8 : 6);   // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W
                if (!SetupDiGetDeviceInterfaceDetailW(set, &data, detail, needed, null, 0))
                {
                    continue;
                }
                string path = new((char*)(detail + 4));
                if (otherDevices.Contains(path))
                {
                    continue;
                }
                using SafeFileHandle probe = CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, 0, 0);
                if (probe.IsInvalid)
                {
                    continue;
                }
                var attributes = new HIDD_ATTRIBUTES { Size = (uint)sizeof(HIDD_ATTRIBUTES) };
                if (HidD_GetAttributes(probe, &attributes) && HidPadReports.IsSupported(attributes.VendorID, attributes.ProductID))
                {
                    found.Add((path, attributes.VendorID, attributes.ProductID));
                }
                else if (otherDevices.Count < 1000)
                {
                    otherDevices.Add(path);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return found;
    }

    public void Dispose()
    {
        _stop.Cancel();
        lock (_pads)
        {
            foreach (Pad p in _pads.Values)
            {
                p.Handle.Dispose();
            }
            _pads.Clear();
        }
        _stop.Dispose();
    }

    private sealed class Pad(string path, ushort vendor, ushort product, SafeFileHandle handle, long order)
    {
        public string Path { get; } = path;
        public ushort Vendor { get; } = vendor;
        public ushort Product { get; } = product;
        public SafeFileHandle Handle { get; } = handle;
        public long Order { get; } = order;
        public string Model => HidPadReports.Model(Vendor, Product);
        public volatile bool ButtonDown;
        public volatile int Nav;
    }

    private const uint GENERIC_READ = 0x80000000, FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3, FILE_FLAG_OVERLAPPED = 0x40000000;
    private const uint DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public nint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public uint Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [LibraryImport("hid.dll")]
    private static unsafe partial void HidD_GetHidGuid(Guid* guid);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static unsafe partial bool HidD_GetAttributes(SafeFileHandle device, HIDD_ATTRIBUTES* attributes);

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW")]
    private static unsafe partial nint SetupDiGetClassDevsW(Guid* classGuid, char* enumerator, nint parent, uint flags);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetupDiEnumDeviceInterfaces(nint set, nint deviceInfo, Guid* interfaceGuid, uint index, SP_DEVICE_INTERFACE_DATA* data);

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetupDiGetDeviceInterfaceDetailW(nint set, SP_DEVICE_INTERFACE_DATA* data, byte* detail, uint size, uint* required, nint deviceInfo);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiDestroyDeviceInfoList(nint set);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint creation, uint flags, nint template);
}
