using Microsoft.Win32;
using PcTvConsoleBridge.Core.Games;

namespace PcTvConsoleBridge.Platform.Games;

/// <summary>Finds game folders on this PC: Steam libraries, Epic, GOG, Ubisoft, Xbox (X:\XboxGames). Read-only.</summary>
public static class GameFolderFinder
{
    public static IReadOnlyList<string> Find()
    {
        var found = new List<string>();
        found.AddRange(Steam());
        found.AddRange(Epic());
        found.AddRange(RegistryFolders(@"SOFTWARE\WOW6432Node\GOG.com\Games", "path"));
        found.AddRange(RegistryFolders(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs", "InstallDir"));
        foreach (DriveInfo d in SafeDrives())
        {
            string xbox = Path.Combine(d.RootDirectory.FullName, "XboxGames");
            if (Directory.Exists(xbox))
            {
                found.Add(xbox);
            }
        }
        return [.. found.Select(GameCatalog.NormalizeRoot).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static IEnumerable<string> Steam()
    {
        string? steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        steam ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        string vdf = Path.Combine(steam.Replace('/', '\\'), "steamapps", "libraryfolders.vdf");
        string? text = ReadSmallFile(vdf);
        return text is null ? [] : GameRootParsers.SteamLibraries(text);
    }

    private static IEnumerable<string> Epic()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir))
        {
            yield break;
        }
        foreach (string file in Directory.EnumerateFiles(dir, "*.item"))
        {
            string? text = ReadSmallFile(file);
            if (text is not null && GameRootParsers.EpicInstallLocation(text) is string loc)
            {
                yield return loc;
            }
        }
    }

    private static IEnumerable<string> RegistryFolders(string keyPath, string valueName)
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(keyPath);
        if (key is null)
        {
            yield break;
        }
        foreach (string sub in key.GetSubKeyNames())
        {
            using RegistryKey? game = key.OpenSubKey(sub);
            if (game?.GetValue(valueName) is string path && path.Length > 0)
            {
                yield return path;
            }
        }
    }

    private static IEnumerable<DriveInfo> SafeDrives()
    {
        foreach (DriveInfo d in DriveInfo.GetDrives())
        {
            bool ok;
            try
            {
                ok = d.DriveType == DriveType.Fixed && d.IsReady;
            }
            catch (IOException)
            {
                ok = false;
            }
            if (ok)
            {
                yield return d;
            }
        }
    }

    private static string? ReadSmallFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length < 1024 * 1024 ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
