using System.Net;
using System.Text.RegularExpressions;

namespace PcTvConsoleBridge.Core.Settings;

/// <summary>How the app finds out whether the TV is showing the PC.</summary>
public enum TvDetection
{
    /// <summary>Ping (on/off) + ADB over the network (which input). Android/Google TV.</summary>
    AndroidTvAdb,

    /// <summary>TV answers ping = TV mode on. For TVs without ADB.</summary>
    PingOnly,

    /// <summary>Only the hotkey, tray menu and Xbox button.</summary>
    Manual,

    /// <summary>Roku TV: its local control API (ECP) says which input is in front.</summary>
    Roku,

    /// <summary>LG webOS TV: its local control connection says which input is in front (experimental).</summary>
    LgWebOs,

    /// <summary>HDMI-CEC through a Pulse-Eight USB adapter and libCEC's cec-client: TV on = showing the PC (experimental).</summary>
    Cec,
}

public enum LauncherKind
{
    None,
    Playnite,
    SteamBigPicture,
    Custom,
}

public enum AudioBackend
{
    /// <summary>Windows' own per-app sound setting (no extra tool).</summary>
    Native,

    /// <summary>NirSoft svcl.exe, if the user installed it.</summary>
    Svcl,
}

/// <summary>Everything the user can set. Stored as %APPDATA%\PcTvConsoleBridge\settings.json.</summary>
public sealed record AppSettings
{
    public int Version { get; init; } = SettingsMigrations.Current;
    public TvSettings Tv { get; init; } = new();
    public DeskSettings Desk { get; init; } = new();
    public SoundSettings Sound { get; init; } = new();
    public GameSettings Games { get; init; } = new();
    public LauncherSettings Launcher { get; init; } = new();
    public ControllerSettings Controller { get; init; } = new();
    public GeneralSettings General { get; init; } = new();
    public AppearanceSettings Appearance { get; init; } = new();

    /// <summary>What happens on each trigger (TV switches, Xbox button…).</summary>
    public ActionSettings Actions { get; init; } = new();
}

public sealed record TvSettings
{
    /// <summary>Hardware ID of the TV screen, e.g. "ABC1234". Empty = not set up yet.</summary>
    public string ScreenId { get; init; } = "";
    public TvDetection Detection { get; init; } = TvDetection.Manual;

    /// <summary>TV host name or IP address (ping + ADB).</summary>
    public string Host { get; init; } = "";

    /// <summary>Used when <see cref="Host"/> is a name that doesn't resolve.</summary>
    public string FallbackIp { get; init; } = "";

    public string AdbPath { get; init; } = "";
    public int AdbPort { get; init; } = 5555;

    /// <summary>The TV's own ID for its PC input (learned with the "Learn PC input" wizard).</summary>
    public string PcInputId { get; init; } = "";

    /// <summary>Android "secure" setting in which the TV reports its current input (TCL:
    /// tcl_sys_tv_input_current_device_id). Empty = only check that the input viewer is in front (any input).</summary>
    public string AdbInputSetting { get; init; } = "";

    /// <summary>The TV's input viewer app (e.g. "com.vendor.tv/.InputActivity"), learned when the built-in list doesn't
    /// know it. Only used to read the TV's answer, never sent to the TV.</summary>
    public string AdbViewerActivity { get; init; } = "";

    public int OffDelaySeconds { get; init; } = 10;

    /// <summary>Android TV: the TV's own ID of the PC's HDMI input (e.g. "com.vendor.tvinput/.PassThroughService/HW15"),
    /// used to switch the TV to the PC. Found by "Find" on the Behaviour page.</summary>
    public string AdbSwitchInputId { get; init; } = "";

    /// <summary>The TV's network (MAC) address for Wake-on-LAN, e.g. "AA:BB:CC:DD:EE:FF". Empty = no Wake-on-LAN.</summary>
    public string MacAddress { get; init; } = "";

    /// <summary>libCEC's cec-client.exe (HDMI-CEC detection).</summary>
    public string CecClientPath { get; init; } = "";

