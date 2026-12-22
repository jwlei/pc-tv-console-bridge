using System.Windows;
using System.Windows.Threading;
using PcTvConsoleBridge.App.Ui;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Input;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform;
using PcTvConsoleBridge.Platform.Processes;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Disposed in OnExit, the WPF app's end of life.")]
public partial class App : Application
{
    // Static: lives exactly as long as the process; released in OnExit.
    private static Mutex? _singleInstance;

    private RollingLog? _log;
    private BridgeController? _controller;
    private TrayIcon? _tray;
    private Hotkeys? _hotkeys;
    private ToastWindow? _toast;
    private string _language = "";
    private (Version Version, string Url)? _update;
    private System.Windows.Threading.DispatcherTimer? _updateTimer;
    private ControllerNavigator? _navigator;
    private TrayMenuWindow? _menu;
    private SettingsWindow? _settingsWindow;
    private AppPaths? _paths;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _paths = AppPaths.ForCurrentUser();

        // Command-line modes run next to a live copy without touching it, then exit.
        if (e.Args.Contains("--selftest", StringComparer.OrdinalIgnoreCase))
        {
            ConsoleOutput.AttachToParentIfNeeded();
            Console.WriteLine();
            Console.Write(SelfTest.Run(_paths));
            Shutdown(0);
            return;
        }
        int report = Array.FindIndex(e.Args, a => a.Equals("--bug-report", StringComparison.OrdinalIgnoreCase));
        if (report >= 0 && report + 1 < e.Args.Length)
        {
            ConsoleOutput.AttachToParentIfNeeded();
            Console.WriteLine();
            Console.WriteLine(SupportTools.SaveBugReport(_paths, SettingsStore.Open(_paths.SettingsFile).Load().Value,
                System.IO.Path.GetFullPath(e.Args[report + 1])));
            Shutdown(0);
            return;
        }
        int sheet = Array.FindIndex(e.Args, a => a.Equals("--icon-sheet", StringComparison.OrdinalIgnoreCase));
        if (sheet >= 0 && sheet + 1 < e.Args.Length)
        {
            IconSheet.Save(System.IO.Path.GetFullPath(e.Args[sheet + 1]));
            Shutdown(0);
            return;
        }
        int strings = Array.FindIndex(e.Args, a => a.Equals("--export-strings", StringComparison.OrdinalIgnoreCase));
        if (strings >= 0 && strings + 1 < e.Args.Length)
        {
            // Every window is drawn offscreen, so every text is seen once; then they are written for translators.
            Languages.Load(_paths, e.Args.SkipWhile(a => !a.Equals("--language", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault() ?? "");
            UiSnapshots.Save(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pctv-strings-" + Guid.NewGuid().ToString("N")), Resources);
            System.IO.File.WriteAllText(System.IO.Path.GetFullPath(e.Args[strings + 1]), Core.Localization.Template());
            Shutdown(0);
            return;
        }
        int render = Array.FindIndex(e.Args, a => a.Equals("--render-ui", StringComparison.OrdinalIgnoreCase));
        if (render >= 0 && render + 1 < e.Args.Length)
        {
            Languages.Load(_paths, e.Args.SkipWhile(a => !a.Equals("--language", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault() ?? "en");
            UiSnapshots.Save(System.IO.Path.GetFullPath(e.Args[render + 1]), Resources);
            Shutdown(0);
            return;
        }
        int import = Array.FindIndex(e.Args, a => a.Equals("--import-legacy", StringComparison.OrdinalIgnoreCase));
        if (import >= 0 && import + 1 < e.Args.Length)
        {
            ConsoleOutput.AttachToParentIfNeeded();
            Console.WriteLine();
            Console.WriteLine(ImportLegacy(_paths, e.Args[import + 1]));
            Shutdown(0);
            return;
        }
        if (e.Args.Contains("--splash-test", StringComparer.OrdinalIgnoreCase))
        {
            ConsoleOutput.AttachToParentIfNeeded();
            Console.WriteLine();
            Console.WriteLine(SplashTest());
            return;   // shuts down by itself after 8 s
        }
        if (e.Args.Contains("--sound-test", StringComparer.OrdinalIgnoreCase))
        {
            ConsoleOutput.AttachToParentIfNeeded();
            Console.WriteLine();
            string result = SelfTest.RunSoundTest(_paths);
            Console.Write(result);
            Shutdown(result.Contains("Result: OK", StringComparison.Ordinal) ? 0 : 1);
            return;
        }

        if (e.Args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase))
        {
            // Close the running copy, then take back every change the app made (see UndoChanges).
            ConsoleOutput.AttachToParentIfNeeded();
            CloseRunningCopy();
            bool keepSettings = e.Args.Contains("--keep-settings", StringComparer.OrdinalIgnoreCase);
            bool keepSound = e.Args.Contains("--keep-sound", StringComparer.OrdinalIgnoreCase);
            Console.WriteLine();
            foreach (string line in UndoChanges.Run(_paths, resetSound: !keepSound, deleteData: !keepSettings))
            {
                Console.WriteLine(line);
            }
            Console.WriteLine($"To finish, delete the program file: {Environment.ProcessPath}");
            Shutdown(0);
            return;
        }
        if (e.Args.Contains("--exit", StringComparer.OrdinalIgnoreCase))
        {
            CloseRunningCopy();
            Shutdown(0);
            return;
        }

        // One copy per user session. A second start opens the running copy's Settings, then exits; another version
        // (a downloaded update) offers to take over.
        _singleInstance = new Mutex(initiallyOwned: true, AppIdentity.SingleInstanceMutexName, out bool isFirst);
        if (!isFirst)
        {
            _singleInstance.Dispose();
            _singleInstance = null;
            if (!TakeOver())
            {
                Signal(AppIdentity.OpenSettingsEventName);
                Shutdown();
                return;
            }
        }

        _log = new RollingLog(_paths.LogFile);
        _log.Write($"--- PlayBridge {typeof(App).Assembly.GetName().Version} starting");
        HookCrashLogging(_log);

        _toast = new ToastWindow();
        bool preview = e.Args.Contains("--preview", StringComparer.OrdinalIgnoreCase);
        _controller = new BridgeController(_paths, _log, Dispatcher, Notify, preview);
        _controller.Start();
        Languages.Load(_paths, _controller.Settings.General.Language);
        Theme.Apply(Resources, _controller.Settings.Appearance);
        _tray = new TrayIcon(_controller.Settings.Appearance, ToggleMenu, () =>
        {
            _menu?.Close();
            OpenSettings("General");
        });
        _controller.ChangeSettingsVia = ChangeSettings;
        _controller.Changed += (_, _) => _tray.Update(_controller.TvMode, TrayTooltip(_controller));
        _tray.Update(_controller.TvMode, TrayTooltip(_controller));
        RegisterHotkeys();
        StartUpdateChecks();
        _navigator = new ControllerNavigator(() => _controller?.ReadNav() ?? Core.Input.NavButtons.None,
            () => _controller is not null && !_controller.GameRunningNow());
        _controller.SettingsApplied += (_, s) => OnSettingsApplied(s);
        ListenForSignals();
        bool setupLater = _controller.FirstRun && !preview && _controller.SetupPostponed;
        if (_controller.FirstRun && !preview && !setupLater)
        {
            RunSetup();
        }
        Notify("Running", preview
            ? "Preview: watching the TV and logging what it would do, without moving or starting anything."
            : setupLater ? "Setup isn't finished yet: tray icon → Set up… whenever you're ready."
            : "Watching the TV. Games, their sound and your console home follow it.", NotifyKind.Info);
    }

    /// <summary>The tray icon's tooltip, in the chosen language: "PlayBridge / TV mode: on / TV is showing the PC".</summary>
    private static string TrayTooltip(BridgeController c) =>
        $"PlayBridge\n{Core.Localization.Tr(c.TvMode ? "TV mode: on" : "TV mode: off")}\n{Core.Localization.Tr(c.Status)}";

    /// <summary>Another version is running from another file: asks which one to use. True when the running copy has
    /// closed and this one goes on starting.</summary>
    private bool TakeOver()
    {
        AppCopy? own = AppCopies.Own(), running = AppCopies.Other();
        if (!SecondStart.IsOtherVersion(own, running))
        {
            return false;
        }
        // The settings file isn't read before the answer: reading it upgrades it, and the running copy may stay.
        Languages.Load(_paths!, "");
        Theme.Apply(Resources, new AppearanceSettings());
        string mine = own!.Version.ToString(3), theirs = running!.Version.ToString(3);
        bool switchOver = false;
        new PromptWindow($"Switch to version {mine}?",
            $"Version {theirs} is running from {running.ExePath}." +
            $"\n\nYou started version {mine} from {own.ExePath}.{(own.Version < running.Version ? " It is older than the running one." : "")}" +
            "\n\nSwitching closes the running one and keeps your settings. Windows then starts the new file, so keep it in a folder that stays.",
            [("Switch", () => switchOver = true), ($"Keep {theirs}", () => { })]).ShowOver(null);
        if (!switchOver)
        {
            return false;
        }
        CloseRunningCopy();
        _singleInstance = new Mutex(initiallyOwned: true, AppIdentity.SingleInstanceMutexName, out bool isFirst);
        if (!isFirst)
        {
            _singleInstance.Dispose();
            _singleInstance = null;
        }
        return isFirst;
    }

    /// <summary>Tells the running copy to close cleanly (e.g. before an update or uninstall) and waits until it has.</summary>
    private static void CloseRunningCopy()
    {
        bool signalled = Signal(AppIdentity.ExitEventName);
        using (var m = new Mutex(false, AppIdentity.SingleInstanceMutexName))
        {
            try
            {
                if (signalled && m.WaitOne(TimeSpan.FromSeconds(15)))
                {
                    m.ReleaseMutex();
                }
            }
            catch (AbandonedMutexException)
            {
            }
        }
        // The mutex is released just before the process ends: also wait for the process, so its exe is free to replace.
        AppCopies.WaitUntilClosed(TimeSpan.FromSeconds(10));
    }

    /// <summary>Signals from a second start or from "--exit" (named events, this user session only, no data).</summary>
    private void ListenForSignals()
    {
        var open = new EventWaitHandle(false, EventResetMode.AutoReset, AppIdentity.OpenSettingsEventName);
        var exit = new EventWaitHandle(false, EventResetMode.AutoReset, AppIdentity.ExitEventName);
        var thread = new Thread(() =>
        {
            WaitHandle[] handles = [open, exit];
            while (true)
            {
                int which = WaitHandle.WaitAny(handles);
                if (which == 0)
                {
                    Dispatcher.BeginInvoke(() => OpenSettings("General"));
                }
                else
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        _log?.Write("exit (asked by --exit)");
                        Shutdown();
                    });
                    return;
                }
            }
        }) { IsBackground = true, Name = "signals" };
        thread.Start();
    }

