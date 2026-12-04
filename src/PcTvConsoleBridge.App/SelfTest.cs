using System.Globalization;
using System.Text;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Sound;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Audio;
using PcTvConsoleBridge.Platform.Games;
using PcTvConsoleBridge.Platform.Input;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Tv;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>
/// "PlayBridge.exe --selftest": prints what the app sees and exits. Read-only: moves nothing, routes no
/// sound, doesn't touch a running copy.
/// </summary>
internal static class SelfTest
{
    public static string Run(AppPaths paths)
    {
        var o = new StringBuilder();
        void Line(string s = "") => o.AppendLine(s);
        static string R(ScreenRect r) => string.Create(CultureInfo.InvariantCulture, $"{r.Width}x{r.Height} at {r.Left},{r.Top}");

        Line("PlayBridge self-test (read-only)");
        Line();

        var settingsStore = SettingsStore.Open(paths.SettingsFile);
        (AppSettings settings, LoadOutcome outcome) = settingsStore.Load();
        Line($"Settings: {paths.SettingsFile} ({outcome switch
        {
            LoadOutcome.Loaded => "loaded",
            LoadOutcome.Upgraded => "upgraded from an older version",
            LoadOutcome.Missing => "not created yet, using defaults",
            _ => "was broken: set aside, using defaults",
        }})");
        foreach (string problem in SettingsValidator.Validate(settings))
        {
            Line("  ! " + problem);
        }

        // Screens
        ScreenSnapshot screens = ScreenReader.Read();
        ScreenLayout layout = screens.ToLayout(settings.Tv.ScreenId, settings.Desk.MainScreenId);
        Line();
        Line("Screens (in Windows' order = Playnite's 'Monitor' number):");
        foreach (ScreenDetails s in screens.Screens)
        {
            var tags = new List<string>();
            if (s.Screen.IsPrimary)
            {
                tags.Add("Windows main display");
            }
            if (layout.Tv == s.Screen)
            {
                tags.Add("TV");
            }
            if (layout.DeskMain == s.Screen)
            {
                tags.Add("desk main");
            }
            Line($"  {s.Index}: {s.Screen.HardwareId,-10} {s.DeviceName,-14} {R(s.Screen.Bounds)}, scale {s.ScalePercent} %" +
                 (tags.Count > 0 ? "  [" + string.Join(", ", tags) + "]" : ""));
        }
        Line($"TV screen: {(settings.Tv.ScreenId.Length == 0 ? "not set" : layout.Tv is null ? settings.Tv.ScreenId + " NOT CONNECTED" : settings.Tv.ScreenId + " found")}");
        Line($"TV position in screen list (Playnite 'Monitor'): {(layout.Tv is null ? -1 : screens.IndexOf(layout.Tv.HardwareId))}");
        Line($"Display configuration: active {string.Join(", ", DisplayTopology.ActiveScreens())}" +
             (settings.Tv.ScreenId.Length == 0 ? "" : DisplayTopology.GetHdr(settings.Tv.ScreenId) switch
             {
                 true => "; TV HDR on",
                 false => "; TV HDR off (supported)",
                 null => "; TV HDR not supported or TV not on",
             }));
        Line($"Desk area (mouse lock): {(layout.DeskBounds is ScreenRect d ? string.Create(CultureInfo.InvariantCulture, $"{d.Left},{d.Top} to {d.Right},{d.Bottom}") : "none")}");