    /// <summary>LG webOS: the key the TV gave when it allowed the app (keep it private: it lets a program control the TV).</summary>
    public string LgClientKey { get; init; } = "";

    /// <summary>LG webOS: the fingerprint (SHA-256) of the TV's own certificate, saved at pairing; only that TV is trusted.</summary>
    public string LgCertificate { get; init; } = "";

    /// <summary>Stop adb's background service when the app exits (it otherwise keeps running; other Android tools
    /// such as Android Studio start it again when they need it).</summary>
    public bool StopAdbOnExit { get; init; } = true;

    /// <summary>While TV mode is on, the TV is Windows' main display (games that always open there start on the TV).</summary>
    public bool TvMainDisplay { get; init; }

    /// <summary>While TV mode is on, the desk screens are off (they come back when it turns off).</summary>
    public bool DeskScreensOff { get; init; }

    /// <summary>While TV mode is on, HDR is on on the TV (turned back off afterwards).</summary>
    public bool HdrInTvMode { get; init; }

    /// <summary>While TV mode is off, the TV is taken out of Windows' screen layout (not saved in Windows), so windows
    /// can't be dragged onto it (they would jump to its scaling) and the mouse can't get lost on it. It comes back when
    /// TV mode turns on, on Settings' TV and Sound pages and in the setup, and when the app pauses or exits.</summary>
    public bool DisconnectOutsideTvMode { get; init; }
}

public sealed record DeskSettings
{
    /// <summary>Hardware ID of the desk screen windows go back to. Empty = Windows' main display.</summary>
    public string MainScreenId { get; init; } = "";
}

public sealed record SoundSettings
{
    public bool FollowWindows { get; init; } = true;
    public AudioBackend Backend { get; init; } = AudioBackend.Native;

    /// <summary>Windows endpoint ID of the TV's sound device, e.g. {0.0.0.00000000}.{guid}.</summary>
    public string TvDeviceId { get; init; } = "";

    /// <summary>Desk sound device. Empty = whatever Windows' default is.</summary>
    public string DeskDeviceId { get; init; } = "";

    public string SvclPath { get; init; } = "";
    public IReadOnlyList<string> IgnoredExes { get; init; } = [.. Sound.SoundPlanner.DefaultIgnoredExes];

    /// <summary>Programs (browsers) that only move their sound on new sound: when it stayed behind after a move, the
    /// tab in front is reloaded (F5), or the user is told to.</summary>
    public IReadOnlyList<string> ReloadOnSwitchExes { get; init; } = [.. Sound.Browsers.Known];

    /// <summary>Reload the tab by itself (only when the sound really stayed behind and the browser is in front).
    /// Off = only tell the user.</summary>
    public bool ReloadBrowserTabs { get; init; } = true;
}

public sealed record GameSettings
{
    /// <summary>Find Steam, Epic, GOG, Ubisoft and Xbox game folders automatically.</summary>
    public bool AutoDetect { get; init; } = true;
    public IReadOnlyList<string> ExtraFolders { get; init; } = [];
    public IReadOnlyList<string> IgnoredExes { get; init; } = [.. Games.GameCatalog.DefaultIgnoredExes];

    /// <summary>Programs that are games wherever they are (file names), next to everything in the game folders.</summary>
    public IReadOnlyList<string> GameExes { get; init; } = [];

    /// <summary>Games' own launchers (program file names): treated as games, and closed when they come back after
    /// their game closed, so you land in the console home (<see cref="Games.GameLaunchers"/>).</summary>
    public IReadOnlyList<string> LauncherExes { get; init; } = [];

    /// <summary>Programs never given the full-resolution setting (file names).</summary>
    public IReadOnlyList<string> NoFullResolutionExes { get; init; } = [];

    /// <summary>Games for which the TV becomes Windows' main display while they run (file names), for games that always
    /// open on the main display. Only in TV mode, and only when the TV isn't the main display for all of TV mode anyway.</summary>
    public IReadOnlyList<string> TvMainExes { get; init; } = [];

