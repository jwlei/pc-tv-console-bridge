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
using PcTvConsoleBridge.Platform.Processes;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Tv;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>
/// The app at run time. This file: TV checks (every 3 s, every second for a while when something is about to change)
/// and the Xbox button (~10× a second), both off the UI thread, TV mode, and the toggles. Windows and the console home: BridgeController.Windows.cs; sound: BridgeController.Sound.cs.
/// All decisions run on the UI thread. With <c>--preview</c> nothing is moved/started: actions are only logged.
/// </summary>
internal sealed partial class BridgeController : IDisposable
{
    private static readonly TimeSpan GuideInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan RumbleTime = TimeSpan.FromMilliseconds(140);

    private readonly RollingLog _log;
    private readonly Dispatcher _ui;
    private readonly Action<string, string, NotifyKind> _notify;
    private readonly bool _preview;
    private readonly JsonFileStore<AppSettings> _settingsStore;
    private readonly JsonFileStore<AppState> _stateStore;
    private readonly FullResolutionService _fullResolution;
    private readonly DisplayOptionsService _display;

    /// <summary>The desk screen windows go back to: the chosen one, else the main display from before TV mode.</summary>
    private string? DeskMainId => _settings.Desk.MainScreenId.Length > 0 ? _settings.Desk.MainScreenId : _display.DeskMainBeforeTvMain;

    /// <summary>For notifications: the desk screen to show them on.</summary>
    public string? DeskMainScreenId => DeskMainId;
    private readonly Controllers _pads = new();
    private readonly HidPads _hidPads = new();

    private bool AnyControllerConnected() => _pads.AnyConnected() || (_settings.Controller.PlayStationButton && _hidPads.AnyConnected(Now));

    /// <summary>D-pad / stick / A / B (✕ / ○) on any controller, for moving around the app's own windows.</summary>
    public Core.Input.NavButtons ReadNav() =>
        _pads.ReadNav() | (_settings.Controller.PlayStationButton ? _hidPads.ReadNav() : Core.Input.NavButtons.None);

    /// <summary>"Ask again for games I said no to" (Settings → Behaviour).</summary>
    public void ForgetFullResolutionAnswers() => _fullResolution.ForgetAnswers();

    /// <summary>TV mode's display options (TV as main display, desk screens off, HDR); the console home waits for
    /// the screens to settle before it starts.</summary>
    private void ApplyDisplayOptions()
    {
        _applyWhenTvAppears = false;
        _screensReady = SteamToStartFirst() is string steamExe
            ? StartSteamThenApplyAsync(steamExe)   // the console home waits for this too
            : ApplyDisplayOptionsNow();
    }

    /// <summary>Completes when Windows has finished rearranging the screens (at once when nothing changed). Returned,
    /// not stored: Steam-first awaits it while it is itself what <see cref="_screensReady"/> waits for.</summary>
    private Task ApplyDisplayOptionsNow()
    {
        DisplayChange change = _display.Apply();
        if (change == DisplayChange.None)
        {
            return Task.CompletedTask;
        }
        _deskBounds = null;
        InvalidateSnap();
        return WaitForScreensAsync(tvMustBeMain: change == DisplayChange.TvIsMain);
    }

    /// <summary>Puts the user's own display layout and HDR back. True when the screens changed.</summary>
    private bool RestoreDisplayOptions(string why)
    {
        bool changed = _display.Restore(why);
        if (changed)
        {
            _deskBounds = null;
        }
        return changed;
    }

    public bool GameRunningNow() => _rules.IsGameRunning(Snap().Windows);

    /// <summary>The Xbox / PS / Home button that counts: player 1's, or any controller's (Settings → Controller).</summary>
    private Core.Input.GuideReading ReadGuide() => Core.Input.GuideSources.Read(
        _pads.ReadGuide(Now),
        _settings.Controller.PlayStationButton ? _hidPads.ConsoleButtons(Now) : [],
        _settings.Controller.AnyControllerButton);
    private readonly WindowReader _windows = new();
    private readonly GuideButtonTracker _guide = new();
    private readonly CheckPace _pace = new();
    private readonly SemaphoreSlim _checkNow = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly DispatcherTimer _mouseTimer;
    private readonly DispatcherTimer _saveStateTimer;
    private readonly PlacementStore _placements = new();
    private readonly Dictionary<string, DateTime> _wouldLogged = [];

