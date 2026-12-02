using System.Windows.Threading;
using Microsoft.Win32;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Placement;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform;
using PcTvConsoleBridge.Platform.Audio;
using PcTvConsoleBridge.Platform.Games;
using PcTvConsoleBridge.Platform.Input;
using PcTvConsoleBridge.Platform.Launchers;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Tv;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>
/// The app at run time. This file: TV checks (every 3 s) and the Xbox button (~10× a second), both off the UI thread,
/// TV mode, and the toggles. Windows and the console home: BridgeController.Windows.cs; sound: BridgeController.Sound.cs.
/// All decisions run on the UI thread. With <c>--preview</c> nothing is moved/started: actions are only logged.
/// </summary>
internal sealed partial class BridgeController : IDisposable
{
    private static readonly TimeSpan PresenceInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan GuideInterval = TimeSpan.FromMilliseconds(100);

    private readonly RollingLog _log;
    private readonly Dispatcher _ui;
    private readonly Action<string, string, NotifyKind> _notify;
    private readonly bool _preview;
    private readonly JsonFileStore<AppSettings> _settingsStore;
    private readonly JsonFileStore<AppState> _stateStore;
    private readonly Controllers _pads = new();
    private readonly WindowReader _windows = new();
    private readonly GuideButtonTracker _guide = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly DispatcherTimer _mouseTimer;
    private readonly DispatcherTimer _saveStateTimer;
    private readonly PlacementStore _placements = new();
    private readonly Dictionary<string, DateTime> _wouldLogged = [];

    private AppSettings _settings = new();
    private WindowRules _rules = new(new GameCatalog([]));
    private TvPresenceMachine _machine = new();
    private ITvDetector _detector = new ManualDetector();
    private TvObservation? _last;
    private TimeSpan? _lastAnswerAt;
    private string _status = "Checking the TV…";
    private ScreenRect? _deskBounds;