    /// <summary>Games that would see a scaled-down TV (e.g. 1280×720 on a 4K TV at 300 %) can get Windows' "high DPI
    /// scaling: Application" setting, so they use the TV's full resolution (from their next start). It also applies
    /// at the desk, where their text may get smaller.</summary>
    public FullResolutionMode FullResolution { get; init; } = FullResolutionMode.Ask;
}

public enum FullResolutionMode
{
    /// <summary>Never change a game's scaling setting.</summary>
    Off,

    /// <summary>Ask once per game.</summary>
    Ask,

    /// <summary>Change it without asking.</summary>
    Automatic,
}

public sealed record LauncherSettings
{
    public LauncherKind Kind { get; init; } = LauncherKind.None;

    /// <summary>Loading screen on the TV while the console home starts.</summary>
    public bool LoadingScreenOnStart { get; init; } = true;

    /// <summary>Loading screen on the TV between quitting a game and the console home being back in front.</summary>
    public bool LoadingScreenOnReturn { get; init; } = true;

    /// <summary>Loading screen texts; empty = the defaults (<see cref="LoadingScreenText"/>). "{home}" = the console
    /// home's name.</summary>
    public string StartTitle { get; init; } = "";
    public string StartText { get; init; } = "";
    public string ReturnTitle { get; init; } = "";
    public string ReturnText { get; init; } = "";

    public PlayniteSettings Playnite { get; init; } = new();
    public SteamSettings Steam { get; init; } = new();
    public CustomLauncherSettings Custom { get; init; } = new();
}

public sealed record PlayniteSettings
{
    /// <summary>Playnite's folder. Empty = %LOCALAPPDATA%\Playnite.</summary>
    public string InstallFolder { get; init; } = "";

    /// <summary>Filter preset Fullscreen mode always opens on. Empty = leave Playnite's choice.</summary>
    public string StartFilterPresetId { get; init; } = "";

    /// <summary>With a start preset: also reset the remembered filter to "installed games, by name".</summary>
    public bool StartFilterInstalledOnly { get; init; }
}

public sealed record SteamSettings
{
    /// <summary>steam.exe. Empty = where Steam's own setup put it (found in the registry).</summary>
    public string ExePath { get; init; } = "";
}

public sealed record CustomLauncherSettings
{
    /// <summary>Shown in menus and notifications. Empty = the program's name.</summary>
    public string Name { get; init; } = "";

    public string ExePath { get; init; } = "";
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Window title that marks its main window (empty = any window of the program).</summary>
    public string MainWindowTitle { get; init; } = "";

    /// <summary>Close its windows when the TV leaves the PC (otherwise it is left running).</summary>
    public bool CloseWhenTvLeaves { get; init; } = true;
}

public sealed record ControllerSettings
{
    /// <summary>Tell the game on the TV it is still active when you click at the desk.</summary>
    public bool KeepTvGameActive { get; init; } = true;

    /// <summary>The PS button of PlayStation controllers (DualShock 4, DualSense) and the Home button of the Switch Pro
    /// Controller work like the Xbox button. (The name is from before Switch controllers were read.)</summary>
    public bool PlayStationButton { get; init; } = true;

    /// <summary>Every controller's Xbox / PS / Home button counts. Off = only player 1's
    /// (<see cref="Input.GuideSources"/>), so a second player can't switch the TV by accident.</summary>
    public bool AnyControllerButton { get; init; }

    /// <summary>A short rumble when the Xbox button press did something (Xbox-style controllers only).</summary>
    public bool RumbleOnButton { get; init; } = true;
}

public sealed record GeneralSettings
{
    public bool StartWithWindows { get; init; } = true;
    // Keys every keyboard layout has (the "<>" key exists only on European keyboards).
    public string ToggleTvModeHotkey { get; init; } = "Ctrl+Alt+Shift+T";
    public string MoveWindowHotkey { get; init; } = "Ctrl+Alt+Shift+M";
    public string MouseLockHotkey { get; init; } = "Alt+Shift+Z";
    public bool ShowNotifications { get; init; } = true;

