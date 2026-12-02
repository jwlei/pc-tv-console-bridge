using System.Runtime.InteropServices;
using Microsoft.Win32;
using PcTvConsoleBridge.Core.Games;

namespace PcTvConsoleBridge.Platform.Games;

/// <summary>
/// Reads how a window handles screen scaling, and sets Windows' per-program compatibility flag for it — the same
/// value as Properties → Compatibility → "Change high DPI settings", for the current user only (no admin).
/// </summary>
public static partial class DpiCompat
{
    private const string LayersKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    public static DpiAwareness AwarenessOf(nint hwnd)
    {
        nint context = GetWindowDpiAwarenessContext(hwnd);
        return context == 0 ? DpiAwareness.Unknown : GetAwarenessFromDpiAwarenessContext(context) switch
        {
            0 => DpiAwareness.Unaware,
            1 => DpiAwareness.System,
            2 => DpiAwareness.PerMonitor,
            _ => DpiAwareness.Unknown,
        };
    }

    /// <summary>Adds the "full resolution" flag for the program. False when it was already set (or the user chose
    /// another scaling override).</summary>
    public static bool AddFullResolutionFlag(string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(LayersKey, writable: true);
        string? updated = FullResolution.WithFlag(key.GetValue(exePath) as string);
        if (updated is null)
        {
            return false;
        }
        key.SetValue(exePath, updated, RegistryValueKind.String);
        return true;
    }

    /// <summary>True when the program already has the "full resolution" flag (it applies from its next start).</summary>
    public static bool HasFullResolutionFlag(string exePath)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(LayersKey);
        return key?.GetValue(exePath) is string v && FullResolution.WithFlag(v) is null &&
               v.Contains(FullResolution.Flag, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Removes only that flag (other flags the user set stay).</summary>
    public static void RemoveFullResolutionFlag(string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(LayersKey, writable: true);
        if (key?.GetValue(exePath) is not string current)
        {
            return;
        }
        string updated = FullResolution.WithoutFlag(current);
        if (updated.Length == 0)
        {
            key.DeleteValue(exePath, throwOnMissingValue: false);
        }
        else if (updated != current)
        {
            key.SetValue(exePath, updated, RegistryValueKind.String);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowDpiAwarenessContext(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial int GetAwarenessFromDpiAwarenessContext(nint context);
}
