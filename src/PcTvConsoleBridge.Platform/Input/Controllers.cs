using PcTvConsoleBridge.Core.Input;
using PcTvConsoleBridge.Platform.Native;

namespace PcTvConsoleBridge.Platform.Input;

/// <summary>
/// Xbox-style (XInput) controllers: whether one is connected, and the Guide (Xbox) button, which only XInput's
/// hidden XInputGetStateEx (ordinal 100 in xinput1_4.dll) reports.
/// </summary>
public sealed unsafe class Controllers
{
    private const ushort GuideButton = 0x0400;
    private const uint ErrorSuccess = 0;
    private static readonly TimeSpan EmptySlotRescan = TimeSpan.FromSeconds(3);

    private readonly delegate* unmanaged<uint, XINPUT_STATE*, uint> _getState;
    private readonly delegate* unmanaged<uint, XINPUT_STATE*, uint> _getStateEx;
    private readonly delegate* unmanaged<uint, XINPUT_VIBRATION*, uint> _setState;
    private readonly bool[] _connected = [true, true, true, true];
    private TimeSpan? _lastScan;   // null = never (TimeSpan.MinValue would overflow in "now - last")

    public Controllers()
    {
        // Only from System32, never from the current folder.
        nint module = Kernel32.LoadLibraryEx("xinput1_4.dll", 0, Kernel32.LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (module == 0)
        {
            return;
        }
        _getState = (delegate* unmanaged<uint, XINPUT_STATE*, uint>)Kernel32.GetProcAddress(module, "XInputGetState");
        _getStateEx = (delegate* unmanaged<uint, XINPUT_STATE*, uint>)Kernel32.GetProcAddressOrdinal(module, 100);
        _setState = (delegate* unmanaged<uint, XINPUT_VIBRATION*, uint>)Kernel32.GetProcAddress(module, "XInputSetState");
    }

    /// <summary>XInput is available at all.</summary>
    public bool IsAvailable => _getState != null;

    /// <summary>The Guide button can be read.</summary>
    public bool CanReadGuide => _getStateEx != null;

    /// <summary>At least one controller is on and connected.</summary>
    public bool AnyConnected()
    {
        if (_getState == null)
        {
            return false;
        }
        XINPUT_STATE s;
        for (uint i = 0; i < 4; i++)
        {
            if (_getState(i, &s) == ErrorSuccess)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Each slot: is a controller there, is its Guide button held? Poll ~10× a second. Empty slots are slow to ask, so
    /// they are only checked every 3 s (until then they count as empty). Not thread-safe: call from one thread.
    /// </summary>
    public XInputSlot[] ReadGuide(TimeSpan now)
    {
        var slots = new XInputSlot[4];
        if (_getStateEx == null)
        {
            return slots;
        }
        bool rescan = _lastScan is null || now - _lastScan.Value > EmptySlotRescan;
        if (rescan)
        {
            _lastScan = now;
        }
        XINPUT_STATE s;
        for (uint i = 0; i < 4; i++)
        {
            if (!_connected[i] && !rescan)
            {
                continue;
            }
            bool ok = _getStateEx(i, &s) == ErrorSuccess;
            _connected[i] = ok;
            slots[i] = new XInputSlot(ok, ok && (s.wButtons & GuideButton) != 0);
        }
        return slots;
    }

    /// <summary>A short rumble on one controller ("button recognised"). Runs in the background; harmless when the
    /// controller has gone.</summary>
    public void Rumble(int slot, TimeSpan duration)
    {
        if (_setState == null || slot is < 0 or > 3)
        {
            return;
        }
        var on = new XINPUT_VIBRATION { wLeftMotorSpeed = 0x6000, wRightMotorSpeed = 0x9000 };
        _ = _setState((uint)slot, &on);
        uint which = (uint)slot;
        _ = Task.Delay(duration).ContinueWith(_ => Stop(which), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private void Stop(uint slot)
    {
        var off = new XINPUT_VIBRATION();
        _ = _setState(slot, &off);
    }

    /// <summary>D-pad / left stick / A / B on any connected controller (for moving around the app's windows).</summary>
    public NavButtons ReadNav()
    {
        if (_getState == null)
        {
            return NavButtons.None;
        }
        NavButtons n = NavButtons.None;
        XINPUT_STATE s;
        for (uint i = 0; i < 4; i++)
        {
            if (_connected[i] && _getState(i, &s) == ErrorSuccess)
            {
                n |= XInputNav.From(s.wButtons, s.sThumbLX, s.sThumbLY);
            }
        }
        return n;
    }
}