    /// <summary>Once a day, ask GitHub whether a newer version exists (off unless the user turns it on).</summary>
    public bool CheckForUpdates { get; init; }

    /// <summary>Language of the app's text ("de", "fr"…); empty = Windows' language when a translation exists, else English.</summary>
    public string Language { get; init; } = "";
}

/// <summary>Checks settings before they are used or saved. Messages are shown next to the field.</summary>
public static partial class SettingsValidator
{
    public static IReadOnlyList<string> Validate(AppSettings s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var errors = new List<string>();

        if (s.Tv.Detection is not (TvDetection.Manual or TvDetection.Cec) && !IsValidHost(s.Tv.Host) && !IsValidIp(s.Tv.FallbackIp))
        {
            errors.Add("TV: enter the TV's host name or IP address.");
        }
        if (s.Tv.Host.Length > 0 && !IsValidHost(s.Tv.Host))
        {
            errors.Add("TV: the host name can only contain letters, digits, '-' and '.'.");
        }
        if (s.Tv.FallbackIp.Length > 0 && !IsValidIp(s.Tv.FallbackIp))
        {
            errors.Add("TV: the fallback address must be an IP address such as 192.168.1.50.");
        }
        if (s.Tv.Detection == TvDetection.AndroidTvAdb)
        {
            if (!IsExePath(s.Tv.AdbPath))
            {
                errors.Add("TV: choose adb.exe (Android platform-tools).");
            }
            if (s.Tv.AdbInputSetting.Length > 0)
            {
                if (!Tv.AdbTvOutput.IsSafeSettingName(s.Tv.AdbInputSetting))
                {
                    errors.Add("TV: the input setting name can only contain letters, digits, '_' and '.'.");
                }
                if (s.Tv.PcInputId.Length == 0)
                {
                    errors.Add("TV: use \"Learn PC input\" so the app knows which input is the PC.");
                }
            }
            if (s.Tv.AdbViewerActivity.Length > 200 || s.Tv.AdbViewerActivity.IndexOfAny(['\r', '\n', '"']) >= 0)
            {
                errors.Add("TV: the input viewer name isn't valid; use \"Learn PC input\" again.");
            }
            if (s.Tv.PcInputId.Length > 0 && !SafeToken().IsMatch(s.Tv.PcInputId))
            {
                errors.Add("TV: the PC input ID can only contain letters, digits, '_', '-', '.' and ':'.");
            }
        }
        if (s.Tv.AdbPort is < 1 or > 65535)
        {
            errors.Add("TV: the ADB port must be between 1 and 65535.");
        }
        if (s.Tv.OffDelaySeconds is < 0 or > 600)
        {
            errors.Add("TV: the off delay must be between 0 and 600 seconds.");
        }
        if (s.Sound.Backend == AudioBackend.Svcl && !IsExePath(s.Sound.SvclPath))
        {
            errors.Add("Sound: choose svcl.exe, or use Windows' own sound setting.");
        }
        if (s.Launcher.Playnite.StartFilterPresetId.Length > 0 && !Guid.TryParse(s.Launcher.Playnite.StartFilterPresetId, out _))
        {
            errors.Add("Launcher: the Playnite start preset must be a preset ID (a GUID).");
        }
        if (s.Launcher.Playnite.InstallFolder.Length > 0 && !Path.IsPathFullyQualified(s.Launcher.Playnite.InstallFolder))
        {
            errors.Add("Launcher: the Playnite folder must be a full path.");
        }
        if (IsNetworkPath(s.Launcher.Playnite.InstallFolder))
        {
            errors.Add("Launcher: Playnite must be on this PC, not in a network folder.");
        }
        if (s.Launcher.Kind == LauncherKind.Custom && !IsExePath(s.Launcher.Custom.ExePath))
        {
            errors.Add("Launcher: choose the program to start.");
        }
        if (s.Launcher.Custom.Arguments.Any(a => a.Contains('\0', StringComparison.Ordinal) || a.Length > 1000))
        {
            errors.Add("Launcher: an argument of the program is too long or has an invalid character.");
        }
        if (s.Launcher.Custom.Name.Length > 60 || s.Launcher.Custom.MainWindowTitle.Length > 200)
        {
            errors.Add("Launcher: the name or window title is too long.");
        }
        foreach (string text in new[] { s.Launcher.StartTitle, s.Launcher.StartText, s.Launcher.ReturnTitle, s.Launcher.ReturnText })
        {
            if (!LoadingScreenText.IsValid(text))
            {
                errors.Add($"Launcher: loading screen texts can be at most {LoadingScreenText.MaxLength} characters, on one line.");
                break;
            }
        }
        if (s.Launcher.Steam.ExePath.Length > 0 && !IsExePath(s.Launcher.Steam.ExePath))
        {
            errors.Add("Launcher: choose steam.exe, or leave it empty to find it automatically.");
        }
        foreach (string color in new[] { s.Appearance.Accent, s.Appearance.OnColor, s.Appearance.OffColor })
        {
            if (!ThemePalette.IsKnown(color))
            {
                errors.Add($"Appearance: \"{color}\" isn't one of the theme colors.");
            }
        }
        foreach (TriggerInfo t in TriggerInfo.All)
        {
            if (!TriggerChoices.IsValid(t.Trigger, s.Actions.For(t.Trigger)))
            {
                errors.Add($"Actions: \"{t.Title}\" has a choice that doesn't fit it.");
            }
        }
        if (s.Tv.Detection == TvDetection.Cec && !IsExePath(s.Tv.CecClientPath))
        {
            errors.Add("TV: choose cec-client.exe (libCEC) for HDMI-CEC detection.");
        }
        if (s.Tv.MacAddress.Length > 0 && Tv.MacAddress.Parse(s.Tv.MacAddress) is null)
        {
            errors.Add("Behaviour: the network (MAC) address must look like AA:BB:CC:DD:EE:FF.");
        }
        if (s.Tv.AdbSwitchInputId.Length > 0 && !Tv.AndroidTvInputs.IsSafeInputId(s.Tv.AdbSwitchInputId))
        {
            errors.Add("Behaviour: the PC input to switch to isn't a TV input ID.");
        }
        if (s.Tv.Detection is TvDetection.Roku or TvDetection.LgWebOs && s.Tv.PcInputId.Length > 0 && !Tv.RokuEcp.IsSafeAppId(s.Tv.PcInputId))
        {
            errors.Add("TV: the PC input must be an input name such as tvinput.hdmi1 or com.webos.app.hdmi1.");
        }
        if (s.Tv.DeskScreensOff && s.Tv.Detection == TvDetection.Manual)
        {
            errors.Add("Behaviour: turning the desk screens off needs automatic detection, so they come back when the TV leaves the PC.");
        }
        if (s.Tv.DisconnectOutsideTvMode && s.Tv.Detection == TvDetection.Manual)
        {
            errors.Add("Behaviour: disconnecting the TV needs automatic detection, so it comes back when the TV shows the PC.");
        }
        if (!Enum.IsDefined(s.Games.FullResolution))
        {
            errors.Add("Behaviour: unknown full-resolution choice.");
        }
        if (!Enum.IsDefined(s.Appearance.NotificationSize))
        {
            errors.Add("Appearance: unknown notification size.");
        }
        if (!Enum.IsDefined(s.Appearance.NotificationPosition))
        {
            errors.Add("Appearance: unknown notification position.");
        }
        if (!TrayIcons.IsKnown(s.Appearance.TrayIcon))
        {
            errors.Add($"Appearance: \"{s.Appearance.TrayIcon}\" isn't one of the tray icons.");
        }
        foreach ((string name, string text) in new[]
                 {
                     ("TV mode", s.General.ToggleTvModeHotkey), ("Move window", s.General.MoveWindowHotkey),
                     ("Mouse lock", s.General.MouseLockHotkey),
                 })
        {
            if (text.Length > 0 && Input.Hotkey.Parse(text) is null)
            {
                errors.Add($"Hotkeys: \"{text}\" ({name}) isn't a valid hotkey, e.g. Alt+Shift+T.");
            }
        }
        foreach (string exe in s.Games.GameExes.Concat(s.Games.IgnoredExes).Concat(s.Games.LauncherExes).Concat(s.Games.NoFullResolutionExes).Concat(s.Games.TvMainExes))
        {
            if (!IsExeFileName(exe))
            {
                errors.Add($"Games: \"{exe}\" isn't a program file name such as game.exe.");
            }
        }
        foreach (string exe in s.Games.LauncherExes.Intersect(s.Games.IgnoredExes, StringComparer.OrdinalIgnoreCase))
        {
            errors.Add($"Games: \"{exe}\" can't be both ignored and a game launcher.");
        }
        foreach (string exe in s.Games.GameExes.Intersect(s.Games.IgnoredExes, StringComparer.OrdinalIgnoreCase))
        {
            errors.Add($"Games: \"{exe}\" can't be both a game and a desk program.");
        }
        foreach (string folder in s.Games.ExtraFolders)
        {
            if (Games.GameCatalog.NormalizeRoot(folder) is null)
            {
                errors.Add($"Games: \"{folder}\" can't be a game folder (a whole drive or empty).");
            }
        }
        return errors;
    }

