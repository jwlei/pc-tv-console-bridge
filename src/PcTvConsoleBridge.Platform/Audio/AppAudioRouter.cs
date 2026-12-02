using System.Runtime.InteropServices;
using PcTvConsoleBridge.Platform.Native;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.Platform.Audio;

/// <summary>Sends one program's sound to a chosen output, leaving every other program alone.</summary>
public interface IAppAudioRouter
{
    /// <summary>Why it can't be used, or null when it works.</summary>
    string? Problem { get; }

    /// <summary>Routes every running process of <paramref name="exeName"/> (e.g. "foo.exe") to <paramref name="deviceId"/>;
    /// null/empty = back to Windows' default output. Applies to running processes only.</summary>
    /// <returns>How many processes were changed.</returns>
    int Route(string exeName, string? deviceId);
}

/// <summary>
/// Windows' own per-app output setting ("App volume and device preferences" in Settings), through its internal
/// AudioPolicyConfig interface — the same one EarTrumpet and NirSoft's tools use. Not documented by Microsoft, so a
/// Windows update could change it: <see cref="Problem"/> then says so and the svcl fallback can be chosen.
/// </summary>
public sealed unsafe class NativeAppAudioRouter : IAppAudioRouter, IDisposable
{
    private const string MmDevApiToken = @"\\?\SWD#MMDEVAPI#";
    private const string RenderInterface = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
    private const int SetPersistedSlot = 25, GetPersistedSlot = 26, ClearAllSlot = 27;   // vtable slots after IInspectable

    private nint _factory;

    public NativeAppAudioRouter()
    {
        try
        {
            _factory = CreateFactory();
            if (_factory == 0)
            {
                Problem = "Windows' per-app sound setting isn't available on this Windows version.";
            }
        }
        catch (Exception e) when (e is COMException or EntryPointNotFoundException or DllNotFoundException)
        {
            Problem = "Windows' per-app sound setting isn't available: " + e.Message;
        }
    }

    public string? Problem { get; }

    public int Route(string exeName, string? deviceId)
    {
        ArgumentException.ThrowIfNullOrEmpty(exeName);
        if (_factory == 0)
        {
            return 0;
        }
        int changed = 0;
        foreach (int pid in SafeProcess.ProcessIdsOf(exeName))
        {
            if (SetForProcess((uint)pid, deviceId))
            {
                changed++;
            }
        }
        return changed;
    }

    /// <summary>The output a process is set to, or null when it follows Windows' default.</summary>
    public string? GetForProcess(uint processId)
    {
        if (_factory == 0)
        {
            return null;
        }
        nint h = 0;
        var get = (delegate* unmanaged[Stdcall]<nint, uint, int, int, nint*, int>)Slot(GetPersistedSlot);
        int hr = get(_factory, processId, (int)AudioDevices.EDataFlow.Render, (int)AudioDevices.ERole.Multimedia, &h);
        if (hr != 0)
        {
            return null;
        }
        try
        {
            return StripEndpoint(HString.Read(h));
        }
        finally
        {
            if (h != 0)
            {
                _ = Combase.WindowsDeleteString(h);
            }
        }
    }

    /// <summary>
    /// Windows only accepts the change for processes that have an audio session (E_INVALIDARG otherwise), so a
    /// program counts as moved when at least one of its processes accepted it. Windows then remembers the choice for
    /// that program, and its later processes follow it.
    /// </summary>
    private bool SetForProcess(uint processId, string? deviceId)
    {
        var set = (delegate* unmanaged[Stdcall]<nint, uint, int, int, nint, int>)Slot(SetPersistedSlot);
        using var full = new HString(string.IsNullOrEmpty(deviceId) ? null : MmDevApiToken + deviceId + RenderInterface);
        int hr1 = set(_factory, processId, (int)AudioDevices.EDataFlow.Render, (int)AudioDevices.ERole.Console, full.Handle);
        int hr2 = set(_factory, processId, (int)AudioDevices.EDataFlow.Render, (int)AudioDevices.ERole.Multimedia, full.Handle);
        LastResult = hr1 != 0 ? hr1 : hr2;
        return hr1 == 0 && hr2 == 0;
    }

    /// <summary>
    /// Clears every program's own output choice, like the Reset button in Windows' "App volume and device
    /// preferences" (also choices made there by hand). The only way to clear programs that aren't running.
    /// </summary>
    public bool ClearAllRoutes()
    {
        if (_factory == 0)
        {
            return false;
        }
        var clear = (delegate* unmanaged[Stdcall]<nint, int>)Slot(ClearAllSlot);
        LastResult = clear(_factory);
        return LastResult == 0;
    }

    /// <summary>Windows' answer to the last change (0 = OK), for diagnostics.</summary>
    public int LastResult { get; private set; }

    private nint Slot(int index) => (*(nint**)_factory)[index];

    internal static string? StripEndpoint(string? full)
    {
        if (string.IsNullOrEmpty(full))
        {
            return null;
        }
        string s = full;
        if (s.StartsWith(MmDevApiToken, StringComparison.OrdinalIgnoreCase))
        {
            s = s[MmDevApiToken.Length..];
        }
        int hash = s.IndexOf('#', StringComparison.Ordinal);
        return hash >= 0 ? s[..hash] : s;
    }

    private static nint CreateFactory()
    {
        // The interface ID changed in Windows 10 build 21390.
        Guid iid = Environment.OSVersion.Version.Build >= 21390
            ? new Guid("ab3d4648-e242-459f-b02f-541c70306324")
            : new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258");
        using var cls = new HString("Windows.Media.Internal.AudioPolicyConfig");
        nint factory;
        int hr = Combase.RoGetActivationFactory(cls.Handle, &iid, &factory);
        if (hr == Combase.CO_E_NOTINITIALIZED)
        {
            _ = Combase.RoInitialize(1);   // multithreaded
            hr = Combase.RoGetActivationFactory(cls.Handle, &iid, &factory);
        }
        return hr == 0 ? factory : 0;
    }

    public void Dispose()
    {
        if (_factory != 0)
        {
            Marshal.Release(_factory);
            _factory = 0;
        }
    }
}

/// <summary>Fallback: NirSoft svcl.exe (installed by the user) — "svcl /SetAppDefault &lt;device&gt; all &lt;exe&gt;".</summary>
public sealed class SvclAppAudioRouter(string svclPath) : IAppAudioRouter
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public string? Problem => SafeProcess.CheckExe(svclPath);

    public int Route(string exeName, string? deviceId)
    {
        ArgumentException.ThrowIfNullOrEmpty(exeName);
        if (Problem is not null)
        {
            return 0;
        }
        // svcl names Windows' default output "DefaultRenderDevice".
        string device = string.IsNullOrEmpty(deviceId) ? "DefaultRenderDevice" : deviceId;
        ProcessResult r = SafeProcess.Run(svclPath, ["/SetAppDefault", device, "all", exeName], Timeout);
        return r.ExitCode == 0 && !r.TimedOut ? SafeProcess.ProcessIdsOf(exeName).Count : 0;
    }

    public override string ToString() => $"svcl ({Path.GetFileName(svclPath)})";
}
