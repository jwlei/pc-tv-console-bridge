using System.Windows;
using PcTvConsoleBridge.Core;

namespace PcTvConsoleBridge.App;

public partial class App : Application
{
    // Static: lives exactly as long as the process; released in OnExit.
    private static Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One copy per user session. A second start just exits (later: tells the first copy to open Settings).
        _singleInstance = new Mutex(initiallyOwned: true, AppIdentity.SingleInstanceMutexName, out bool isFirst);
        if (!isFirst)
        {
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        // Phase 0 skeleton: the tray icon, watchers and windows arrive in the next phases.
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
