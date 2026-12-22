using System.Text.Json;
using System.Text.RegularExpressions;

namespace PcTvConsoleBridge.Core.Games;

/// <summary>
/// Which programs are games: everything inside a game folder (Steam/Epic/GOG libraries, emulator folders, folders the
/// user added), except helper programs such as crash reporters.
/// </summary>
public sealed class GameCatalog
{
    /// <summary>Helpers that live in game folders but are never moved.</summary>
    public static readonly IReadOnlyList<string> DefaultIgnoredExes =
    [
        "unitycrashhandler64.exe", "unitycrashhandler32.exe", "crashreportclient.exe", "crashpad_handler.exe",
    ];

    private readonly string[] _roots;
    private readonly HashSet<string> _ignoredExes;

    private readonly HashSet<string> _alsoGames;

    /// <summary>The catalog for the user's settings: found and own folders, games and launchers by name, desk programs.</summary>
    public static GameCatalog For(IEnumerable<string> foundFolders, Settings.GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(foundFolders);
        ArgumentNullException.ThrowIfNull(settings);
        return new GameCatalog(foundFolders.Concat(settings.ExtraFolders), settings.IgnoredExes, settings.GameExes.Concat(settings.LauncherExes));
    }

    /// <param name="alsoGames">Program file names that count as games wherever they are (chosen as "Game", and games' own
    /// launchers).</param>
    public GameCatalog(IEnumerable<string> roots, IEnumerable<string>? ignoredExes = null, IEnumerable<string>? alsoGames = null)
    {
        ArgumentNullException.ThrowIfNull(roots);
        _alsoGames = new HashSet<string>(alsoGames ?? [], StringComparer.OrdinalIgnoreCase);
        _roots = [.. roots.Select(NormalizeRoot).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
        _ignoredExes = new HashSet<string>(ignoredExes ?? DefaultIgnoredExes, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The game folders, each ending in a backslash.</summary>
    public IReadOnlyList<string> Roots => _roots;

    public bool IsGame(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath))
        {
            return false;
        }
        string path = exePath.Replace('/', '\\');
        string exe = Windows.WindowInfo.ExeNameOf(path);
        if (_ignoredExes.Contains(exe))
        {
            return false;
        }
        if (_alsoGames.Contains(exe))
        {
            return true;
        }
        foreach (string root in _roots)
        {
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Both programs belong to the same game: the same folder right below a game folder ("…\common\Kart\launcher.exe"
    /// and "…\common\Kart\bin\game.exe"), or one sits directly in a game folder that is itself one game's folder and
    /// the other below it (Epic: "Game\Launcher.exe" and "Game\Binaries\Win64\Game.exe").
    /// </summary>
    public bool SameGame(string exeA, string exeB)
    {
        if (Place(exeA) is not { } a || Place(exeB) is not { } b || !string.Equals(a.Root, b.Root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return a.Sub is null || b.Sub is null || string.Equals(a.Sub, b.Sub, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The game folder a program is in, and the first folder below it (null when it sits right in it).</summary>
    private (string Root, string? Sub)? Place(string exePath)
    {
        if (string.IsNullOrEmpty(exePath))
        {
            return null;
        }
        string path = exePath.Replace('/', '\\');
        foreach (string root in _roots)
        {
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                string rest = path[root.Length..];
                int slash = rest.IndexOf('\\', StringComparison.Ordinal);
                return (root, slash < 0 ? null : rest[..slash]);
            }
        }
        return null;
    }

    /// <summary>"D:/Games" → "D:\Games\". Null for blank input or a bare drive/root (would match everything).</summary>
    public static string? NormalizeRoot(string? root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return null;
        }
        string p = root.Trim().Replace('/', '\\');
        while (p.Contains(@"\\", StringComparison.Ordinal) && !p.StartsWith(@"\\", StringComparison.Ordinal))
        {
            p = p.Replace(@"\\", @"\", StringComparison.Ordinal);
        }
        if (!p.EndsWith('\\'))
        {
            p += '\\';
        }
        // A whole drive (C:\) or the root of a share is never a game folder.
        if (p.Length <= 3 || p == @"\")
        {
            return null;
        }
        return p;
    }
}

/// <summary>Reads game folders out of launcher files (pure text in, folders out; the caller reads the files).</summary>
public static partial class GameRootParsers
{
    /// <summary>Steam's steamapps\libraryfolders.vdf → each library's steamapps\common folder.</summary>
    public static IReadOnlyList<string> SteamLibraries(string libraryFoldersVdf)
    {
        ArgumentNullException.ThrowIfNull(libraryFoldersVdf);
        var result = new List<string>();
        foreach (Match m in VdfPath().Matches(libraryFoldersVdf))
        {
            string path = m.Groups[1].Value.Replace(@"\\", @"\", StringComparison.Ordinal);
            result.Add(path.TrimEnd('\\') + @"\steamapps\common");
        }
        return result;
    }

    /// <summary>An Epic Games Launcher manifest (*.item, JSON) → its InstallLocation, or null.</summary>
    public static string? EpicInstallLocation(string manifestJson)
    {
        ArgumentNullException.ThrowIfNull(manifestJson);
        try
        {
            using var doc = JsonDocument.Parse(manifestJson);
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                   doc.RootElement.TryGetProperty("InstallLocation", out JsonElement loc) &&
                   loc.ValueKind == JsonValueKind.String &&
                   !string.IsNullOrWhiteSpace(loc.GetString())
                ? loc.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VdfPath();
}