    /// <summary>Sets a named event if the running copy created it. False when no copy is running.</summary>
    private static bool Signal(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(name, out EventWaitHandle? handle))
        {
            return false;
        }
        using (handle)
        {
            return handle.Set();
        }
    }

    private void RegisterHotkeys()
    {
        _hotkeys = new Hotkeys();
        var wanted = new (string Name, string Text, Action Action)[]
        {
            ("TV mode", _controller!.Settings.General.ToggleTvModeHotkey, _controller.ToggleTvModeByHand),
            ("Mouse lock", _controller.Settings.General.MouseLockHotkey, _controller.ToggleMouseLock),
            ("Move window", _controller.Settings.General.MoveWindowHotkey, _controller.MoveActiveWindow),
        };
        var busy = new List<string>();
        foreach ((string name, string text, Action action) in wanted)
        {
            if (Hotkey.Parse(text) is not Hotkey key)
            {
                continue;
            }
            if (_hotkeys.Register(key, action))
            {
                _log!.Write($"hotkey {key.Text}: {name}");
            }
            else
            {
                busy.Add(key.Display);
                _log!.Write($"hotkey {key.Text} ({name}) is used by another program");
            }
        }
        if (busy.Count > 0)
        {
            Notify("Hotkey in use", $"{string.Join(", ", busy)} {(busy.Count == 1 ? "is" : "are")} used by another program. Use the tray menu meanwhile.", NotifyKind.Warning);
        }
    }

    /// <summary>"--import-legacy <tv-mode.ini>": carries the old script's window spots and sound routes over.</summary>
    private static string ImportLegacy(AppPaths paths, string iniPath)
    {
        string full = System.IO.Path.GetFullPath(iniPath);
        if (!System.IO.File.Exists(full))
        {
            return "Not found: " + full;
        }
        var store = new JsonFileStore<AppState>(paths.StateFile);
        AppState before = store.Load().Value;
        AppState after = LegacyImport.Merge(before, System.IO.File.ReadAllText(full));
        store.Save(after);
        return $"Imported into {paths.StateFile}: {after.Placements.Count - before.Placements.Count} window spot(s), " +
               $"{after.SoundOnTv.Count - before.SoundOnTv.Count} sound route(s).";
    }

    /// <summary>"--splash-test": the loading screen on the TV for 8 s, and where Windows actually put it.</summary>
    private string SplashTest()
    {
        AppSettings settings = SettingsStore.Open(_paths!.SettingsFile).Load().Value;
        Theme.Apply(Resources, settings.Appearance);
        ScreenSnapshot screens = ScreenReader.Read();
        if (screens.ToLayout(settings.Tv.ScreenId, settings.Desk.MainScreenId).Tv is not DisplayScreen tv)
        {
            Shutdown(1);
            return "Splash test: the TV screen isn't connected (or not set).";
        }
        var splash = new TvSplashWindow();
        bool exact = splash.ShowOn(tv.Bounds, "Let's play", "Splash test (8 s)", progress: true);
        (int w, int h) = WindowPlacement.PixelSize(splash);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        timer.Tick += (_, _) => Shutdown(0);
        timer.Start();
        string scales = string.Join(", ", screens.Screens.Select(s => $"{s.Screen.HardwareId} {s.ScalePercent} %"));
        return $"Splash test: wanted {tv.Bounds.Width}x{tv.Bounds.Height} at {tv.Bounds.Left},{tv.Bounds.Top}; got {w}x{h} " +
               $"({(exact ? "exact" : "NOT exact: hidden")}). Screen scaling: {scales}.";
    }

    private void ToggleMenu()
    {
        if (_menu is not null)
        {
            _menu.Close();
            return;
        }
        BridgeController c = _controller!;
        string logFile = _paths!.LogFile;
        MenuEntry[] setup = c.FirstRun ? [new("Set up…", RunSetup, Hint: "Finish the first-time setup"), MenuEntry.Divider] : [];
        MenuEntry[] update = _update is { } u ? [new($"Get version {u.Version}…", () => OpenReleasePage(u.Url), Hint: "Opens the download page"), MenuEntry.Divider] : [];
        MenuEntry[] entries =
        [
            .. setup,
            .. update,
            new("TV mode", c.ToggleTvModeByHand, c.TvMode, Hint: Hotkey.Parse(c.Settings.General.ToggleTvModeHotkey)?.Display),
            new("Mouse lock", c.ToggleMouseLock, c.MouseLock, Hint: Hotkey.Parse(c.Settings.General.MouseLockHotkey)?.Display),
            new("Keep TV game active", () => ChangeSettings(s => s with { Controller = s.Controller with { KeepTvGameActive = !s.Controller.KeepTvGameActive } }),
                c.Settings.Controller.KeepTvGameActive),
            new("Sound follows windows", () => ChangeSettings(s => s with { Sound = s.Sound with { FollowWindows = !s.Sound.FollowWindows } }),
                c.Settings.Sound.FollowWindows),
            new("Pause", c.TogglePause, c.PausedByHand, Hint: "Stop watching for now (e.g. while streaming)"),
            MenuEntry.Divider,
            new("Open log", () => SafeProcess.Start(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"), [logFile])),
            new("Settings…", () => OpenSettings("General"), Hint: "Or double-click the tray icon"),
            new("Report a bug…", () => OpenSettings("Report a bug")),
            MenuEntry.Divider,
            new("Exit", ExitApp),
        ];
        _menu = new TrayMenuWindow(c.Paused ? c.Status : $"TV mode {(c.TvMode ? "on" : "off")} · {c.StatusWithAge}", entries, c.LastDecision);
        _menu.Closed += (_, _) => _menu = null;
        _menu.Show();
    }

    /// <summary>A quick change (tray menu, an answered question): through the open Settings window's draft if there is one,
    /// so the two never overwrite each other; else applied directly, and noted in an open setup's draft (it saves all of
    /// it at Finish).</summary>
    private void ChangeSettings(Func<AppSettings, AppSettings> change)
    {
        if (_settingsDraft is not null)
        {
            _settingsDraft.Update(change);
            return;
        }
        _controller!.ApplySettings(change(_controller.Settings));
        _setupDraft?.Update(change);
    }

    private SettingsDraft? _settingsDraft;
    private SettingsDraft? _setupDraft;

    private void OpenSettings(string page)
    {
        if (_setup is not null)
        {
            _setup.Activate();   // one at a time: the setup would overwrite what is changed here when it finishes
            return;
        }
        if (_settingsWindow is not null)
        {
            _settingsWindow.ShowPage(page);
            _settingsWindow.Activate();
            return;
        }
        BridgeController c = _controller!;
        _settingsDraft = new SettingsDraft(c.Settings);
        _settingsWindow = new SettingsWindow(SettingsPages(_settingsDraft, page => _settingsWindow?.ShowPage(page)), page, _settingsDraft, c.ApplySettings,
            // The TV and Sound pages list, identify and learn the TV's screen and sound output: it stays connected there.
            pageShowing: name => c.KeepTvConnected("settings", name is "TV" or "Sound"));
        _settingsWindow.Icon = TrayIcon.WindowIcon(c.Settings.Appearance);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            _settingsDraft = null;
            c.KeepTvConnected("settings", false);
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    /// <summary>All settings pages over one draft, in the order shown (most used first). Pages are created fresh
    /// when opened.</summary>
    private SettingsPage[] SettingsPages(SettingsDraft d, Action<string> go) =>
    [
        new("General", ["Hotkeys:"], () => new Ui.Pages.GeneralPage(d, RunSetup, UndoAllAndExit)),
        new("Behaviour", ["Actions:", "Behaviour:"], () => new Ui.Pages.BehaviourPage(d, () => _controller?.ForgetFullResolutionAnswers())),
        new("Games", ["Games:"], () => new Ui.Pages.GamesPage(d)),
        new("TV", ["TV:"], () => new Ui.Pages.TvPage(d)),
        new("Sound", ["Sound:"], () => new Ui.Pages.SoundPage(d)),
        new("Console home", ["Launcher:"], () => new Ui.Pages.ConsoleHomePage(d)),
        new("Controller", [], () => new Ui.Pages.ControllerPage(d, () => go("Behaviour"))),
        new("Appearance", ["Appearance:"], () => Ui.Pages.LoadingScreensPage.WithAppearance(
            new AppearancePage(d.Current.Appearance, a => d.Update(s => s with { Appearance = a }),
                a => Notify("Test notification", "This is how notifications look with your theme.", NotifyKind.Info, a, force: true)),
            new Ui.Pages.LoadingScreensPage(d))),
        new("Report a bug", [], () => new Ui.Pages.ReportBugPage(d, _paths!, new Ui.Pages.SupportCallbacks(
            path => SupportTools.Export(_paths!, path),
            path =>
            {
                (AppSettings? imported, string message) = SupportTools.Import(path);
                if (imported is null)
                {
                    return message;
                }
                IReadOnlyList<string> programs = ImportedPrograms.NewIn(imported, d.Current);
                if (programs.Count > 0 && !AskToImport(programs))
                {
                    return "Not imported: nothing was changed.";
                }
                d.Update(_ => imported);   // the Settings window saves and applies it
                _log?.Write("settings imported");
                return message;
            },
            path => Task.Run(() => SupportTools.SaveBugReport(_paths!, d.Current, path)))), AtBottom: true),
    ];


    /// <summary>A settings file from someone else can name any program, so the user sees which ones it would start.</summary>
    private bool AskToImport(IReadOnlyList<string> programs)
    {
        bool import = false;
        new PromptWindow("Start these programs?",
            "With the imported settings, PlayBridge starts:\n\n" + string.Join("\n\n", programs.Select(p => "• " + p)) +
            "\n\nImport the file only if you know these programs, or made the file yourself.",
            [("Don't import", () => { }), ("Import", () => import = true)]).ShowOver(_settingsWindow!);
        return import;
    }

    /// <summary>New settings were applied: theme, tray icon and hotkeys follow at once.</summary>
    private void OnSettingsApplied(AppSettings s)
    {
        if (s.General.Language != _language)
        {
            _language = s.General.Language;
            Languages.Load(_paths!, s.General.Language);   // windows opened from now on use it
        }
        Theme.Apply(Resources, s.Appearance);
        _tray?.Apply(s.Appearance);
        if (_settingsWindow is not null)
        {
            _settingsWindow.Icon = TrayIcon.WindowIcon(s.Appearance);
        }
        _hotkeys?.Dispose();
        RegisterHotkeys();
    }

    private SetupWindow? _setup;

    /// <summary>The first-run setup (also from Settings → General). Saves only when finished.</summary>
    private void RunSetup()
    {
        if (_setup is not null)
        {
            _setup.Activate();
            return;
        }
        _settingsWindow?.Close();
        BridgeController c = _controller!;
        c.KeepTvConnected("setup", true);
        var draft = new SettingsDraft(SetupWindow.WithGuesses(c.Settings));
        _setupDraft = draft;
        _setup = new SetupWindow(draft, () => c.Settings, _paths!,
            save: s =>
            {
                if (!c.ApplySettings(s))
                {
                    return false;
                }
                c.SetupFinished();
                return true;
            },
            later: () =>
            {
                if (c.FirstRun)
                {
                    c.PostponeSetup();
                    Notify("Setup postponed", "Start it whenever you like: tray icon → Set up…, or Settings → General.", NotifyKind.Info);
                }
            });
        _setup.Icon = TrayIcon.WindowIcon(c.Settings.Appearance);
        _setup.Closed += (_, _) =>
        {
            _setup = null;
            _setupDraft = null;
            c.KeepTvConnected("setup", false);
        };
        _setup.Show();
        _setup.Activate();
    }

    private void Notify(string title, string body, NotifyKind kind) => Notify(title, body, kind, null, force: false);

    private void Notify(string title, string body, NotifyKind kind, AppearanceSettings? appearance, bool force)
    {
        if (_toast is null || (!force && _controller?.Settings.General.ShowNotifications == false))
        {
            return;
        }
        AppearanceSettings a = appearance ?? _controller?.Settings.Appearance ?? new AppearanceSettings();
        _toast.ShowMessage(Core.Localization.Tr(title), Core.Localization.Tr(body), Theme.ToMedia(ThemePalette.For(a, kind).Hex),
            () => NotificationArea(a), NotificationSizes.Scale(a.NotificationSize), a.NotificationPosition);
    }

    /// <summary>The work area notifications go on: the chosen screen, the one with the mouse, or the desk screen.</summary>
    private ScreenRect NotificationArea(AppearanceSettings a)
    {
        ScreenSnapshot screens = ScreenReader.Read();
        if (a.NotificationScreen == NotificationPlacement.FollowMouse)
        {
            (int x, int y) = WindowPlacement.Cursor();
            return WindowPlacement.WorkAreaAt(x, y);
        }
        if (a.NotificationScreen.Length > 0 && screens.Screens.FirstOrDefault(s =>
                string.Equals(s.Screen.HardwareId, a.NotificationScreen, StringComparison.OrdinalIgnoreCase)) is { } chosen)
        {
            return chosen.Screen.WorkArea;
        }
        ScreenLayout layout = screens.ToLayout(_controller?.Settings.Tv.ScreenId ?? "", _controller?.DeskMainScreenId);
        return layout.DeskMain?.WorkArea ?? WindowPlacement.WorkAreaAt(0, 0);
    }

    /// <summary>Settings → General → "Undo all changes": stop everything, take the changes back, show what was done,
    /// then exit. Nothing is logged afterwards when the settings and logs were deleted.</summary>
    private void UndoAllAndExit(bool resetSound, bool deleteData)
    {
        _log?.Write($"undo all changes (sound reset: {resetSound}, delete settings and logs: {deleteData})");
        _settingsWindow?.Close();
        _setup?.Close();
        _hotkeys?.Dispose();
        _hotkeys = null;
        _controller?.Dispose();
        _controller = null;
        _tray?.Dispose();
        _tray = null;
        IReadOnlyList<string> report = UndoChanges.Run(_paths!, resetSound, deleteData);
        if (!deleteData)
        {
            _log?.Write("undone: " + UndoChanges.Summary(report));
        }
        var done = new PromptWindow("Changes undone",
            string.Join("\n", report.Select(l => "• " + l)) +
            $"\n\nTo remove the app completely, delete the program file: {Environment.ProcessPath}",
            [("Close", () => { })], noAnswer: null);
        done.Closed += (_, _) => Shutdown();
        done.ShowAt(WindowPlacement.WorkAreaAt(0, 0));
        done.Activate();
    }

    /// <summary>Opt-in: once now (after a minute) and once a day.</summary>
    private void StartUpdateChecks()
    {
        _updateTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(24);
            if (_controller?.Settings.General.CheckForUpdates != true || _update is not null)
            {
                return;
            }
            if (await SupportTools.CheckForUpdateAsync(CancellationToken.None) is { } found)
            {
                _update = found;
                _log?.Write($"a newer version is available: {found.Version}");
                Notify($"Version {found.Version} is available", "Tray menu → Get version… opens the download page.", NotifyKind.Info);
            }
        };
        _updateTimer.Start();
    }

    private static void OpenReleasePage(string url)
    {
        if (url.StartsWith(Core.Diagnostics.UpdateCheck.ReleasesPage, StringComparison.Ordinal))
        {
            using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
    }

    private void ExitApp()
    {
        _log?.Write("exit (from the tray menu)");
        Shutdown();
    }

    private void HookCrashLogging(RollingLog log)
    {
        DispatcherUnhandledException += (_, e) =>
        {
            log.Write("ERROR (kept running): " + e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Write("FATAL: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Write("ERROR in background task: " + e.Exception.InnerException?.Message);
            e.SetObserved();
        };
        WindowEvents.UnhandledInCallback += (_, e) => log.Write("ERROR in window event: " + e.Message);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _updateTimer?.Stop();
        _navigator?.Dispose();
        _hotkeys?.Dispose();
        _controller?.Dispose();
        _tray?.Dispose();
        _toast?.CloseForGood();
        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }
        base.OnExit(e);
    }
}
