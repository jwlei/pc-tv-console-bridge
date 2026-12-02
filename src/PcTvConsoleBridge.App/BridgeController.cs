using System.Windows.Threading;
using Microsoft.Win32;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Games;
using PcTvConsoleBridge.Platform.Input;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Tv;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>
/// The app's brain at run time: checks the TV every 3 s and the Xbox button ~10× a second (both off the UI thread),
/// applies the Core rules on the UI thread, and keeps TV mode, mouse lock and the toggles.
/// Phase 3 ("preview"): window, sound and console-home actions are only logged as "[preview] would …"; the
/// legacy script still does them. They become real in phase 4.
/// </summary>
internal sealed class BridgeController : IDisposable
{
    private static readonly TimeSpan PresenceInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan GuideInterval = TimeSpan.FromMilliseconds(100);

    private readonly RollingLog _log;
    private readonly Dispatcher _ui;
    private readonly Action<string, string, NotifyKind> _notify;
    private readonly JsonFileStore<AppSettings> _settingsStore;
    private readonly Controllers _pads = new();
    private readonly WindowReader _windows = new();
    private readonly GuideButtonTracker _guide = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly DispatcherTimer _mouseTimer;

    private AppSettings _settings = new();
    private WindowRules _rules = new(new GameCatalog([]));
    private TvPresenceMachine _machine = new();
    private ITvDetector _detector = new ManualDetector();
    private TvObservation? _last;
    private TimeSpan? _lastAnswerAt;
    private string _status = "Checking the TV…";
    private ScreenRect? _deskBounds;