    /// <summary>A program's file name only (no folder), e.g. game.exe.</summary>
    public static bool IsExeFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 260 && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>A DNS name or an IP address; nothing a command line could misread.</summary>
    public static bool IsValidHost(string? host) =>
        !string.IsNullOrEmpty(host) && host.Length <= 253 && (IsValidIp(host) || HostName().IsMatch(host));

    public static bool IsValidIp(string? ip) =>
        !string.IsNullOrEmpty(ip) && IPAddress.TryParse(ip, out IPAddress? a) &&
        a.AddressFamily is System.Net.Sockets.AddressFamily.InterNetwork or System.Net.Sockets.AddressFamily.InterNetworkV6 &&
        !ip.Contains('%', StringComparison.Ordinal);

    /// <summary>"\\server\share\…" and the other double-slash forms: a program there can be swapped by whoever runs the
    /// server, and just looking at it sends the server the user's Windows sign-in (hashed).</summary>
    public static bool IsNetworkPath(string? path) => path is { Length: > 1 } && path[0] is '\\' or '/' && path[1] is '\\' or '/';

    /// <summary>A rooted path to an .exe on this PC (existence is checked where the file is used).</summary>
    public static bool IsExePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && !IsNetworkPath(path) &&
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 &&
        !path.Contains('"', StringComparison.Ordinal);

