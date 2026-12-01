using System.Windows;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Platform;

namespace PcTvConsoleBridge.App;

public partial class App : Application
{
    // Static: lives exactly as long as the process; released in OnExit.
    private static Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppPaths paths = AppPaths.ForCurrentUser();

        // Command-line modes run next to a live copy without touching it, then exit.
        if (e.Args.Contains("--selftest", StringComparer.OrdinalIgnoreCase))
        {
            ConsoleOutput.AttachToParentIfNeeded();
            Console.WriteLine();
            Console.Write(SelfTest.Run(paths));
            Shutdown(0);
            return;
        }
        if (e.Args.Contains("--sound-test", StringComparer.OrdinalIgnoreCase))
        {
            ConsoleOutput.AttachToParentIfNeeded();
            Console.WriteLine();
            string result = SelfTest.RunSoundTest(paths);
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

        // Phase 2: the tray icon, watchers and windows arrive in the next phases.
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }
        base.OnExit(e);
    }
}
