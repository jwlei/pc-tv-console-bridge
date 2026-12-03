namespace PcTvConsoleBridge.Core.Input;

/// <summary>
/// The Home button, D-pad, A and B in the input reports of the Nintendo Switch Pro Controller (and controllers that
/// present themselves as one, such as 8BitDo pads in Switch mode). Read only, never written to: over Bluetooth the
/// controller sends its basic report (0x3F) by itself; the full report (0x30) appears when another program such as
/// Steam has switched it on. Over USB the controller sends nothing until a program sets it up, so it is only read
/// while one (Steam) does.
/// </summary>
public static class NintendoReports
{
    public const ushort NintendoVendorId = 0x057E;

    public static readonly IReadOnlyDictionary<ushort, string> Models = new Dictionary<ushort, string>
    {
        [0x2009] = "Switch Pro Controller",
    };

    public static bool IsSupported(ushort vendorId, ushort productId) => vendorId == NintendoVendorId && Models.ContainsKey(productId);

    /// <summary>Is Home held in this report? Null when the report isn't one of the known kinds.</summary>
    public static bool? IsHomeDown(ReadOnlySpan<byte> report) => report switch
    {
        [0x3F, _, var b2, ..] => (b2 & 0x10) != 0,                   // basic: byte 2 = − + L3 R3 Home Capture
        [0x30 or 0x21 or 0x31, _, _, _, var shared, ..] => (shared & 0x10) != 0,   // full: byte 4 = shared buttons
        _ => null,
    };

    /// <summary>D-pad, A (confirm) and B (back), by Nintendo's layout: A is the right face button, B the bottom one.</summary>
    public static NavButtons Nav(ReadOnlySpan<byte> report)
    {
        switch (report)
        {
            case [0x3F, var b1, _, var hat, ..]:
            {
                NavButtons n = Hat(hat);
                if ((b1 & 0x02) != 0)
                {
                    n |= NavButtons.Confirm;   // A
                }
                if ((b1 & 0x01) != 0)
                {
                    n |= NavButtons.Back;      // B
                }
                return n;
            }
            case [0x30 or 0x21 or 0x31, _, _, var right, _, var left, ..]:
            {
                NavButtons n = NavButtons.None;
                if ((left & 0x02) != 0)
                {
                    n |= NavButtons.Up;
                }
                if ((left & 0x01) != 0)
                {
                    n |= NavButtons.Down;
                }
                if ((left & 0x08) != 0)
                {
                    n |= NavButtons.Left;
                }
                if ((left & 0x04) != 0)
                {
                    n |= NavButtons.Right;
                }
                if ((right & 0x08) != 0)
                {
                    n |= NavButtons.Confirm;   // A
                }
                if ((right & 0x04) != 0)
                {
                    n |= NavButtons.Back;      // B
                }
                return n;
            }
            default:
                return NavButtons.None;
        }
    }

    /// <summary>The basic report's D-pad: 0 = up, clockwise, 8 = none.</summary>
    private static NavButtons Hat(byte hat) => (hat & 0x0F) switch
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
}

/// <summary>
/// The controllers read directly as HID devices (PlayStation and Switch): which ones are supported, their names, and
/// their console button (PS / Home) and menu buttons in a report.
/// </summary>
public static class HidPadReports
{
    public static bool IsSupported(ushort vendorId, ushort productId) =>
        PlayStationReports.IsSupported(vendorId, productId) || NintendoReports.IsSupported(vendorId, productId);

    public static string Model(ushort vendorId, ushort productId) =>
        vendorId == NintendoReports.NintendoVendorId
            ? NintendoReports.Models.TryGetValue(productId, out string? n) ? n : "Switch controller"
            : PlayStationReports.Models.TryGetValue(productId, out string? p) ? p : "PlayStation controller";

    /// <summary>Is the console button (PS / Home) held? Null when the report isn't one of the known kinds.</summary>
    public static bool? IsConsoleButtonDown(ushort vendorId, ushort productId, ReadOnlySpan<byte> report) =>
        vendorId == NintendoReports.NintendoVendorId ? NintendoReports.IsHomeDown(report) : PlayStationReports.IsPsButtonDown(productId, report);

    public static NavButtons Nav(ushort vendorId, ushort productId, ReadOnlySpan<byte> report) =>
        vendorId == NintendoReports.NintendoVendorId ? NintendoReports.Nav(report) : PlayStationReports.Nav(productId, report);
}
