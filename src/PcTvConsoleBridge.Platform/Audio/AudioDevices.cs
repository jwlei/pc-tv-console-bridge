using System.Runtime.InteropServices;

namespace PcTvConsoleBridge.Platform.Audio;

/// <summary>A sound output. <see cref="Id"/> is Windows' endpoint ID, e.g. {0.0.0.00000000}.{guid} (stable).</summary>
public sealed record AudioDevice(string Id, string Name, bool IsDefault);

/// <summary>Lists the active sound outputs (Core Audio API).</summary>
public static class AudioDevices
{
    public static IReadOnlyList<AudioDevice> ListOutputs()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        try
        {
            string? defaultId = null;
            if (enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out IMMDevice? def) == 0 && def is not null)
            {
                def.GetId(out defaultId);
                Marshal.ReleaseComObject(def);
            }

            Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(EDataFlow.Render, DeviceStateActive, out IMMDeviceCollection list));
            try
            {
                list.GetCount(out uint count);
                var result = new List<AudioDevice>((int)count);
                for (uint i = 0; i < count; i++)
                {
                    if (list.Item(i, out IMMDevice device) != 0)
                    {
                        continue;
                    }
                    try
                    {
                        device.GetId(out string id);
                        result.Add(new AudioDevice(id, FriendlyName(device) ?? id, string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)));
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }
                return result;
            }
            finally
            {
                Marshal.ReleaseComObject(list);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    /// <summary>
    /// Where each process is playing right now: process ID → the outputs where it has an active (playing) sound session.
    /// Idle sessions don't count: some games (XAudio2 2.7) keep one on every output. Read-only. Used to check that a program's sound really moved, not just that Windows accepted the setting.
    /// </summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<string>> SessionsByProcess()
    {
        var result = new Dictionary<int, List<string>>();
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        try
        {
            if (enumerator.EnumAudioEndpoints(EDataFlow.Render, DeviceStateActive, out IMMDeviceCollection list) != 0)
            {
                return new Dictionary<int, IReadOnlyList<string>>();
            }
            try
            {
                list.GetCount(out uint count);
                for (uint i = 0; i < count; i++)
                {
                    if (list.Item(i, out IMMDevice device) != 0)
                    {
                        continue;
                    }
                    try
                    {
                        device.GetId(out string deviceId);
                        AddSessions(device, deviceId, result);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(list);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
        return result.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value);
    }

    private static void AddSessions(IMMDevice device, string deviceId, Dictionary<int, List<string>> result)
    {
        Guid iid = typeof(IAudioSessionManager2).GUID;
        if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, 0, out object o) != 0)
        {
            return;
        }
        var manager = (IAudioSessionManager2)o;
        try
        {
            if (manager.GetSessionEnumerator(out IAudioSessionEnumerator sessions) != 0)
            {
                return;
            }
            try
            {
                sessions.GetCount(out int n);
                for (int i = 0; i < n; i++)
                {
                    if (sessions.GetSession(i, out IAudioSessionControl2 s) != 0)
                    {
                        continue;
                    }
                    try
                    {
                        if (s.GetState(out int state) == 0 && state == 1 /* active = playing now */ && s.GetProcessId(out uint pid) == 0 && pid != 0)
                        {
                            if (!result.TryGetValue((int)pid, out List<string>? devices))
                            {
                                result[(int)pid] = devices = [];
                            }
                            if (!devices.Contains(deviceId, StringComparer.OrdinalIgnoreCase))
                            {
                                devices.Add(deviceId);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(s);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(sessions);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }

    private const uint DeviceStateActive = 1;

    private static string? FriendlyName(IMMDevice device)
    {
        if (device.OpenPropertyStore(0 /* STGM_READ */, out IPropertyStore store) != 0)
        {
            return null;
        }
        try
        {
            var key = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);   // PKEY_Device_FriendlyName
            if (store.GetValue(ref key, out PropVariant value) != 0)
            {
                return null;
            }
            try
            {
                return value.Type == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally
            {
                _ = PropVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

#pragma warning disable CA1712, IDE0051 // native names
    internal enum EDataFlow
    {
        Render = 0,
        Capture = 1,
    }

    internal enum ERole
    {
        Console = 0,
        Multimedia = 1,
        Communications = 2,
    }
#pragma warning restore CA1712, IDE0051

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey(Guid format, uint id)
    {
        public readonly Guid Format = format;
        public readonly uint Id = id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        public ushort Reserved1, Reserved2, Reserved3;
        public nint Pointer;
        public nint Pointer2;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorCom;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow flow, uint stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow flow, ERole role, out IMMDevice? device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(nint sessionGuid, uint flags, out nint control);
        [PreserveSig] int GetSimpleAudioVolume(nint sessionGuid, uint flags, out nint volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
    }

    /// <summary>IAudioSessionControl + IAudioSessionControl2, in vtable order.</summary>
    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out nint name);
        [PreserveSig] int SetDisplayName(nint name, nint context);
        [PreserveSig] int GetIconPath(out nint path);
        [PreserveSig] int SetIconPath(nint path, nint context);
        [PreserveSig] int GetGroupingParam(out Guid param);
        [PreserveSig] int SetGroupingParam(nint param, nint context);
        [PreserveSig] int RegisterAudioSessionNotification(nint client);
        [PreserveSig] int UnregisterAudioSessionNotification(nint client);
        [PreserveSig] int GetSessionIdentifier(out nint id);
        [PreserveSig] int GetSessionInstanceIdentifier(out nint id);
        [PreserveSig] int GetProcessId(out uint pid);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }
}