    public BridgeController(AppPaths paths, RollingLog log, Dispatcher ui, Action<string, string, NotifyKind> notify)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _log = log;
        _ui = ui;
        _notify = notify;
        _settingsStore = new JsonFileStore<AppSettings>(paths.SettingsFile);
        _mouseTimer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = GuideInterval };
        _mouseTimer.Tick += (_, _) => EnforceMouseLock();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    public event EventHandler? Changed;

    public AppSettings Settings => _settings;
    public bool TvMode { get; private set; }
    public bool MouseLock { get; private set; }

    /// <summary>One line for the tray: what the TV is doing.</summary>
    public string Status => _status;

    private static TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64);

    public void Start()
    {
        (AppSettings settings, LoadOutcome outcome) = _settingsStore.Load();
        _settings = settings;
        _log.Write($"settings {outcome.ToString().ToLowerInvariant()} ({_settingsStore.Path})");
        IReadOnlyList<string> problems = SettingsValidator.Validate(settings);
        foreach (string p in problems)
        {
            _log.Write("settings problem: " + p);
        }

        _machine = new TvPresenceMachine(new TvPresenceOptions { OffDelay = TimeSpan.FromSeconds(settings.Tv.OffDelaySeconds) });
        bool canDetect = settings.Tv.Detection != TvDetection.Manual && problems.Count == 0;
        _detector = canDetect ? TvDetectors.Create(settings.Tv) : new ManualDetector();
        _status = canDetect ? "Checking the TV…" : settings.Tv.Detection == TvDetection.Manual
            ? "Manual mode: TV mode switches only by hand"
            : "TV detection is off until the settings are fixed";

        _ = Task.Run(LoadGameFolders);
        if (canDetect)
        {
            _ = Task.Run(PresenceLoop);
        }
        if (_pads.CanReadGuide)
        {
            _ = Task.Run(GuideLoop);
        }
        _log.Write($"started: detection {settings.Tv.Detection}, launcher {settings.Launcher.Kind}, Xbox button {(_pads.CanReadGuide ? "on" : "unavailable")}");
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
        ScreenLayout layout = Layout();
        if (on)
        {
            _notify("TV mode on", layout.Tv is null
                ? "Windows doesn't see the TV right now, so games stay at the desk."
                : "Games from your libraries go to the TV.", NotifyKind.On);
        }
        else
        {
            IReadOnlyList<WindowInfo> all = _windows.ReadAll(ScreenReader.Read());
            var back = WindowRules.WindowsToReturnToDesk(all, layout, IsConsoleHomeMain).ToList();
            if (back.Count > 0)
            {
                Would($"move {back.Count} window(s) back to the desk: {string.Join(", ", back.Select(w => w.ExeName).Distinct())}");
            }
            Would("send all sound back to the desk");
            _notify("TV mode off", $"{Capitalize(reason)}. Games and their sound stay at your desk.", NotifyKind.Off);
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
        if (d.TurnTvModeOn)
        {
            SetTvMode(true, "TV switched to the PC");
        }
        if (d.SwitchedToPc)
        {
            OnSwitchedToPc();
        }
        if (d.TurnTvModeOff is TvModeOffReason off)
        {
            SetTvMode(false, off == TvModeOffReason.TvTurnedOff ? "the TV is off" : "the TV left the PC input");
            Would("close the console home to the tray (unless a game is running)");
        }
        if (statusChanged && d.IsNothing)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnSwitchedToPc()
    {
        if (_settings.Launcher.Kind == LauncherKind.None || !_settings.Launcher.OpenOnSwitchToPc)
        {
            return;
        }
        bool controller = _pads.AnyConnected();
        bool gameOnTv = _rules.IsGameOnTv(_windows.ReadAll(ScreenReader.Read()), Layout());
        if (ConsoleHomeRules.OpenOnSwitchToPc(controller, gameOnTv, _settings.Launcher.RequireController))
        {
            Would($"open {_settings.Launcher.Kind} on the TV (switched to the PC, controller on, no game on the TV)");
        }
        else
        {
            _log.Write($"switched to the PC: console home not opened ({(gameOnTv ? "a game is on the TV" : "no controller connected")})");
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
                    if (_guide.Update(_pads.IsGuideDown(Now), Now))
                    {
                        await _ui.InvokeAsync(OnGuidePressed);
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

    private void OnGuidePressed()
    {
        if (!_settings.Controller.GuideButtonOpensHome)
        {
            return;
        }
        bool manual = _settings.Tv.Detection == TvDetection.Manual;
        bool tvAnswers = manual || (_last?.Answers == true && _lastAnswerAt is TimeSpan at && Now - at < TimeSpan.FromSeconds(10));
        bool gameRunning = _rules.IsGameRunning(_windows.ReadAll(ScreenReader.Read()));
        GuideDecision d = ConsoleHomeRules.OnGuidePressed(TvMode, () => tvAnswers, gameRunning);
        _log.Write("Xbox button: " + d.Reason);
        if (d.TurnTvModeOn)
        {
            SetTvMode(true, "Xbox button");
        }
        if (d.OpenConsoleHome && _settings.Launcher.Kind != LauncherKind.None)
        {
            Would($"bring {_settings.Launcher.Kind} to the front on the TV");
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

    public void ToggleKeepTvGameActive() =>
        SaveSettings(_settings with { Controller = _settings.Controller with { KeepTvGameActive = !_settings.Controller.KeepTvGameActive } },
            $"keep TV game active {(!_settings.Controller.KeepTvGameActive ? "on" : "off")}");

    public void ToggleSoundFollows() =>
        SaveSettings(_settings with { Sound = _settings.Sound with { FollowWindows = !_settings.Sound.FollowWindows } },
            $"sound follows windows {(!_settings.Sound.FollowWindows ? "on" : "off")}");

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

    /// <summary>Phase 4 replaces this with the launcher profile's own check.</summary>
    private static bool IsConsoleHomeMain(WindowInfo w) =>
        w.ExeName == "playnite.fullscreenapp.exe" && w.Title == "Playnite";

    private void Would(string action) => _log.Write("[preview] would " + action);

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _stop.Cancel();
        _mouseTimer.Stop();
        if (MouseLock)
        {
            CursorClip.Release();
        }
        _stop.Dispose();
    }
}
