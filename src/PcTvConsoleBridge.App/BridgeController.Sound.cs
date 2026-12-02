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
    private readonly Dictionary<string, SoundMove> _soundChecks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<int>> _knownPids = new(StringComparer.OrdinalIgnoreCase);
    private IAppAudioRouter? _audio;

    /// <summary>A sound move being checked: where it should play, since when, and whether the process started after
    /// the setting was made (then it should have opened its sound there by itself).</summary>
    private sealed record SoundMove(string Target, bool ToTv, TimeSpan Since, bool FreshProcess);

    private static readonly TimeSpan FreshStartPatience = TimeSpan.FromSeconds(60);   // games load before playing sound

    private void StartSoundCheck(string exe, bool toTv, bool fresh)
    {
        string? target = toTv ? _settings.Sound.TvDeviceId : DeskOutputId();
        if (target is null || _preview || _settings.Sound.ReloadOnSwitchExes.Contains(exe, StringComparer.OrdinalIgnoreCase))
        {
            return;   // tab reloads handle those programs
        }
        _soundChecks[exe] = new SoundMove(target, toTv, Now, fresh);
    }

    private string? DeskOutputId()
    {
        if (_settings.Sound.DeskDeviceId.Length > 0)
        {
            return _settings.Sound.DeskDeviceId;
        }
        try
        {
            return AudioDevices.ListOutputs().FirstOrDefault(d => d.IsDefault)?.Id;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>
    /// Every second: did the programs whose sound was sent somewhere really move? Many older games (XAudio2 2.7)
    /// and browsers keep an output they already opened until they restart, even though Windows accepted the setting.
    /// Also watches programs whose sound is on the TV for a new process (a restart): it should open its sound on the
    /// TV by itself — if not, it ignores Windows' per-app setting.
    /// </summary>
    private void CheckSoundMoves()
    {
        if (_audio is null || _preview)
        {
            return;
        }
        foreach (string exe in _soundOnTv)
        {
            IReadOnlyList<int> pids = Platform.Processes.SafeProcess.ProcessIdsOf(exe);
            if (!_knownPids.TryGetValue(exe, out HashSet<int>? known))
            {
                _knownPids[exe] = [.. pids];
                continue;
            }
            if (TvMode && pids.Any(p => !known.Contains(p)) && !_soundChecks.ContainsKey(exe))
            {
                _log.Write($"{exe} started again: checking that its sound opens on the TV");
                StartSoundCheck(exe, toTv: true, fresh: true);
            }
            known.Clear();
            known.UnionWith(pids);
        }
        if (_soundChecks.Count == 0)
        {
            return;
        }

        IReadOnlyDictionary<int, IReadOnlyList<string>> sessions = AudioDevices.SessionsByProcess();
        IReadOnlyList<AudioDevice> outputs = AudioDevices.ListOutputs();
        string Name(string id) => outputs.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase))?.Name ?? "another output";

        foreach ((string exe, SoundMove move) in _soundChecks.ToList())
        {
            var inUse = Platform.Processes.SafeProcess.ProcessIdsOf(exe)
                .SelectMany(pid => sessions.TryGetValue(pid, out IReadOnlyList<string>? d) ? d : [])
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            TimeSpan elapsed = Now - move.Since;
            (SoundCheckResult result, string? elsewhere) = SoundCheck.Evaluate(move.Target, inUse, elapsed);
            if (result == SoundCheckResult.NoSound && move.FreshProcess && elapsed < FreshStartPatience)
            {
                continue;   // still loading
            }
            switch (result)
            {
                case SoundCheckResult.Waiting:
                    continue;
                case SoundCheckResult.Moved:
                    _log.Write($"sound of {exe} plays on {Name(move.Target)}");
                    break;
                case SoundCheckResult.NoSound:
                    _log.Write($"sound of {exe}: no sound playing, nothing to check");
                    break;
                case SoundCheckResult.StayedElsewhere when move.FreshProcess:
                    _log.Write($"sound of {exe} opened on {Name(elsewhere!)} although it was started after being set to {Name(move.Target)}: it ignores Windows' per-app sound setting");
                    _notify($"{FriendlyName(exe)} ignores the TV sound setting",
                        $"It plays on {Name(elsewhere!)}, Windows' default output, whatever is set for it.", NotifyKind.Warning);
                    break;
                case SoundCheckResult.StayedElsewhere:
                    _log.Write($"sound of {exe} still plays on {Name(elsewhere!)}: it keeps its open output until it restarts");
                    _notify($"{FriendlyName(exe)} kept its sound on {Name(elsewhere!)}",
                        $"It switches when it restarts: quit and start it again to hear it on the {(move.ToTv ? "TV" : "desk")}.", NotifyKind.Warning);
                    break;
            }
            _soundChecks.Remove(exe);
        }
    }

    /// <summary>"legolcur_dx11.exe" → the window title of its main window if there is one, else the exe name.</summary>
    private string FriendlyName(string exe)
    {
        WindowInfo? w = Snap().Windows.FirstOrDefault(x => x.ExeName == exe && x.IsMainWindow && x.Title.Length > 0);
        return w?.Title ?? exe;
    }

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
        if (_audio is null || !_settings.Sound.FollowWindows || WindowCommands.IsLeftMouseDown())
        {
            return;   // left button down: wait until a window drag has finished
        }
        bool deskOnly = !TvMode && !force;   // TV mode off: only bring sound back to programs shown at the desk
        if (deskOnly && _soundOnTv.Count == 0)
        {
            return;
        }
        (_, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        var ignored = new HashSet<string>(_settings.Sound.IgnoredExes, StringComparer.OrdinalIgnoreCase);
        SoundPlan plan = SoundPlanner.Plan(windows, layout, _soundOnTv, ignored);
        foreach (string exe in deskOnly ? [] : plan.ToTv)
        {
            if (Route(exe, toTv: true))
            {
                _soundOnTv.Add(exe);
                _knownPids[exe] = [.. Platform.Processes.SafeProcess.ProcessIdsOf(exe)];
                _log.Write($"sound of {exe} → TV");
                StartSoundCheck(exe, toTv: true, fresh: false);
                ReloadIfNeeded(exe, "TV");
                ScheduleStateSave();
            }
        }
        foreach (string exe in plan.ToDesk)
        {
            if (Route(exe, toTv: false))
            {
                _soundOnTv.Remove(exe);
                _knownPids.Remove(exe);
                _log.Write($"sound of {exe} → desk");
                StartSoundCheck(exe, toTv: false, fresh: false);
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
            // Only running programs can be changed. One that isn't running keeps the TV in Windows' memory: it stays
            // listed, so it is sent back to the desk if it is later started at the desk.
            if (!Route(exe, toTv: false))
            {
                continue;
            }
            _soundOnTv.Remove(exe);
            _knownPids.Remove(exe);
            StartSoundCheck(exe, toTv: false, fresh: false);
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