        // TV (read-only questions: ping, and over ADB what is in front)
        Line();
        if (settings.Tv.Detection == TvDetection.Manual)
        {
            Line("TV detection: manual (hotkey / tray / Xbox button only)");
        }
        else if (SettingsValidator.Validate(settings).Count > 0)
        {
            Line("TV detection: skipped until the settings problems above are fixed");
        }
        else
        {
            Line($"TV detection: {settings.Tv.Detection}, host '{settings.Tv.Host}' (fallback {(settings.Tv.FallbackIp.Length > 0 ? settings.Tv.FallbackIp : "none")})");
            System.Net.IPAddress? ip = new TvAddress(settings.Tv.Host, settings.Tv.FallbackIp).GetAsync(CancellationToken.None).GetAwaiter().GetResult();
            Line($"  address: {ip?.ToString() ?? "not found"}");
            TvObservation obs = TvDetectors.Create(settings.Tv).CheckAsync(CancellationToken.None).GetAwaiter().GetResult();
            Line($"  answers on the network: {(obs.Answers ? "yes" : "no")}");
            if (obs.Answers && settings.Tv.Detection != TvDetection.PingOnly)
            {
                Line($"  shows the PC input: {obs.Input switch { PcInput.Shown => "yes", PcInput.NotShown => "no", _ => "couldn't ask" }}");
            }
            if (obs.Answers && settings.Tv.Detection != TvDetection.Cec)
            {
                (IReadOnlyList<string> inputs, string? mac, string? problem) = AdbRemote.FindAsync(settings.Tv, CancellationToken.None).GetAwaiter().GetResult();
                Line($"  wake: network address {(mac is null ? "not found" : "found")}" +
                     (settings.Tv.Detection == TvDetection.AndroidTvAdb
                         ? $", {inputs.Count} input(s), PC input {(AndroidTvInputs.PickForPc(inputs, settings.Tv.PcInputId) is string pc ? "found (" + pc.Split('/')[^1] + ")" : "not matched")}"
                         : "") + (problem is null ? "" : $" ({problem})"));
            }
            Line($"  wake the TV: {(settings.Actions.XboxButton.WakeTv || settings.Actions.XboxButtonHeld.WakeTv ? "on" : "off")} (Settings → Behaviour → Xbox button)");
        }

        // Games
        IReadOnlyList<string> found = settings.Games.AutoDetect ? GameFolderFinder.Find() : [];
        var catalog = new GameCatalog(found.Concat(settings.Games.ExtraFolders), settings.Games.IgnoredExes, settings.Games.LauncherExes);
        Line();
        Line($"Game folders: {catalog.Roots.Count} ({found.Count} found automatically)");
        foreach (string root in catalog.Roots)
        {
            Line("  " + root);
        }

        // Controller
        var pads = new Controllers();
        Line();
        Line($"Controller: XInput {(pads.IsAvailable ? "available" : "NOT available")}, " +
             $"Xbox button readable: {(pads.CanReadGuide ? "yes" : "no")}, connected now: {(pads.AnyConnected() ? "yes" : "no")}");
        using (var hidPads = new HidPads())
        {
            hidPads.AnyConnected(TimeSpan.FromMilliseconds(Environment.TickCount64));
            IReadOnlyList<string> models = hidPads.ConnectedModels();
            Line($"  PlayStation / Switch: {(models.Count == 0 ? "none connected" : string.Join(", ", models))}" +
                 $"{(settings.Controller.PlayStationButton ? "" : " (their button is switched off)")}");
        }
        Line($"  Xbox button counts from: {(settings.Controller.AnyControllerButton ? "every controller" : "player 1 only")}, " +
             $"rumble: {(settings.Controller.RumbleOnButton ? "on" : "off")}");

        // Sound
        Line();
        Line("Sound outputs:");
        try
        {
            foreach (AudioDevice dev in AudioDevices.ListOutputs())
            {
                var tags = new List<string>();
                if (dev.IsDefault)
                {
                    tags.Add("Windows default");
                }
                if (string.Equals(dev.Id, settings.Sound.TvDeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    tags.Add("TV");
                }
                if (string.Equals(dev.Id, settings.Sound.DeskDeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    tags.Add("desk");
                }
                Line($"  {dev.Name}" + (tags.Count > 0 ? "  [" + string.Join(", ", tags) + "]" : ""));
                Line($"      {dev.Id}");
            }
        }
        catch (System.Runtime.InteropServices.COMException e)
        {
            Line("  couldn't list them: " + e.Message);
        }
        using (var native = new NativeAppAudioRouter())
        {
            Line($"Per-app sound (Windows' own setting): {native.Problem ?? "available"}");
            if (native.Problem is null)
            {
                string? mine = native.GetForProcess((uint)Environment.ProcessId);
                Line($"  read test on this process: {(mine is null ? "follows Windows' default (ok)" : mine)}");
            }
        }
        if (settings.Sound.Backend == AudioBackend.Svcl)
        {
            Line($"svcl fallback: {new SvclAppAudioRouter(settings.Sound.SvclPath).Problem ?? "ready"}");
        }

        // Windows
        var reader = new WindowReader();
        IReadOnlyList<WindowInfo> windows = reader.ReadAll(screens);
        var rules = new WindowRules(catalog);
        var stateStore = new JsonFileStore<AppState>(paths.StateFile);
        AppState state = stateStore.Load().Value;
        var ignoredAudio = new HashSet<string>(settings.Sound.IgnoredExes, StringComparer.OrdinalIgnoreCase);
        var main = windows.Where(w => w.IsMainWindow && !w.IsMinimized && !w.IsCloaked && w.ExePath.Length > 0 && !ignoredAudio.Contains(w.ExeName)).ToList();
        Line();
        Line($"Windows on TV: {Names(main.Where(w => layout.IsTv(w.ScreenId)))}");
        Line($"Windows on desk: {Names(main.Where(w => !layout.IsTv(w.ScreenId)))}");
        Line($"Game running: {(rules.IsGameRunning(windows) ? "yes" : "no")}, game on the TV: {(rules.IsGameOnTv(windows, layout) ? "yes" : "no")}");
        SoundPlan plan = SoundPlanner.Plan(windows, layout, new HashSet<string>(state.SoundOnTv, StringComparer.OrdinalIgnoreCase), ignoredAudio);
        Line($"Sound would move now: to TV: {List(plan.ToTv)}; to desk: {List(plan.ToDesk)}");
        Line($"Sound currently sent to the TV (state.json): {List(state.SoundOnTv)}");

        // Log
        var log = new RollingLog(paths.LogFile);
        log.Write("self-test");
        Line();
        Line($"Log file written: {(System.IO.File.Exists(paths.LogFile) ? "yes" : "NO")} ({paths.LogFile})");
        return o.ToString();
    }

    /// <summary>
    /// "--sound-test": checks per-app sound routing end to end on this process only (no other program is touched):
    /// set this process to the TV output, read it back, clear it again.
    /// </summary>
    public static string RunSoundTest(AppPaths paths)
    {
        AppSettings settings = SettingsStore.Open(paths.SettingsFile).Load().Value;
        string? target = settings.Sound.TvDeviceId.Length > 0
            ? settings.Sound.TvDeviceId
            : AudioDevices.ListOutputs().FirstOrDefault(d => !d.IsDefault)?.Id;
        if (target is null)
        {
            return "Sound test: no output to test with.\n";
        }
        using var native = new NativeAppAudioRouter();
        if (native.Problem is not null)
        {
            return "Sound test: " + native.Problem + "\n";
        }
        using var session = new SilentAudioSession();   // Windows only routes processes with an audio session
        uint me = (uint)Environment.ProcessId;
        string exe = System.IO.Path.GetFileName(Environment.ProcessPath ?? "PlayBridge.exe");
        int set = native.Route(exe, target);
        int setResult = native.LastResult;
        string? readBack = native.GetForProcess(me);
        native.Route(exe, null);
        string? cleared = native.GetForProcess(me);
        bool ok = set > 0 && string.Equals(readBack, target, StringComparison.OrdinalIgnoreCase) && cleared is null;
        return $"""
            Sound test on this process only ({exe}):
              set to   {target}: {set} process(es), Windows answered 0x{setResult:X8}
              read back {readBack ?? "(default)"}
              cleared:  {cleared ?? "(default)"}
            Result: {(ok ? "OK - per-app sound routing works" : "FAILED")}

            """;
    }

    /// <summary>The Sound page's "Test": per-app routing on this process only (silent), as one line.</summary>
    public static string SoundTestLine(string? deviceId)
    {
        string? target = !string.IsNullOrEmpty(deviceId) ? deviceId : AudioDevices.ListOutputs().FirstOrDefault(d => !d.IsDefault)?.Id;
        if (target is null)
        {
            return "No output to test with.";
        }
        using var native = new NativeAppAudioRouter();
        if (native.Problem is not null)
        {
            return native.Problem + " Choose svcl instead.";
        }
        using var session = new SilentAudioSession();
        string exe = System.IO.Path.GetFileName(Environment.ProcessPath ?? "PlayBridge.exe");
        int set = native.Route(exe, target);
        string? back = native.GetForProcess((uint)Environment.ProcessId);
        native.Route(exe, null);
        return set > 0 && string.Equals(back, target, StringComparison.OrdinalIgnoreCase)
            ? "Works: Windows' per-app sound setting can be used. ✓"
            : $"Didn't work (Windows answered 0x{native.LastResult:X8}). Try svcl instead.";
    }

    private static string Names(IEnumerable<WindowInfo> windows) =>
        List([.. windows.Select(w => w.ExeName).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)]);

    private static string List(IReadOnlyList<string> items) => items.Count == 0 ? "none" : string.Join(" ", items);
}
