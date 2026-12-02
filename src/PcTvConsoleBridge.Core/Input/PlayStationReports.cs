namespace PcTvConsoleBridge.Core.Input;

/// <summary>The controller buttons used to move around the app's own windows.</summary>
[Flags]
public enum NavButtons
{
    None = 0,
    Up = 1,
    Down = 2,
    Left = 4,
    Right = 8,

    /// <summary>A on Xbox, ✕ on PlayStation.</summary>
    Confirm = 16,

    /// <summary>B on Xbox, ○ on PlayStation.</summary>
    Back = 32,
}

/// <summary>Xbox (XInput) buttons → <see cref="NavButtons"/>.</summary>
public static class XInputNav
{
    private const short StickDeadZone = 16000;

    public static NavButtons From(ushort buttons, short thumbX, short thumbY)
    {
        NavButtons n = NavButtons.None;
        if ((buttons & 0x0001) != 0 || thumbY > StickDeadZone)
        {
            n |= NavButtons.Up;
        }
        if ((buttons & 0x0002) != 0 || thumbY < -StickDeadZone)
        {
            n |= NavButtons.Down;
        }
        if ((buttons & 0x0004) != 0 || thumbX < -StickDeadZone)
        {
            n |= NavButtons.Left;
        }
        if ((buttons & 0x0008) != 0 || thumbX > StickDeadZone)
        {
            n |= NavButtons.Right;
        }
        if ((buttons & 0x1000) != 0)
        {
            n |= NavButtons.Confirm;
        }
        if ((buttons & 0x2000) != 0)
        {
            n |= NavButtons.Back;
        }
        return n;
    }
}

/// <summary>
/// The PS button, D-pad, ✕ and ○ in the input reports of Sony controllers (DualShock 4, DualSense, DualSense Edge),
/// over USB and Bluetooth. Nothing else is read.
/// </summary>
public static class PlayStationReports
{
    public const ushort SonyVendorId = 0x054C;

    public static readonly IReadOnlyDictionary<ushort, string> Models = new Dictionary<ushort, string>
    {
        [0x05C4] = "DualShock 4",
        [0x09CC] = "DualShock 4 (2nd gen)",
        [0x0BA0] = "DualShock 4 USB wireless adapter",
        [0x0CE6] = "DualSense",
        [0x0DF2] = "DualSense Edge",
    };

    public static bool IsSupported(ushort vendorId, ushort productId) => vendorId == SonyVendorId && Models.ContainsKey(productId);

    private static bool IsDualSense(ushort productId) => productId is 0x0CE6 or 0x0DF2;

    /// <summary>D-pad, ✕ and ○ in this report (the face buttons and D-pad share one byte, before the PS button's).</summary>
    public static NavButtons Nav(ushort productId, ReadOnlySpan<byte> report)
    {
        if (report.Length < 2)
        {
            return NavButtons.None;
        }
        int index = (report[0], IsDualSense(productId)) switch
        {
            (0x01, true) when report.Length >= 64 => 8,
            (0x01, true) => 5,
            (0x31, true) => 9,
            (0x01, false) => 5,
            (0x11, false) => 7,
            _ => -1,
        };
        if (index < 0 || index >= report.Length)
        {
            return NavButtons.None;
        }
        byte b = report[index];
        NavButtons n = (b & 0x0F) switch   // D-pad as a direction: 0 = up, clockwise, 8 = none
        {
            0 => NavButtons.Up,
            1 => NavButtons.Up | NavButtons.Right,
            2 => NavButtons.Right,
            3 => NavButtons.Down | NavButtons.Right,
            4 => NavButtons.Down,
            5 => NavButtons.Down | NavButtons.Left,
            6 => NavButtons.Left,
            7 => NavButtons.Up | NavButtons.Left,
            _ => NavButtons.None,
        };
        if ((b & 0x20) != 0)
        {
            n |= NavButtons.Confirm;   // ✕
        }
        if ((b & 0x40) != 0)
        {
            n |= NavButtons.Back;      // ○
        }
        return n;
    }

    /// <summary>Is the PS button held in this report? Null when the report isn't one of the known kinds.</summary>
    public static bool? IsPsButtonDown(ushort productId, ReadOnlySpan<byte> report)
    {
        if (report.Length < 2)
        {
            return null;
        }
        int index = (report[0], IsDualSense(productId)) switch
        {
            (0x01, true) when report.Length >= 64 => 10,    // DualSense USB: sticks, triggers, counter, 3 button bytes
            (0x01, true) => 7,                              // DualSense Bluetooth, basic report
            (0x31, true) => 11,                             // DualSense Bluetooth, full report (one byte later)
            (0x01, false) => 7,                             // DualShock 4 USB / Bluetooth basic report
            (0x11, false) => 9,                             // DualShock 4 Bluetooth, full report (two bytes later)
            _ => -1,
        };
        return index < 0 || index >= report.Length ? null : (report[index] & 0x01) != 0;
    }
}

/// <summary>
/// Turns held buttons into presses: a button counts once when pressed; directions held repeat (after 400 ms, every
/// 130 ms), like a keyboard key.
/// </summary>
public sealed class NavRepeater
{
    private static readonly TimeSpan FirstRepeat = TimeSpan.FromMilliseconds(400), Repeat = TimeSpan.FromMilliseconds(130);
    private const NavButtons Directions = NavButtons.Up | NavButtons.Down | NavButtons.Left | NavButtons.Right;
    private NavButtons _held;
    private TimeSpan _nextRepeat;

    public NavButtons Update(NavButtons now, TimeSpan time)
    {
        NavButtons pressed = now & ~_held;
        NavButtons heldDirections = now & _held & Directions;
        if (pressed != NavButtons.None)
        {
            _nextRepeat = time + FirstRepeat;
        }
        else if (heldDirections != NavButtons.None && time >= _nextRepeat)
        {
            pressed = heldDirections;
            _nextRepeat = time + Repeat;
        }
        _held = now;
        return pressed;
    }
}
