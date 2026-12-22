using System.Runtime.InteropServices;
using Microsoft.Win32;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App;

/// <summary>
/// Sleep, remote sessions and pausing. After sleep the TV connection is set up again (ADB needs a new "connect").
/// While a remote desktop session is active the screens and sound devices are the remote ones, so the app pauses: it
/// doesn't check the TV, move windows or sound, or react to the Xbox button. The user can also pause by hand (tray
/// menu), e.g. while streaming with Sunshine/Moonlight or Parsec.
/// </summary>
internal sealed partial class BridgeController
{
    private volatile bool _pausedRemote;
    private volatile bool _pausedByHand;

    /// <summary>Nothing is checked or changed while paused.</summary>
    public bool Paused => _pausedRemote || _pausedByHand;

    public bool PausedByHand => _pausedByHand;

    private void StartSessionWatch()
    {
        WithoutUiContext(() =>
        {
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        });
        if (IsRemoteSession())
        {
            SetRemotePause(true);
        }
    }

    private void StopSessionWatch()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
    }

    /// <summary>
    /// Subscribes to Windows' system events so they arrive on .NET's own system-events thread, not through the UI
    /// thread. Otherwise that thread waits for the UI thread on every event (SynchronizationContext.Send), and the UI
    /// thread reading that thread's hidden window (title, messages) waits for it: both stop forever. That froze the
    /// app right after display changes. Every handler here hands its work to the UI thread with BeginInvoke.
    /// </summary>
    private static void WithoutUiContext(Action subscribe)
    {
        SynchronizationContext? ui = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            subscribe();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(ui);
        }
    }

    public void TogglePause()
    {
        _pausedByHand = !_pausedByHand;
        _log.Write(_pausedByHand ? "paused by hand" : "pause ended by hand");
        UpdatePauseStatus();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            _log.Write("going to sleep");
        }
        else if (e.Mode == PowerModes.Resume)
        {
            _ui.BeginInvoke(() => Guarded(() =>
            {
                _log.Write("woke up from sleep: connecting to the TV again");
                _deskBounds = null;
                ConfigureDetection(_settings);   // a fresh detector reconnects (ADB) at its first check
            }));
        }
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.RemoteConnect or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.ConsoleConnect
            or SessionSwitchReason.ConsoleDisconnect)
        {
            _ui.BeginInvoke(() => SetRemotePause(IsRemoteSession()));
        }
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
        {
            // Windows refuses display changes while the PC is locked: what couldn't be put back then, now.
            _ui.BeginInvoke(() => Guarded(() =>
            {
                if (!Paused && _display.RestorePending)
                {
                    RetryRestoringDisplays("the PC was unlocked");
                }
            }, "displays back"));
        }
    }

    private void SetRemotePause(bool remote)
    {
        if (_pausedRemote == remote)
        {
            return;
        }
        _pausedRemote = remote;
        _log.Write(remote ? "remote desktop session: paused (screens and sound are the remote ones)" : "back at this PC: running again");
        if (!remote)
        {
            _deskBounds = null;
            ConfigureDetection(_settings);
        }
        UpdatePauseStatus();
    }

    private void UpdatePauseStatus()
    {
        if (Paused)
        {
            TakeQuestionOffTv();
            ReconnectTv("paused");
            SetStatus(_pausedRemote ? "Paused: remote desktop session" : "Paused (tray menu → Pause to resume)");
        }
        else
        {
            SetStatus(StartStatus());
        }
    }

    private static bool IsRemoteSession() => GetSystemMetrics(SM_REMOTESESSION) != 0;

    private const int SM_REMOTESESSION = 0x1000;

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    private void SetStatus(string status)
    {
        _status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