    [GeneratedRegex(@"^(?=.{1,253}$)[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex HostName();

    [GeneratedRegex(@"^[A-Za-z0-9_.:-]{1,64}$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SafeToken();
}

/// <summary>The words on the TV loading screens: the user's own, or the defaults.</summary>
public static class LoadingScreenText
{
    public const int MaxLength = 60;
    public const string DefaultTitle = "Let's play";
    public const string DefaultStartText = "Starting {home}";
    public const string DefaultReturnText = "Back to {home}";

    public static bool IsValid(string? text) => text is null || (text.Length <= MaxLength && !text.Any(char.IsControl));

    /// <summary>Title and line below it for the start screen (<paramref name="starting"/>) or the screen after a game.</summary>
    public static (string Title, string Text) For(LauncherSettings launcher, bool starting, string homeName)
    {
        ArgumentNullException.ThrowIfNull(launcher);
        (string title, string text) = starting
            ? (Or(launcher.StartTitle, Localization.Tr(DefaultTitle)), Or(launcher.StartText, Localization.Tr(DefaultStartText)))
            : (Or(launcher.ReturnTitle, Localization.Tr(DefaultTitle)), Or(launcher.ReturnText, Localization.Tr(DefaultReturnText)));
        return (Fill(title, homeName), Fill(text, homeName));
    }

    private static string Or(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static string Fill(string text, string homeName) => text.Replace("{home}", homeName, StringComparison.OrdinalIgnoreCase);
}
