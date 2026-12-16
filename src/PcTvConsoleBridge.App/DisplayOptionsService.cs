using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.App;

/// <summary>What <see cref="DisplayOptionsService.Apply"/> changed.</summary>
internal enum DisplayChange
{
    None,
    HdrOnly,

    /// <summary>The TV was disconnected while TV mode was off and is back in the layout.</summary>
    TvBack,
    TvIsMain,
}

/// <summary>
/// Display options while TV mode is on: the TV as Windows' main display (games that always open on the main display
/// start on the TV), the desk screens off, and HDR on the TV. All are temporary: Windows' saved display layout is never
/// changed, so turning TV mode off, exiting, or starting after a crash puts the user's own layout back. While TV mode is
/// off the TV can be taken out of the layout (<see cref="DisconnectTv"/>), the same temporary way.
/// </summary>
internal sealed class DisplayOptionsService(Func<AppSettings> settings, JsonFileStore<AppState> stateStore, RollingLog log, bool preview)
{
    private readonly JsonFileStore<AppState> _stateStore = stateStore;
    private readonly RollingLog _log = log;

    private AppSettings Settings => settings();

    /// <summary>The main display from before the TV became the main display (windows going back go there).</summary>
    public string? DeskMainBeforeTvMain { get; private set; }

    private static bool WantsDisplayChange(TvSettings tv) => tv.TvMainDisplay || tv.DeskScreensOff;

    /// <summary><see cref="Apply"/> will make the TV the main display (TV as main display, or desk screens off).</summary>
    public bool WillMakeTvMain => !preview && WantsDisplayChange(Settings.Tv);

    private DateTime? _tvMainSince;
    private TvMainPeriod? _lastTvMain;

    /// <summary>When the TV was last the main display, until the layout came back (programs that started meanwhile may
    /// keep the TV's scaling, <see cref="TvMainScale"/>). Given out once; null when the TV wasn't made main.</summary>
    public TvMainPeriod? TakeTvMainPeriod()
    {
        TvMainPeriod? period = _lastTvMain;
        _lastTvMain = null;
        return period;
    }

    private void TvMainStarted() => _tvMainSince ??= DateTime.Now;

    /// <summary>The app made the TV the main display (for TV mode or for a game) and hasn't put the layout back yet.</summary>
    public bool TvMainByApp => _tvMainSince is not null;

    /// <summary>Windows went back to its saved layout while the TV should be the main display: the same change again.</summary>
    public bool ReapplyTvMain()
    {
        TvSettings tv = Settings.Tv;
        if (preview || !TvMainByApp)
        {
            return false;
        }
        string? problem = TvMainForGame
            ? DisplayTopology.Apply(tv.ScreenId, makeMain: true, othersOff: false)
            : DisplayTopology.Apply(tv.ScreenId, makeMain: tv.TvMainDisplay, othersOff: tv.DeskScreensOff);
        _log.Write(problem is null ? "the TV is the main display again" : "couldn't make the TV the main display again: " + problem);
        return problem is null;
    }

    private void TvMainEnded()
    {
        if (_tvMainSince is DateTime since)
        {
            // Several "TV as main display" games in one TV mode: one period from the first, asked about at TV mode off.
            _lastTvMain = new TvMainPeriod(_lastTvMain is { } earlier && earlier.From < since ? earlier.From : since, DateTime.Now);
            _tvMainSince = null;
        }
    }

    /// <summary>TV mode just turned on (and Windows sees the TV). Returns what changed, so the caller can wait for
    /// Windows to finish rearranging the screens (<see cref="Core.Geometry.ScreenSettle"/>) before placing anything on
    /// the TV.</summary>
    public DisplayChange Apply()
    {
        TvSettings tv = Settings.Tv;
        bool back = ReconnectTv("TV mode on");
        if (preview || (!WantsDisplayChange(tv) && !tv.HdrInTvMode))
        {
            return back ? DisplayChange.TvBack : DisplayChange.None;
        }
        DisplayChange changed = back ? DisplayChange.TvBack : DisplayChange.None;
        if (WantsDisplayChange(tv))
        {
            DeskMainBeforeTvMain ??= ScreenReader.Read().Primary?.Screen.HardwareId;
            MarkDisplaysChanged(true);
            string? problem = DisplayTopology.Apply(tv.ScreenId, makeMain: tv.TvMainDisplay, othersOff: tv.DeskScreensOff);
            if (problem is null)
            {
                changed = DisplayChange.TvIsMain;
                TvMainStarted();
                _log.Write(tv.DeskScreensOff ? "TV mode: desk screens turned off, the TV is the main display" : "TV mode: the TV is the main display");
            }
            else
            {
                _log.Write("couldn't change the displays: " + problem);
                MarkDisplaysChanged(false);
            }
        }
        if (tv.HdrInTvMode && DisplayTopology.GetHdr(tv.ScreenId) == false)
        {
            MarkHdrTurnedOn(true);
            if (DisplayTopology.SetHdr(tv.ScreenId, true))
            {
                changed = changed == DisplayChange.None ? DisplayChange.HdrOnly : changed;   // TvBack/TvIsMain say more
                _log.Write("TV mode: HDR turned on on the TV");
            }
            else
            {
                _log.Write("couldn't turn HDR on on the TV");
                MarkHdrTurnedOn(false);
            }
        }
        return changed;
    }

    /// <summary>The TV is the main display only because a game from <see cref="GameSettings.TvMainExes"/> runs.</summary>
    public bool TvMainForGame { get; private set; }

