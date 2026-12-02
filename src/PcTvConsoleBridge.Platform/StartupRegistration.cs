using Microsoft.Win32;

namespace PcTvConsoleBridge.Platform;

/// <summary>"Start with Windows": a value under HKCU\…\Run for this user only (no admin, no scheduled task).</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "PlayBridge";
    private const string LegacyValueName = "PcTvConsoleBridge";   // before the rename

    /// <summary>A build output (…\bin\Debug|Release\…) is a developer copy: it never registers itself.</summary>
    public static bool IsDevelopmentCopy(string exePath) =>
        exePath.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase) ||
        exePath.Contains(@"\bin\Release\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Makes the Run entry match the setting. Returns what it did, for the log.</summary>
    public static string Sync(bool enabled, string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        if (IsDevelopmentCopy(exePath))
        {
            return "start with Windows: skipped (development copy)";
        }
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        string wanted = "\"" + exePath + "\"";
        string? current = key.GetValue(ValueName) as string;
        if (enabled && current != wanted)
        {
            key.SetValue(ValueName, wanted);
            return "start with Windows: on";
        }
        if (!enabled && current is not null)
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
            return "start with Windows: off";
        }
        return $"start with Windows: {(enabled ? "on" : "off")} (unchanged)";
    }

    /// <summary>Removes the Run entry whatever the setting (undo / uninstall). True when there was one.</summary>
    public static bool Remove()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        bool had = key?.GetValue(ValueName) is not null || key?.GetValue(LegacyValueName) is not null;
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
        key?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        return had;
    }
}