    private AppSettings _settings = new();
    private WindowRules _rules = new(new GameCatalog([]));
    private readonly TvPresenceMachine _machine = new();
    private ITvDetector _detector = new ManualDetector();
    private TvObservation? _last;
    private TimeSpan? _lastAnswerAt;
    private TimeSpan? _lastCheckAt;
    private (DateTime At, string What, string Summary)? _lastDecision;
    private string _status = "Checking the TV…";
    private ScreenRect? _deskBounds;

    public BridgeController(AppPaths paths, RollingLog log, Dispatcher ui, Action<string, string, NotifyKind> notify, bool preview)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _log = log;
        _ui = ui;
        _notify = notify;
        _preview = preview;
        _settingsStore = SettingsStore.Open(paths.SettingsFile);
        _stateStore = new JsonFileStore<AppState>(paths.StateFile);
        _display = new DisplayOptionsService(() => _settings, _stateStore, _log, _preview);
        _fullResolution = new FullResolutionService(() => _settings, _stateStore, _log, _notify, Ask, _preview);
        _homeTurns = new HomeTurns(e => _log.Write("ERROR with the console home: " + e.Message));
        _mouseTimer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = GuideInterval };
        _mouseTimer.Tick += (_, _) => EnforceMouseLock();
        _saveStateTimer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(2) };
        _saveStateTimer.Tick += (_, _) => SaveState();
        _placements.ProgramPlacementsChanged += (_, _) => ScheduleStateSave();
        StartSessionWatch();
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

    /// <summary>For the tray menu: the TV's status and how fresh it is, e.g. "TV is showing the PC · checked 2 s ago".</summary>
    public string StatusWithAge => _lastCheckAt is TimeSpan at && _detector is not ManualDetector
        ? $"{_status} · {Core.Localization.Tr("checked {0} ago", Ago(Now - at))}"
        : _status;

    /// <summary>For the tray menu: the last thing that happened and what the app did about it (and why not), e.g.
    /// "Xbox button, 2 min ago: nothing done: no controller connected, console home not opened". Null before the first.</summary>
    public string? LastDecision => _lastDecision is { } d
        ? $"{Core.Localization.Tr(d.What)}, {Core.Localization.Tr("{0} ago", Ago(DateTime.UtcNow - d.At))}: {d.Summary}"
        : null;

    private static string Ago(TimeSpan t) => t.TotalSeconds < 60 ? $"{Math.Max(0, (int)t.TotalSeconds)} s"
        : t.TotalMinutes < 60 ? $"{(int)t.TotalMinutes} min" : $"{(int)t.TotalHours} h";

    private static TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64);

    public void Start()
    {
        (AppSettings settings, LoadOutcome outcome) = _settingsStore.Load();
        _settings = settings;
        FirstRun = outcome == LoadOutcome.Missing;
        _log.Write($"settings {outcome.ToString().ToLowerInvariant()} ({_settingsStore.Path}){(_preview ? " — PREVIEW: nothing is moved or started" : "")}");
        IReadOnlyList<string> problems = SettingsValidator.Validate(settings);
        foreach (string p in problems)
        {
            _log.Write("settings problem: " + p);
        }

        LoadState();
        RestoreDisplayOptions("left over from last time");   // a crash or power cut while the displays were changed
        _fullResolution.UndoIfOff();
        ConfigureDetection(settings);
        _home = CreateHome(settings);
        _audio = CreateAudioRouter(settings.Sound);

        _ = Task.Run(LoadGameFolders);
        _ = Task.Run(PresenceLoop);   // always running; manual mode just never reports anything
        if (_pads.CanReadGuide || settings.Controller.PlayStationButton)
        {
            _ = Task.Run(GuideLoop);
        }
        StartWindowWatchers();
        SyncStartup();
        _log.Write($"started: detection {settings.Tv.Detection}, console home {_home?.Name ?? "none"}, " +
                   $"Xbox button {(_pads.CanReadGuide ? "on" : "unavailable")}, sound {(_audio is null ? "off" : "on")}");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>True when there was no settings file yet (first run: the app offers the setup).</summary>
    public bool FirstRun { get; private set; }

    /// <summary>Raised after new settings were applied (the app re-registers hotkeys, theme, tray icon).</summary>
    public event EventHandler<AppSettings>? SettingsApplied;

    /// <summary>
    /// Saves and applies new settings while running: only what changed is restarted (TV detection, sound outputs,
    /// console home, game folders, start with Windows). Invalid settings are refused.
    /// </summary>
    public bool ApplySettings(AppSettings next)
    {
        ArgumentNullException.ThrowIfNull(next);
        IReadOnlyList<string> problems = SettingsValidator.Validate(next);
        if (problems.Count > 0)
        {
            return false;
        }
        AppSettings before = _settings;
        if (next == before)
        {
            return true;
        }
        SaveSettings(next, "settings saved");
        if (next.Tv != before.Tv)
        {
            ConfigureDetection(next);
            _deskBounds = null;
            InvalidateSnap();
            _log.Write($"TV settings changed: detection {next.Tv.Detection}");
        }
        if (TvMode && !_preview && DisplayOptionsDiffer(before.Tv, next.Tv))
        {
            // Changed while TV mode is on: now, not at the next TV mode.
            RestoreDisplayOptions("display options changed");
            if (Layout().Tv is not null)
            {
                ApplyDisplayOptions();
            }
            else
            {
                _applyWhenTvAppears = true;
            }
        }
        if (_display.TvDisconnected && (!next.Tv.DisconnectOutsideTvMode || !string.Equals(next.Tv.ScreenId, before.Tv.ScreenId, StringComparison.OrdinalIgnoreCase)))
        {
            ReconnectTv("setting changed");
        }
        if (next.Sound != before.Sound)
        {
            (_audio as IDisposable)?.Dispose();
            _audio = CreateAudioRouter(next.Sound);
        }
        if (next.Launcher != before.Launcher)
        {
            _home = CreateHome(next);
            _log.Write($"console home: {_home?.Name ?? "none"}");
        }
        if (next.Games != before.Games)
        {
            _fullResolution.Reset();
            _fullResolution.UndoIfOff();
            _ = Task.Run(LoadGameFolders);
        }
        if (next.General.StartWithWindows != before.General.StartWithWindows)
        {
            SyncStartup();
        }
        if (next.Desk != before.Desk)
        {
            _deskBounds = null;
        }
        if (next.Sound.FollowWindows != before.Sound.FollowWindows)
        {
            if (next.Sound.FollowWindows)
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
        if (next.Controller.KeepTvGameActive != before.Controller.KeepTvGameActive)
        {
            bool on = next.Controller.KeepTvGameActive;
            _notify($"Keep TV game active: {(on ? "on" : "off")}", on
                ? "Games on the TV keep reading the controller when you click at your desk (if the game allows it)."
                : "Games on the TV behave normally again.", on ? NotifyKind.On : NotifyKind.Off);
        }
        SettingsApplied?.Invoke(this, next);
        return true;
    }

    /// <summary>How the app changes a setting by itself (an answered question). The app sets it so the change goes
    /// through the open Settings window's draft (the two never overwrite each other); else applied directly.</summary>
    public Action<Func<AppSettings, AppSettings>>? ChangeSettingsVia { get; set; }

    private void ChangeSetting(Func<AppSettings, AppSettings> change)
    {
        if (ChangeSettingsVia is { } via)
        {
            via(change);
        }
        else
        {
            ApplySettings(change(_settings));
        }
    }

    private static bool DisplayOptionsDiffer(TvSettings a, TvSettings b) =>
        a.TvMainDisplay != b.TvMainDisplay || a.DeskScreensOff != b.DeskScreensOff || a.HdrInTvMode != b.HdrInTvMode
        || !string.Equals(a.ScreenId, b.ScreenId, StringComparison.OrdinalIgnoreCase);

    private void ConfigureDetection(AppSettings settings)
    {
        bool valid = SettingsValidator.Validate(settings).Count == 0;
        bool canDetect = settings.Tv.Detection != TvDetection.Manual && valid;
        // The same machine: it knows whether TV mode is on because the TV showed the PC (a new one would not).
        _machine.UseOptions(new TvPresenceOptions { OffDelay = TimeSpan.FromSeconds(settings.Tv.OffDelaySeconds) });
        _detector = canDetect ? TvDetectors.Create(settings.Tv) : new ManualDetector();
        _status = StartStatus();
    }

    /// <summary>The TV's status before the first check, and all the time without automatic detection.</summary>
    private string StartStatus() => _detector is not ManualDetector ? "Checking the TV…"
        : _settings.Tv.Detection == TvDetection.Manual ? "Manual mode: TV mode switches only by hand"
        : "TV detection is off until the settings are fixed";

    private IConsoleHome? CreateHome(AppSettings s) => s.Launcher.Kind switch
    {
        LauncherKind.Playnite => new PlayniteHome(s.Launcher.Playnite, _log.Write),
        LauncherKind.SteamBigPicture => new SteamBigPictureHome(s.Launcher.Steam, _log.Write),
        LauncherKind.Custom when s.Launcher.Custom.ExePath.Length > 0 => new CustomHome(s.Launcher.Custom, _log.Write),
        _ => null,
    };

    private void SyncStartup()
    {
        if (!_preview && Environment.ProcessPath is string exe)
        {
            try
            {
                _log.Write(StartupRegistration.Sync(_settings.General.StartWithWindows, exe));
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
            {
                _log.Write("couldn't change start with Windows: " + e.Message);
            }
        }
    }

    // ---------- TV mode ----------

    public void ToggleTvModeByHand() => SetTvMode(!TvMode, "switched by hand");

    private static readonly IReadOnlySet<nint> EmptyHandles = new HashSet<nint>();

    /// <summary>The game windows that were on the TV when TV mode last turned off (the app sent them to the desk). When
    /// the TV comes back they still count as "a game on the TV", so the console home doesn't open over the game.</summary>
    private IReadOnlySet<nint> _gamesSentToDesk = EmptyHandles;

    private void SetTvMode(bool on, string reason)
    {
        if (TvMode == on)
        {
            return;
        }
        // Taken before TV mode off moves the games to the desk; RunTrigger reads it before TV mode turns on again.
        _gamesSentToDesk = on ? EmptyHandles : _rules.GameWindowsOnTv(Snap().Windows, Layout());
        TvMode = on;
        _restarts.Clear();   // not watched while TV mode is off: what started meanwhile isn't a restart
        _log.Write($"TV mode {(on ? "ON" : "OFF")}: {reason}");
        InvalidateSnap();
        UpdateWatcherPace();
        if (on)
        {
            _closeHomeAfterGame = false;   // the TV is back: the console home stays
            _tvMainGuard.Reset();
            _putBacks.Reset();
            bool tvComingBack = _display.TvDisconnected;
            if (Layout().Tv is not null || tvComingBack)
            {
                ApplyDisplayOptions();   // also brings a disconnected TV back first
            }
            else
            {
                _applyWhenTvAppears = true;   // Windows doesn't list the TV yet
            }
            _ = Task.Run(LoadGameFolders);   // pick up games installed since the last time
            _notify("TV mode on", Layout().Tv is null && !tvComingBack
                ? "Windows doesn't see the TV right now, so games stay at the desk."
                : "Games from your libraries go to the TV.", NotifyKind.On);
        }
        else
        {
            _tvModeOffAt = Now;
            HideSplash();
            TakeQuestionOffTv();   // asked again at the desk
            if (RestoreDisplayOptions("TV mode off"))
            {
                _ = FinishTvModeOffAsync(reason);   // the screens are coming back: move windows once they are there
            }
            else
            {
                FinishTvModeOff(reason);
            }
            CheckTvScaleLeftovers();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void FinishTvModeOff(string reason)
    {
        int moved = MoveTvWindowsToDesk();
        SendAllSoundToDesk();
        _notify("TV mode off", $"{Capitalize(reason)}. Games and their sound stay at your desk" +
                               (moved > 0 ? $"; {moved} window(s) moved back from the TV." : "."), NotifyKind.Off);
    }

    private async Task FinishTvModeOffAsync(string reason)
    {
        try
        {
            await Task.Delay(2000, _stop.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (!TvMode)   // the TV may have come back to the PC within those 2 s
        {
            Guarded(() => FinishTvModeOff(reason));
        }
    }

    private bool _waking;
    private const int WakeAttempts = 3;
    private static readonly TimeSpan WakeConfirmWait = TimeSpan.FromSeconds(5);

    /// <summary>The Xbox button's "wake the TV": turns it on and onto the PC; detection then sees "TV switches to the PC".
    /// A TV still waking up can drop the input switch, so it is sent again while the TV isn't on the PC yet. A TV
    /// disconnected from Windows is connected first and kept so for the wake: the PC input then has a picture, as it
    /// had before the TV was disconnected.</summary>
    private async Task WakeTvAsync()
    {
        if (_waking || _preview)
        {
            return;
        }
        if (TvRemotes.Create(_settings.Tv) is not ITvRemote remote)
        {
            _log.Write("wake the TV: not possible with this detection method (set a network address for Wake-on-LAN)");
            return;
        }
        _waking = true;
        KeepTvConnected("wake", true);
        try
        {
            _notify("Waking the TV", "Turning it on and switching it to the PC…", NotifyKind.Info);
            for (int attempt = 1; attempt <= WakeAttempts; attempt++)
            {
                string done = await Task.Run(() => remote.WakeAndSwitchAsync(_stop.Token));
                _log.Write($"wake the TV{(attempt > 1 ? $" (try {attempt})" : "")}: {done}");
                HurryChecks(checkNow: true);   // the TV should show the PC in a moment: notice it quickly
                if (await ShowsPcWithinAsync(WakeConfirmWait) || Paused)
                {
                    return;
                }
            }
            _log.Write($"wake the TV: still not on the PC input after {WakeAttempts} tries");
        }
        catch (OperationCanceledException)
        {
        }
#pragma warning disable CA1031 // a failed wake is logged; the app keeps running
        catch (Exception e)
#pragma warning restore CA1031
        {
            _log.Write("wake the TV failed: " + e.Message);
        }
        finally
        {
            _waking = false;
            KeepTvConnected("wake", false);   // not on the PC: the disconnect watch takes it out again later
        }
    }

    /// <summary>True as soon as the TV shows the PC (or TV mode came on); false after <paramref name="within"/>, or
    /// when the app pauses or stops.</summary>
    private async Task<bool> ShowsPcWithinAsync(TimeSpan within)
    {
        TimeSpan until = Now + within;
        while (Now < until && !Paused && !_stop.IsCancellationRequested)
        {
            if (TvMode || _last?.Input == PcInput.Shown)
            {
                return true;
            }
            await Task.Delay(250, _stop.Token);
        }
        return TvMode || _last?.Input == PcInput.Shown;
    }

    // ---------- TV checks ----------

    private async Task PresenceLoop()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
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
                // Guarded: a failure while acting on the result must not end the checks (the TV would never be noticed again).
                await _ui.InvokeAsync(() => Guarded(() => OnObservation(obs), "acting on the TV check"));
                // Every 3 s, every second for a while after a change or an Xbox button press, or at once when asked.
                await _checkNow.WaitAsync(_pace.Next(Now), _stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Something is about to change (Xbox button, the TV just changed, the app woke it): check the TV every
    /// second for a while, and with <paramref name="checkNow"/> right away.</summary>
    private void HurryChecks(bool checkNow)
    {
        _pace.Hurry(Now);
        if (checkNow && _checkNow.CurrentCount == 0)
        {
            _checkNow.Release();
        }
    }

    private void OnObservation(TvObservation obs)
    {
        if (Paused)
        {
            return;
        }
        _last = obs;
        _lastCheckAt = Now;
        if (obs.Answers)
        {
            _lastAnswerAt = Now;
        }
        // Without automatic detection there is nothing to report: the status keeps saying so.
        string status = _detector is ManualDetector ? _status : TvStatus.For(obs, _settings.Tv.Detection);
        bool statusChanged = status != _status;
        if (statusChanged)
        {
            _status = status;
            _log.Write(status);
            HurryChecks(checkNow: false);   // confirm a lost answer or a new input quickly
        }

        TvPresenceDecision d = _machine.Evaluate(obs, TvMode, Now);
        if (d.SwitchedToPc)
        {
            _ = RunTrigger(ActionTrigger.TvSwitchedToPc);
        }
        if (d.TurnTvModeOff is TvModeOffReason off)
        {
            _ = RunTrigger(off == TvModeOffReason.TvTurnedOff ? ActionTrigger.TvTurnedOff : ActionTrigger.TvLeftPc);
        }
        if (statusChanged && d.IsNothing)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---------- triggers → the user's actions ----------

    /// <summary>Something happened: do what the user chose for it (Settings → Behaviour). Returns the plan, with the
    /// reason, which the tray menu shows as the last decision.</summary>
    private ActionPlan RunTrigger(ActionTrigger trigger)
    {
        IReadOnlyList<WindowInfo> windows = Snap().Windows;
        ScreenLayout layout = Layout();
        bool manual = _settings.Tv.Detection == TvDetection.Manual;
        var context = new ActionContext(
            TvModeOn: TvMode,
            TvAnswers: manual || (_last?.Answers == true && _lastAnswerAt is TimeSpan at && Now - at < TimeSpan.FromSeconds(10)),
            ControllerConnected: AnyControllerConnected(),
            GameRunning: _rules.IsGameRunning(windows),
            GameOnTv: _rules.IsGameOnTv(windows, layout, _gamesSentToDesk),
            HomeConfigured: _home is not null,
            TvShowsPc: _last?.Input == PcInput.Shown && _lastAnswerAt is TimeSpan seen && Now - seen < TimeSpan.FromSeconds(10),
            TvInputKnown: _last?.Input is PcInput.Shown or PcInput.NotShown && _lastAnswerAt is TimeSpan known && Now - known < TimeSpan.FromSeconds(10));
        ActionPlan plan = ActionPlanner.Plan(trigger, _settings.Actions.For(trigger), context);
        string what = TriggerInfo.Of(trigger).Title;
        _log.Write($"{what}: {plan.Summary}");
        _lastDecision = (DateTime.UtcNow, what, plan.Summary);

        if (plan.WakeTv)
        {
            _ = WakeTvAsync();
        }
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
        if (plan.CloseHomeAfterGame && _home is not null)
        {
            _closeHomeAfterGame = true;   // WatchHome / a closing game window send it to the tray when the game ends
        }
        return plan;
    }

    // ---------- Xbox button ----------

    private async Task GuideLoop()
    {
        try
        {
            TimeSpan? lastError = null;
            int? pressedOn = null;   // the Xbox-style slot the press came from (a hold fires after the button is up)
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    if (_splashUp && ReadNav().HasFlag(Core.Input.NavButtons.Back))
                    {
                        _splashUp = false;
                        _ = _ui.BeginInvoke(CloseSplashByController);
                    }
                    Core.Input.GuideReading guide = ReadGuide();
                    if (guide.Down)
                    {
                        pressedOn = guide.XInputSlot;
                    }
                    GuideEvent e = _guide.Update(guide.Down, Now, detectHold: _settings.Actions.UsesHold);
                    if (e != GuideEvent.None && !Paused)
                    {
                        HurryChecks(checkNow: true);   // the TV may be about to change (or be woken)
                        ActionPlan plan = await _ui.InvokeAsync(() => RunTrigger(e == GuideEvent.Held ? ActionTrigger.XboxButtonHeld : ActionTrigger.XboxButton));
                        if (plan.DoesSomething && _settings.Controller.RumbleOnButton && pressedOn is int slot && !_preview)
                        {
                            _pads.Rumble(slot, RumbleTime);   // "got it", felt without looking at a screen
                        }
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

    private void OnDisplayChanged(object? sender, EventArgs e) => _ui.BeginInvoke(() =>   // system-events thread
    {
        _deskBounds = null;
        InvalidateSnap();
    });

    // ---------- first-run setup ----------

    /// <summary>The user postponed the first-run setup ("Set up later").</summary>
    public bool SetupPostponed => _stateStore.Load().Value.SetupPostponed;

    public void PostponeSetup() => SetSetupPostponed(true);

    /// <summary>Setup finished (settings saved): no longer a first run.</summary>
    public void SetupFinished()
    {
        FirstRun = false;
        SetSetupPostponed(false);
        _log.Write("setup finished");
    }

    private void SetSetupPostponed(bool value)
    {
        bool changed = false;
        Remember(s =>
        {
            changed = s.SetupPostponed != value;
            return s with { SetupPostponed = value };
        });
        if (changed)
        {
            _log.Write(value ? "setup postponed" : "setup no longer postponed");
        }
    }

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
        Remember(s => s with { Placements = _placements.ExportPrograms(), SoundOnTv = [.. _soundOnTv.Order(StringComparer.Ordinal)] });
    }

    /// <summary>Changes what the app remembers (state.json). When the file can't be written it is only forgotten.</summary>
    private void Remember(Func<AppState, AppState> change)
    {
        if (!_stateStore.Update(change))
        {
            _log.Write("couldn't save state.json (in use by another program, or the disk is full)");
        }
    }

    // ---------- helpers ----------

    private void LoadGameFolders()
    {
        try
        {
            IReadOnlyList<string> found = _settings.Games.AutoDetect ? GameFolderFinder.Find() : [];
            var catalog = new GameCatalog(found.Concat(_settings.Games.ExtraFolders), _settings.Games.IgnoredExes, _settings.Games.LauncherExes);
            _ui.Invoke(() =>
            {
                _rules = new WindowRules(catalog);
                _launchers = new GameLaunchers(_settings.Games.LauncherExes);
            });
            _log.Write($"game folders: {catalog.Roots.Count}");
        }
#pragma warning disable CA1031 // keep running with no game folders rather than crash
        catch (Exception e)
#pragma warning restore CA1031
        {
            _log.Write("couldn't read game folders: " + e.Message);
        }
    }

    private ScreenLayout Layout() => ScreenReader.Read().ToLayout(_settings.Tv.ScreenId, DeskMainId);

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
        StopSessionWatch();
        if (!_preview)
        {
            RestoreDisplayOptions("exit");
        }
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
        _hidPads.Dispose();
        CloseQuestions();
        _splash?.CloseForGood();
        _stop.Dispose();
        _checkNow.Dispose();
        StopAdbIfAsked();
    }

    /// <summary>adb leaves its background service running after "adb connect": stopped on exit unless the user wants
    /// it kept. Other programs share that one service (scrcpy, Android Studio): while one of them has a device
    /// connected, only the app's own TV connection is ended.</summary>
    private void StopAdbIfAsked()
    {
        TvSettings tv = _settings.Tv;
        if (tv.Detection != TvDetection.AndroidTvAdb || !tv.StopAdbOnExit || _preview || SafeProcess.CheckExe(tv.AdbPath) is not null)
        {
            return;
        }
        TimeSpan limit = TimeSpan.FromSeconds(5);
        string? ours = (_detector as AndroidTvAdbDetector)?.Target;
        if (ours is not null)
        {
            SafeProcess.Run(tv.AdbPath, ["disconnect", ours], limit);
        }
        ProcessResult devices = SafeProcess.Run(tv.AdbPath, ["devices"], limit);
        int others = devices.TimedOut ? 1 : Core.Tv.AdbTvOutput.DeviceSerials(devices.Output)
            .Count(s => !string.Equals(s, ours, StringComparison.OrdinalIgnoreCase));
        if (others > 0)
        {
            _log.Write($"adb's background service left running: another program uses it ({others} device(s) connected)");
            return;
        }
        ProcessResult r = SafeProcess.Run(tv.AdbPath, ["kill-server"], limit);
        _log.Write(r.ExitCode == 0 ? "adb's background service stopped" : $"couldn't stop adb's background service ({r.ExitCode})");
    }
}
