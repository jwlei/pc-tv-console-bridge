namespace PcTvConsoleBridge.Core.Input;

/// <summary>
/// The PS button in the input reports of Sony controllers (DualShock 4, DualSense, DualSense Edge), over USB and
/// Bluetooth. Only that one bit is read.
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