    public BridgeController(AppPaths paths, RollingLog log, Dispatcher ui, Action<string, string, NotifyKind> notify, bool preview)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _log = log;
        _ui = ui;
        _notify = notify;
        _preview = preview;
        _settingsStore = new JsonFileStore<AppSettings>(paths.SettingsFile);
        _stateStore = new JsonFileStore<AppState>(paths.StateFile);
        _mouseTimer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = GuideInterval };
        _mouseTimer.Tick += (_, _) => EnforceMouseLock();
        _saveStateTimer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(2) };
        _saveStateTimer.Tick += (_, _) => SaveState();
        _placements.ProgramPlacementsChanged += (_, _) => ScheduleStateSave();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    public event EventHandler? Changed;

    public AppSettings Settings => _settings;
    public bool TvMode { get; private set; }
    public bool MouseLock { get; private set; }
    public bool Preview => _preview;

    /// <summary>The console home's name (Playnite, Steam Big Picture…), or null when none is set up.</summary>
    public string? ConsoleHomeName => _home?.Name;

    /// <summary>One line for the tray: what the TV is doing.</summary>
    public string Status => _status;

    private static TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64);

    public void Start()
    {
        (AppSettings settings, LoadOutcome outcome) = _settingsStore.Load();
        _settings = settings;
        _log.Write($"settings {outcome.ToString().ToLowerInvariant()} ({_settingsStore.Path}){(_preview ? " — PREVIEW: nothing is moved or started" : "")}");
        IReadOnlyList<string> problems = SettingsValidator.Validate(settings);
        foreach (string p in problems)
        {
            _log.Write("settings problem: " + p);
        }

        LoadState();
        UndoFullResolutionIfOff();
        _machine = new TvPresenceMachine(new TvPresenceOptions { OffDelay = TimeSpan.FromSeconds(settings.Tv.OffDelaySeconds) });
        bool canDetect = settings.Tv.Detection != TvDetection.Manual && problems.Count == 0;
        _detector = canDetect ? TvDetectors.Create(settings.Tv) : new ManualDetector();
        _status = canDetect ? "Checking the TV…" : settings.Tv.Detection == TvDetection.Manual
            ? "Manual mode: TV mode switches only by hand"
            : "TV detection is off until the settings are fixed";
        _home = settings.Launcher.Kind == LauncherKind.Playnite ? new PlayniteHome(settings.Launcher.Playnite, _log.Write) : null;
        _audio = CreateAudioRouter(settings.Sound);

        _ = Task.Run(LoadGameFolders);
        if (canDetect)
        {
            _ = Task.Run(PresenceLoop);
        }
        if (_pads.CanReadGuide)
        {
            _ = Task.Run(GuideLoop);
        }
        StartWindowWatchers();
        if (!_preview && Environment.ProcessPath is string exe)
        {
            _log.Write(StartupRegistration.Sync(settings.General.StartWithWindows, exe));
        }
        _log.Write($"started: detection {settings.Tv.Detection}, console home {_home?.Name ?? "none"}, " +
                   $"Xbox button {(_pads.CanReadGuide ? "on" : "unavailable")}, sound {(_audio is null ? "off" : "on")}");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---------- TV mode ----------

    public void ToggleTvModeByHand() => SetTvMode(!TvMode, "switched by hand");

    private void SetTvMode(bool on, string reason)
    {
        if (TvMode == on)
        {
            return;
        }
        TvMode = on;
        _log.Write($"TV mode {(on ? "ON" : "OFF")}: {reason}");
        if (on)
        {
            _ = Task.Run(LoadGameFolders);   // pick up games installed since the last time
            _notify("TV mode on", Layout().Tv is null
                ? "Windows doesn't see the TV right now, so games stay at the desk."
                : "Games from your libraries go to the TV.", NotifyKind.On);
        }
        else
        {
            HideSplash();
            int moved = MoveTvWindowsToDesk();
            SendAllSoundToDesk();
            _notify("TV mode off", $"{Capitalize(reason)}. Games and their sound stay at your desk" +
                                   (moved > 0 ? $"; {moved} window(s) moved back from the TV." : "."), NotifyKind.Off);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---------- TV checks ----------

    private async Task PresenceLoop()
    {
        using var timer = new PeriodicTimer(PresenceInterval);
        try
        {
            do
            {
                TvObservation obs;
                try
                {
                    obs = await _detector.CheckAsync(_stop.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested)
                {
                    return;
                }
#pragma warning disable CA1031 // a failed check must never stop the loop
                catch (Exception e)
#pragma warning restore CA1031
                {
                    _log.Write("TV check failed: " + e.Message);
                    obs = new TvObservation(true, PcInput.Unknown);   // couldn't ask: change nothing
                }
                await _ui.InvokeAsync(() => OnObservation(obs));
            }
            while (await timer.WaitForNextTickAsync(_stop.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnObservation(TvObservation obs)
    {
        _last = obs;
        if (obs.Answers)
        {
            _lastAnswerAt = Now;
        }
        string status = !obs.Answers ? "TV is off (not answering)"
            : obs.Input switch
            {
                PcInput.Shown => "TV is showing the PC",
                PcInput.NotShown => "TV is on another input",
                _ => "TV is on; couldn't ask what it shows (ADB)",
            };
        bool statusChanged = status != _status;
        if (statusChanged)
        {
            _status = status;
            _log.Write(status);
        }

        TvPresenceDecision d = _machine.Evaluate(obs, TvMode, Now);
        if (d.SwitchedToPc)
        {
            RunTrigger(ActionTrigger.TvSwitchedToPc);
        }
        if (d.TurnTvModeOff is TvModeOffReason off)
        {
            RunTrigger(off == TvModeOffReason.TvTurnedOff ? ActionTrigger.TvTurnedOff : ActionTrigger.TvLeftPc);
        }
        if (statusChanged && d.IsNothing)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---------- triggers → the user's actions ----------

    /// <summary>Something happened: do what the user chose for it (Settings → Actions).</summary>
    private void RunTrigger(ActionTrigger trigger)
    {
        IReadOnlyList<WindowInfo> windows = Snap().Windows;
        ScreenLayout layout = Layout();
        bool manual = _settings.Tv.Detection == TvDetection.Manual;
        var context = new ActionContext(
            TvModeOn: TvMode,
            TvAnswers: manual || (_last?.Answers == true && _lastAnswerAt is TimeSpan at && Now - at < TimeSpan.FromSeconds(10)),
            ControllerConnected: _pads.AnyConnected(),
            GameRunning: _rules.IsGameRunning(windows),
            GameOnTv: _rules.IsGameOnTv(windows, layout),
            HomeConfigured: _home is not null);
        ActionPlan plan = ActionPlanner.Plan(trigger, _settings.Actions.For(trigger), context);
        string what = TriggerInfo.Of(trigger).Title;
        _log.Write($"{what}: {plan.Reason}");

        if (plan.SetTvMode is bool on)
        {
            SetTvMode(on, trigger switch
            {
                ActionTrigger.TvSwitchedToPc => "TV switched to the PC",
                ActionTrigger.TvLeftPc => "the TV left the PC input",
                ActionTrigger.TvTurnedOff => "the TV is off",
                _ => what,
            });
        }
        if (plan.SetMouseLock is bool lockMouse && lockMouse != MouseLock)
        {
            ToggleMouseLock();
        }
        if (plan.OpenHome)
        {
            _ = OpenHomeAsync();
        }
        if (plan.CloseHome)
        {
            _ = CloseHomeToBackgroundAsync();
        }
    }

    // ---------- Xbox button ----------

    private async Task GuideLoop()
    {
        try
        {
            TimeSpan? lastError = null;
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    GuideEvent e = _guide.Update(_pads.IsGuideDown(Now), Now, detectHold: _settings.Actions.UsesHold);
                    if (e != GuideEvent.None)
                    {
                        await _ui.InvokeAsync(() => RunTrigger(e == GuideEvent.Held ? ActionTrigger.XboxButtonHeld : ActionTrigger.XboxButton));
                    }
                }
#pragma warning disable CA1031 // the loop must survive anything; log at most once a minute
                catch (Exception e)
#pragma warning restore CA1031
                {
                    if (lastError is null || Now - lastError.Value > TimeSpan.FromMinutes(1))
                    {
                        lastError = Now;
                        _log.Write("ERROR in Xbox button check (kept running): " + e.Message);
                    }
                }
                await Task.Delay(GuideInterval, _stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Settings → Actions → loading screens changed.</summary>
    public void UpdateLoadingScreens(bool onStart, bool onReturn) =>
        SaveSettings(_settings with { Launcher = _settings.Launcher with { LoadingScreenOnStart = onStart, LoadingScreenOnReturn = onReturn } },
            $"loading screens: start {(onStart ? "on" : "off")}, back from a game {(onReturn ? "on" : "off")}");

    /// <summary>Settings → Actions changed: takes effect at once.</summary>
    public void UpdateActions(ActionSettings actions) =>
        SaveSettings(_settings with { Actions = actions }, "actions changed");

    // ---------- toggles ----------

    public void ToggleMouseLock()
    {
        MouseLock = !MouseLock;
        if (MouseLock)
        {
            EnforceMouseLock();
            _mouseTimer.Start();
            _notify("Mouse locked to the desk", "The mouse can't move onto the TV.", NotifyKind.On);
        }
        else
        {
            _mouseTimer.Stop();
            CursorClip.Release();
            _notify("Mouse unlocked", "The mouse can move onto the TV again.", NotifyKind.Off);
        }
        _log.Write($"mouse lock {(MouseLock ? "on" : "off")}");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleKeepTvGameActive()
    {
        bool on = !_settings.Controller.KeepTvGameActive;
        SaveSettings(_settings with { Controller = _settings.Controller with { KeepTvGameActive = on } }, $"keep TV game active {(on ? "on" : "off")}");
        _notify($"Keep TV game active: {(on ? "on" : "off")}", on
            ? "Games on the TV keep reading the controller when you click at your desk (if the game allows it)."
            : "Games on the TV behave normally again.", on ? NotifyKind.On : NotifyKind.Off);
    }

    public void ToggleSoundFollows()
    {
        bool on = !_settings.Sound.FollowWindows;
        SaveSettings(_settings with { Sound = _settings.Sound with { FollowWindows = on } }, $"sound follows windows {(on ? "on" : "off")}");
        if (on)
        {
            SyncSound(force: true);
            _notify("Sound follows windows: on", "Programs on the TV play on the TV.", NotifyKind.On);
        }
        else
        {
            SendAllSoundToDesk(reload: false);
            _notify("Sound follows windows: off", "All sound is back at your desk.", NotifyKind.Off);
        }
    }

    /// <summary>Theme or tray icon changed in the Appearance window.</summary>
    public void UpdateAppearance(AppearanceSettings appearance) =>
        SaveSettings(_settings with { Appearance = appearance }, $"appearance: {appearance.Mode}, {appearance.Accent}/{appearance.OnColor}/{appearance.OffColor}, icon {appearance.TrayIcon}");

    private void SaveSettings(AppSettings updated, string what)
    {
        _settings = updated;
        try
        {
            _settingsStore.Save(updated);
            _log.Write(what);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            _log.Write($"{what} (couldn't save settings: {e.Message})");
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void EnforceMouseLock()
    {
        _deskBounds ??= Layout().DeskBounds;
        if (_deskBounds is ScreenRect desk)
        {
            CursorClip.EnsureWithin(desk);
        }
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => _deskBounds = null;

    // ---------- state ----------

    private void LoadState()
    {
        (AppState state, LoadOutcome outcome) = _stateStore.Load();
        _placements.ImportPrograms(state.Placements);
        _soundOnTv.Clear();
        _soundOnTv.UnionWith(state.SoundOnTv);
        if (outcome == LoadOutcome.Corrupt)
        {
            _log.Write("state.json was broken: set aside, starting fresh");
        }
    }

    private void ScheduleStateSave()
    {
        _saveStateTimer.Stop();
        _saveStateTimer.Start();
    }

    private void SaveState()
    {
        _saveStateTimer.Stop();
        try
        {
            AppState current = _stateStore.Load().Value;
            _stateStore.Save(current with { Placements = _placements.ExportPrograms(), SoundOnTv = [.. _soundOnTv.Order(StringComparer.Ordinal)] });
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            _log.Write("couldn't save state: " + e.Message);
        }
    }

    // ---------- helpers ----------

    private void LoadGameFolders()
    {
        try
        {
            IReadOnlyList<string> found = _settings.Games.AutoDetect ? GameFolderFinder.Find() : [];
            var catalog = new GameCatalog(found.Concat(_settings.Games.ExtraFolders), _settings.Games.IgnoredExes);
            _ui.Invoke(() => _rules = new WindowRules(catalog));
            _log.Write($"game folders: {catalog.Roots.Count}");
        }
#pragma warning disable CA1031 // keep running with no game folders rather than crash
        catch (Exception e)
#pragma warning restore CA1031
        {
            _log.Write("couldn't read game folders: " + e.Message);
        }
    }

    private ScreenLayout Layout() => ScreenReader.Read().ToLayout(_settings.Tv.ScreenId, _settings.Desk.MainScreenId);

    /// <summary>Screens and every window except the app's own (its toasts and loading screen are never moved).</summary>
    private (ScreenSnapshot Screens, ScreenLayout Layout, IReadOnlyList<WindowInfo> Windows) Snap()
    {
        ScreenSnapshot screens = ScreenReader.Read();
        ScreenLayout layout = screens.ToLayout(_settings.Tv.ScreenId, _settings.Desk.MainScreenId);
        int me = Environment.ProcessId;
        return (screens, layout, [.. _windows.ReadAll(screens).Where(w => w.ProcessId != me)]);
    }

    /// <summary>Runs an action, or in preview mode only logs it (the same message at most every 30 s).</summary>
    private bool Act(string description, Action action)
    {
        if (!_preview)
        {
            action();
            return true;
        }
        if (!_wouldLogged.TryGetValue(description, out DateTime at) || DateTime.UtcNow - at > TimeSpan.FromSeconds(30))
        {
            _wouldLogged[description] = DateTime.UtcNow;
            _log.Write("[preview] would " + description);
        }
        return false;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _stop.Cancel();
        StopWindowWatchers();
        _mouseTimer.Stop();
        if (MouseLock)
        {
            CursorClip.Release();
        }
        if (_saveStateTimer.IsEnabled)
        {
            SaveState();
        }
        (_audio as IDisposable)?.Dispose();
        _splash?.Close();
        _stop.Dispose();
    }
}
