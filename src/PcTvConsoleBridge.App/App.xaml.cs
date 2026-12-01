using System.Windows;
using System.Windows.Threading;
using PcTvConsoleBridge.App.Ui;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Input;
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
    private TrayMenuWindow? _menu;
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
        if (e.Args.Contains("--sound-test", StringComparer.OrdinalIgnoreCase))
        {
            ConsoleOutput.AttachToParentIfNeeded();
            Console.WriteLine();
            string result = SelfTest.RunSoundTest(_paths);
            Console.Write(result);
            Shutdown(result.Contains("Result: OK", StringComparison.Ordinal) ? 0 : 1);
            return;
        }

        // One copy per user session. A second start just exits (later: tells the first copy to open Settings).
        _singleInstance = new Mutex(initiallyOwned: true, AppIdentity.SingleInstanceMutexName, out bool isFirst);
        if (!isFirst)
        {
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        _log = new RollingLog(_paths.LogFile);
        _log.Write($"--- PC-TV Console Bridge {typeof(App).Assembly.GetName().Version} starting");
        HookCrashLogging(_log);

        _toast = new ToastWindow();
        _controller = new BridgeController(_paths, _log, Dispatcher, Notify);
        _tray = new TrayIcon(ToggleMenu);
        _controller.Changed += (_, _) => _tray.Update(_controller.TvMode,
            $"PC-TV Console Bridge\nTV mode: {(_controller.TvMode ? "on" : "off")}\n{_controller.Status}");
        _controller.Start();
        RegisterHotkeys();
        Notify("Running", "Watching the TV. Preview: windows, sound and Playnite are still handled by the old script.");
    }

    private void RegisterHotkeys()
    {
        _hotkeys = new Hotkeys();
        var wanted = new (string Name, string Text, Action Action)[]
        {
            ("TV mode", _controller!.Settings.General.ToggleTvModeHotkey, _controller.ToggleTvModeByHand),
            ("Mouse lock", _controller.Settings.General.MouseLockHotkey, _controller.ToggleMouseLock),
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
                busy.Add(key.Text);
                _log!.Write($"hotkey {key.Text} ({name}) is used by another program");
            }
        }
        if (busy.Count > 0)
        {
            Notify("Hotkey in use", $"{string.Join(", ", busy)} is used by another program (the old script?). Use the tray menu meanwhile.");
        }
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
        MenuEntry[] entries =
        [
            new("TV mode", c.ToggleTvModeByHand, c.TvMode, Hint: c.Settings.General.ToggleTvModeHotkey),
            new("Mouse lock", c.ToggleMouseLock, c.MouseLock, Hint: c.Settings.General.MouseLockHotkey),
            new("Keep TV game active", c.ToggleKeepTvGameActive, c.Settings.Controller.KeepTvGameActive),
            new("Sound follows windows", c.ToggleSoundFollows, c.Settings.Sound.FollowWindows),
            MenuEntry.Divider,
            new("Open log", () => SafeProcess.Start(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"), [logFile])),
            new("Settings…", () => { }, Hint: "Coming in a later version", Enabled: false),
            MenuEntry.Divider,
            new("Exit", ExitApp),
        ];
        _menu = new TrayMenuWindow($"TV mode {(c.TvMode ? "on" : "off")} · {c.Status}", entries);
        _menu.Closed += (_, _) => _menu = null;
        _menu.Show();
    }

    private void Notify(string title, string body)
    {
        if (_toast is null || _controller?.Settings.General.ShowNotifications == false)
        {
            return;
        }
        ScreenLayout layout = ScreenReader.Read().ToLayout(_controller?.Settings.Tv.ScreenId ?? "", _controller?.Settings.Desk.MainScreenId);
        ScreenRect area = layout.DeskMain?.WorkArea ?? WindowPlacement.WorkAreaAt(0, 0);
        _toast.ShowMessage(title, body, area);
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
        _hotkeys?.Dispose();
        _controller?.Dispose();
        _tray?.Dispose();
        _toast?.Close();
        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }
        base.OnExit(e);
    }
}
