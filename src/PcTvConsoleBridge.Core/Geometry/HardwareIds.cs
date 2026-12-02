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

    /// <summary>
    /// A monitor device path from Windows' display configuration, "\\?\DISPLAY#XYZ5678#5&amp;1a2b&amp;0&amp;UID4352#{guid}" →
    /// "XYZ5678" (the same ID as <see cref="FromMonitorDeviceId"/>). Null when it isn't one.
    /// </summary>
    public static string? FromMonitorDevicePath(string? path)
    {
        const string marker = "DISPLAY#";
        int at = path?.IndexOf(marker, StringComparison.OrdinalIgnoreCase) ?? -1;
        if (at < 0)
        {
            return null;
        }
        int start = at + marker.Length;
        int end = path!.IndexOf('#', start);
        string id = end < 0 ? path[start..] : path[start..end];
        return id.Length == 0 ? null : id;
    }
}
