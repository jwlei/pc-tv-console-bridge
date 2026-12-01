namespace PcTvConsoleBridge.Core.Geometry;

public static class HardwareIds
{
    /// <summary>
    /// "MONITOR\XYZ5678\{4d36e96e-…}\0003" → "XYZ5678" (manufacturer code + product code; the same on every PC and
    /// stable across reboots and display changes). Null when the text isn't a monitor device ID.
    /// </summary>
    public static string? FromMonitorDeviceId(string? deviceId)
    {
        if (string.IsNullOrEmpty(deviceId) || !deviceId.StartsWith(@"MONITOR\", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        int start = @"MONITOR\".Length;
        int end = deviceId.IndexOf('\\', start);
        string id = end < 0 ? deviceId[start..] : deviceId[start..end];
        return id.Length == 0 ? null : id;
    }
}
