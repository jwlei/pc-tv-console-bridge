using System.Text;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.Core.Launchers;

/// <summary>The console home's name as the user sees it (null = none set up).</summary>
public static class ConsoleHomeNames
{
    public static string? Of(LauncherSettings launcher)
    {
        ArgumentNullException.ThrowIfNull(launcher);
        return launcher.Kind switch
        {
            LauncherKind.Playnite => "Playnite",
            LauncherKind.SteamBigPicture => "Steam Big Picture",
            LauncherKind.Custom => CustomHomeRules.DisplayName(launcher.Custom),
            _ => null,
        };
    }
}

/// <summary>Window rules every console home shares.</summary>
public static class HomeWindowRules
{
    /// <summary>The home's main window when it is open (not minimised) on another screen than the TV, else null.
    /// Windows the user moved by hand are skipped; one of its windows on the TV means all is well.</summary>
    public static WindowInfo? MainWindowOffTv(IReadOnlyList<WindowInfo> all, ScreenLayout layout, Func<WindowInfo, bool> isMain)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(isMain);
        if (layout.Tv is null)
        {
            return null;
        }
        List<WindowInfo> mains = [.. all.Where(w => isMain(w) && !w.IsMinimized)];
        return mains.Any(w => layout.IsTv(w.ScreenId)) ? null : mains.FirstOrDefault();
    }
}

/// <summary>
/// Steam Big Picture. Steam's windows belong to steamwebhelper.exe (class SDL_app); the desktop client's main window
/// is titled "Steam", Big Picture's "Steam Big Picture Mode". It is started and closed through Steam's own links, which
/// a running Steam picks up (Steam stays in the tray). Steam's in-game overlay is drawn inside the game, so there is no
/// separate overlay window, and Big Picture's menus are part of its own window (no satellite windows).
/// </summary>
public static class SteamBigPictureRules
{
    public const string WebHelperExe = "steamwebhelper.exe";
    public const string WindowClass = "SDL_app";
    public const string TitleMarker = "Big Picture";
    public const string OpenLink = "steam://open/bigpicture";
    public const string CloseLink = "steam://close/bigpicture";

    public static bool IsMain(WindowInfo w)
    {
        ArgumentNullException.ThrowIfNull(w);
        return w.ExeName == WebHelperExe && w.ClassName == WindowClass && w.IsMainWindow
               && w.Title.Contains(TitleMarker, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Steam writes its path with forward slashes ("c:/program files (x86)/steam/steam.exe"). Null when the
    /// value isn't a usable path to steam.exe.</summary>
    public static string? NormalizeSteamExe(string? registryValue)
    {
        if (string.IsNullOrWhiteSpace(registryValue))
        {
            return null;
        }
        string path = registryValue.Trim().Replace('/', '\\');
        return SettingsValidator.IsExePath(path) ? path : null;
    }
}

/// <summary>
/// Any other full-screen launcher (LaunchBox Big Box, ES-DE, Pegasus, …), described by its program and, optionally,
/// a part of its main window's title.
/// </summary>
public static class CustomHomeRules
{
    public static string DisplayName(CustomLauncherSettings s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s.Name.Trim().Length > 0 ? s.Name.Trim()
            : s.ExePath.Length > 0 ? Path.GetFileNameWithoutExtension(s.ExePath)
            : "your launcher";
    }

    public static bool Belongs(WindowInfo w, CustomLauncherSettings s)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(s);
        return s.ExePath.Length > 0 && w.ExeName == WindowInfo.ExeNameOf(s.ExePath);
    }

    /// <summary>Its main window: a normal window of the program with the title part (or, without one, at least
    /// 400×300).</summary>
    public static bool IsMain(WindowInfo w, CustomLauncherSettings s)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(s);
        if (!Belongs(w, s) || !w.IsMainWindow)
        {
            return false;
        }
        string title = s.MainWindowTitle.Trim();
        return title.Length > 0
            ? w.Title.Contains(title, StringComparison.OrdinalIgnoreCase)
            : w.Bounds.Width >= 400 && w.Bounds.Height >= 300;
    }

    /// <summary>Its other windows (dialogs, menus) belong on the TV while it is on the TV: its main window is there,
    /// or (no main window visible) a game runs on the TV.</summary>
    public static IReadOnlyList<WindowInfo> SatelliteWindows(IReadOnlyList<WindowInfo> all, ScreenLayout layout, bool gameOnTv,
        CustomLauncherSettings s)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(s);
        if (layout.Tv is null)
        {
            return [];
        }
        WindowInfo? main = all.FirstOrDefault(w => IsMain(w, s) && !w.IsMinimized);
        if (main is null ? !gameOnTv : !layout.IsTv(main.ScreenId))
        {
            return [];
        }
        return [.. all.Where(w => Belongs(w, s) && !IsMain(w, s) && w.IsVisible && !w.IsMinimized
                                  && w.Bounds.Width >= 200 && w.Bounds.Height >= 150)];
    }
}

/// <summary>Splits and joins a program's arguments as typed in one line: spaces separate, double quotes group.</summary>
public static class ArgumentLine
{
    public static IReadOnlyList<string> Split(string? line)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(line))
        {
            return result;
        }
        var current = new StringBuilder();
        bool quoted = false, any = false;
        foreach (char c in line)
        {
            if (c == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any)
                {
                    result.Add(current.ToString());
                    current.Clear();
                    any = false;
                }
            }
            else
            {
                current.Append(c);
                any = true;
            }
        }
        if (any)
        {
            result.Add(current.ToString());
        }
        return result;
    }

    public static string Join(IEnumerable<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return string.Join(' ', arguments.Select(a => a.Length == 0 || a.Any(char.IsWhiteSpace) ? $"\"{a}\"" : a));
    }
}
