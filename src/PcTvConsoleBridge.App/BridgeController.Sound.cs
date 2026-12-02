using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Sound;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Audio;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>Sound follows the windows, per program: all visible windows on the TV → TV output; one on the desk →
/// desk output. Checked every second in TV mode (and right after a hand move).</summary>
internal sealed partial class BridgeController
{
    private readonly HashSet<string> _soundOnTv = new(StringComparer.OrdinalIgnoreCase);
    private IAppAudioRouter? _audio;

    private IAppAudioRouter? CreateAudioRouter(SoundSettings s)
    {
        if (s.TvDeviceId.Length == 0)
        {
            _log.Write("sound follows windows: no TV sound output chosen yet");
            return null;
        }
        IAppAudioRouter router = s.Backend == AudioBackend.Svcl ? new SvclAppAudioRouter(s.SvclPath) : new NativeAppAudioRouter();
        if (router.Problem is not null)
        {
            _log.Write("sound follows windows: " + router.Problem);
            (router as IDisposable)?.Dispose();
            return null;
        }
        return router;
    }

    /// <param name="force">Also with TV mode off (only for things the user does by hand, like the move hotkey).</param>
    private void SyncSound(bool force)
    {
        if (_audio is null || !_settings.Sound.FollowWindows || (!TvMode && !force) || WindowCommands.IsLeftMouseDown())
        {
            return;   // left button down: wait until a window drag has finished
        }
        (_, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        var ignored = new HashSet<string>(_settings.Sound.IgnoredExes, StringComparer.OrdinalIgnoreCase);
        SoundPlan plan = SoundPlanner.Plan(windows, layout, _soundOnTv, ignored);
        foreach (string exe in plan.ToTv)
        {
            if (Route(exe, toTv: true))
            {
                _soundOnTv.Add(exe);
                _log.Write($"sound of {exe} → TV");
                ReloadIfNeeded(exe, "TV");
                ScheduleStateSave();
            }
        }
        foreach (string exe in plan.ToDesk)
        {
            if (Route(exe, toTv: false))
            {
                _soundOnTv.Remove(exe);
                _log.Write($"sound of {exe} → desk");
                ReloadIfNeeded(exe, "desk");
                ScheduleStateSave();
            }
        }
    }

    /// <summary>TV mode off (or "sound follows" switched off): every program whose sound is on the TV goes back.</summary>
    private void SendAllSoundToDesk(bool reload = true)
    {
        if (_audio is null)
        {
            return;
        }
        foreach (string exe in _soundOnTv.ToList())
        {
            Route(exe, toTv: false);
            _soundOnTv.Remove(exe);
            if (reload)
            {
                ReloadIfNeeded(exe, "desk");
            }
        }
        ScheduleStateSave();
    }

    /// <summary>True when at least one process of the program accepted the change (Windows then remembers it for
    /// the program). Processes without sound yet refuse: the next check tries again.</summary>
    private bool Route(string exe, bool toTv)
    {
        string? device = toTv ? _settings.Sound.TvDeviceId : (_settings.Sound.DeskDeviceId.Length > 0 ? _settings.Sound.DeskDeviceId : null);
        int changed = 0;
        Act($"send the sound of {exe} to the {(toTv ? "TV" : "desk")}", () => changed = _audio!.Route(exe, device));
        return changed > 0;
    }

    /// <summary>Some programs (Firefox) only move their sound on a new stream: reload the active tab (F5) when it is
    /// in front, else ask the user to.</summary>
    private async void ReloadIfNeeded(string exe, string where)
    {
        if (_preview || !_settings.Sound.ReloadOnSwitchExes.Contains(exe, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }
        try
        {
            await Task.Delay(300, _stop.Token);
            for (int i = 0; i < 30 && WindowCommands.IsModifierDown(); i++)   // don't turn F5 into Alt+F5 after a hotkey
            {
                await Task.Delay(100, _stop.Token);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        WindowInfo? front = _windows.Read(Foreground.Window, ScreenReader.Read());
        if (front is not null && front.ExeName == exe)
        {
            WindowCommands.SendF5();
            _notify("Reloaded the tab", $"{exe} now plays on the {where}.", NotifyKind.Info);
        }
        else
        {
            _notify($"Reload {exe} to move its sound", "It keeps playing on the old output until the tab reloads.", NotifyKind.Warning);
        }
    }
}