    /// <summary>A game that always opens on the main display started (TV mode on): the TV becomes the main display
    /// until it ends. Nothing to do when TV mode already made the TV the main display (or turned the desk screens off).</summary>
    public bool ApplyForGame(string exe)
    {
        TvSettings tv = Settings.Tv;
        if (preview || TvMainForGame || WantsDisplayChange(tv) || tv.ScreenId.Length == 0)
        {
            return false;
        }
        DeskMainBeforeTvMain ??= ScreenReader.Read().Primary?.Screen.HardwareId;
        MarkDisplaysChanged(true);
        string? problem = DisplayTopology.Apply(tv.ScreenId, makeMain: true, othersOff: false);
        if (problem is not null)
        {
            _log.Write($"couldn't make the TV the main display for {exe}: {problem}");
            MarkDisplaysChanged(false);
            return false;
        }
        TvMainForGame = true;
        TvMainStarted();
        _log.Write($"{exe} started: the TV is the main display while it runs");
        return true;
    }

    /// <summary>The last such game ended: the user's own layout back (HDR is left as TV mode set it). True when the
    /// screens changed.</summary>
    public bool RestoreAfterGame()
    {
        if (!TvMainForGame)
        {
            return false;
        }
        TvMainForGame = false;
        bool restored = DisplayTopology.RestoreSaved();
        TvMainEnded();
        _log.Write(restored ? "the game ended: your main display is back" : "the game ended, but your main display couldn't be put back");
        MarkDisplaysChanged(!restored);   // refused (e.g. Windows shutting down): put back at the next start
        DeskMainBeforeTvMain = null;
        return restored;
    }

    /// <summary>TV mode off, exit, or a start after a crash: the user's own layout and HDR state back. True when the
    /// screens changed (windows should wait a moment before moving).</summary>
    public bool Restore(string why)
    {
        TvMainEnded();   // also when the layout can't come back: whatever starts from here on, the user sees it
        AppState state = _stateStore.Load().Value;
        if (state.HdrTurnedOn)
        {
            bool ok = DisplayTopology.SetHdr(Settings.Tv.ScreenId, false);
            _log.Write(ok ? $"HDR on the TV turned back off ({why})" : $"couldn't turn HDR back off ({why})");
            MarkHdrTurnedOn(false);
        }
        if (!state.DisplaysChanged)
        {
            return false;
        }
        TvMainForGame = false;
        TvDisconnected = false;
        bool restored = DisplayTopology.RestoreSaved();
        _log.Write(restored ? $"your display layout is back ({why})" : $"couldn't put your display layout back ({why}): use Settings → Display");
        MarkDisplaysChanged(!restored);   // refused (e.g. Windows shutting down): put back at the next start
        DeskMainBeforeTvMain = null;
        return restored;
    }

    /// <summary>The app took the TV out of Windows' layout (TV mode off). Windows may bring it back by itself (the TV
    /// turning on): then it is simply in the layout again, and this stays true until it is reconnected or restored.</summary>
    public bool TvDisconnected { get; private set; }

    private string? _lastDisconnectProblem;
    private bool _restoreTriedForMain;

    /// <summary>TV mode is off: the TV leaves Windows' layout (no screen to drag windows onto). True when done.</summary>
    public bool DisconnectTv()
    {
        string id = Settings.Tv.ScreenId;
        if (preview || id.Length == 0)
        {
            return false;
        }
        bool wasChanged = _stateStore.Load().Value.DisplaysChanged;
        MarkDisplaysChanged(true);   // first: a crash right after must still bring the TV back at the next start
        string? problem = DisplayTopology.Disconnect(id);
        if (problem == DisplayTopology.TvIsMainProblem && !_restoreTriedForMain)
        {
            // Windows brought the TV back by itself (it turned on) and made it the main display, which is not the
            // user's saved layout: that one first, then the TV can leave. Tried once, so a user whose own layout has
            // the TV as main display doesn't get a screen change at every check.
            _restoreTriedForMain = true;
            if (DisplayTopology.RestoreSaved())
            {
                _log.Write("the TV came back as the main display: your display layout is back first");
                problem = DisplayTopology.Disconnect(id);
            }
        }
        if (problem is not null)
        {
            if (problem != _lastDisconnectProblem)
            {
                _lastDisconnectProblem = problem;   // logged when the reason changes, not at every retry
                _log.Write("couldn't disconnect the TV: " + problem);
            }
            MarkDisplaysChanged(wasChanged);
            return false;
        }
        _lastDisconnectProblem = null;
        _restoreTriedForMain = false;
        TvDisconnected = true;
        _log.Write("TV mode off: the TV is disconnected from Windows until it shows the PC again");
        return true;
    }

    /// <summary>The TV back in Windows' layout (TV mode on, Settings open, pause, setting switched off). True when it
    /// was disconnected and Windows accepted the layout.</summary>
    public bool ReconnectTv(string why)
    {
        if (!TvDisconnected)
        {
            return false;
        }
        bool ok = DisplayTopology.RestoreSaved();
        TvDisconnected = !ok;   // refused: tried again at the next TV mode
        _log.Write(ok ? $"the TV is connected again ({why})" : $"couldn't connect the TV again ({why}): use Settings → Display");
        MarkDisplaysChanged(!ok);   // refused (e.g. Windows shutting down): put back at the next start
        return ok;
    }

    private void MarkDisplaysChanged(bool on)
    {
        AppState s = _stateStore.Load().Value;
        if (s.DisplaysChanged != on)
        {
            _stateStore.Save(s with { DisplaysChanged = on });
        }
    }

    private void MarkHdrTurnedOn(bool on)
    {
        AppState s = _stateStore.Load().Value;
        if (s.HdrTurnedOn != on)
        {
            _stateStore.Save(s with { HdrTurnedOn = on });
        }
    }
}
