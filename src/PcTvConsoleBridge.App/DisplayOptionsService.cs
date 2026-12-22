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

    private static TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64);

    /// <summary>What the app changed and still has to put back. This copy decides; state.json has it too, for the next
    /// start after a crash.</summary>
    private sealed record Changes(bool Displays, bool Hdr, string HdrScreenId);

    private Changes? _changes;

    private Changes Changed
    {
        get
        {
            if (_changes is null)
            {
                try
                {
                    AppState s = _stateStore.Load().Value;
                    _changes = new Changes(s.DisplaysChanged, s.HdrTurnedOn, s.HdrScreenId);
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                {
                    _log.Write("couldn't read what was changed last time: " + e.Message);
                    return new Changes(false, false, "");   // not kept: read again next time
                }
            }
            return _changes;
        }
        set
        {
            if (value == Changed)
            {
                return;
            }
            _changes = value;
            if (!_stateStore.Update(s => s with { DisplaysChanged = value.Displays, HdrTurnedOn = value.Hdr, HdrScreenId = value.HdrScreenId }))
            {
                _log.Write("couldn't save state: if the app crashes now, your display layout doesn't come back by itself");
            }
        }
    }

    /// <summary>The main display from before the TV became the main display (windows going back go there).</summary>
    public string? DeskMainBeforeTvMain { get; private set; }

    private static bool WantsDisplayChange(TvSettings tv) => tv.TvMainDisplay || tv.DeskScreensOff;

    private string? _deskMainSeen;

    /// <summary>The desk's main display: Windows' main display, or the last one seen while the TV holds that place.</summary>
    private string? DeskMainNow()
    {
        string? primary = ScreenReader.Read().Primary?.Screen.HardwareId;
        if (primary is not null && !string.Equals(primary, Settings.Tv.ScreenId, StringComparison.OrdinalIgnoreCase))
        {
            _deskMainSeen = primary;
        }
        return _deskMainSeen;
    }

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
            DeskMainBeforeTvMain ??= DeskMainNow();
            Changes before = Changed;
            Changed = before with { Displays = true };
            string? problem = DisplayTopology.Apply(tv.ScreenId, makeMain: tv.TvMainDisplay, othersOff: tv.DeskScreensOff);
            if (problem is null)
            {
                changed = DisplayChange.TvIsMain;
                _layoutPending = false;
                TvMainStarted();
                _log.Write(tv.DeskScreensOff ? "TV mode: desk screens turned off, the TV is the main display" : "TV mode: the TV is the main display");
            }
            else
            {
                _log.Write("couldn't change the displays: " + problem);
                Changed = before;
            }
        }
        if (tv.HdrInTvMode)
        {
            _hdrPending = false;   // wanted on again; still the app's to turn off when it turned it on
            if (DisplayTopology.GetHdr(tv.ScreenId) == false)
            {
                Changed = Changed with { Hdr = true, HdrScreenId = tv.ScreenId };
                if (DisplayTopology.SetHdr(tv.ScreenId, true))
                {
                    changed = changed == DisplayChange.None ? DisplayChange.HdrOnly : changed;   // TvBack/TvIsMain say more
                    _log.Write("TV mode: HDR turned on on the TV");
                }
                else
                {
                    _log.Write("couldn't turn HDR on on the TV");
                    Changed = Changed with { Hdr = false, HdrScreenId = "" };
                }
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
        DeskMainBeforeTvMain ??= DeskMainNow();
        Changes before = Changed;
        Changed = before with { Displays = true };
        string? problem = DisplayTopology.Apply(tv.ScreenId, makeMain: true, othersOff: false);
        if (problem is not null)
        {
            _log.Write($"couldn't make the TV the main display for {exe}: {problem}");
            Changed = before;
            return false;
        }
        TvMainForGame = true;
        _layoutPending = false;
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
        TvMainEnded();
        bool restored = RestoreLayout("the game ended");
        NextTry();
        return restored;
    }

    /// <summary>TV mode off, exit, or a start after a crash: the user's own layout and HDR state back. True when the
    /// screens changed (windows should wait a moment before moving).</summary>
    public bool Restore(string why)
    {
        TvMainEnded();   // also when the layout can't come back: whatever starts from here on, the user sees it
        TvMainForGame = false;
        RestoreHdr(why);
        bool restored = RestoreLayout(why);
        NextTry();
        return restored;
    }

    // Windows refuses display changes now and then (the PC is locked, a remote session, shutting down). What couldn't
    // be put back stays wanted and is tried again: when the PC is unlocked, and now and then until it works. What is
    // still open at exit is put back at the next start.

    private readonly RetryPace _restorePace = new(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5));
    private bool _layoutPending;
    private bool _hdrPending;

    /// <summary>Something couldn't be put back earlier.</summary>
    public bool RestorePending => _layoutPending || _hdrPending;

    public bool RestoreDue => RestorePending && _restorePace.Due(Now);

    /// <summary>The refused part again. True when the screens changed.</summary>
    public bool RetryRestore(string why)
    {
        if (_hdrPending)
        {
            RestoreHdr(why);
        }
        bool restored = _layoutPending && RestoreLayout(why);
        NextTry();
        return restored;
    }

    private void NextTry()
    {
        if (RestorePending)
        {
            _restorePace.Failed(Now);
        }
        else
        {
            _restorePace.Reset();
        }
    }

    private void RestoreHdr(string why)
    {
        if (!Changed.Hdr)
        {
            _hdrPending = false;
            return;
        }
        string screen = Changed.HdrScreenId.Length > 0 ? Changed.HdrScreenId : Settings.Tv.ScreenId;
        bool ok = DisplayTopology.GetHdr(screen) == false || DisplayTopology.SetHdr(screen, false);
        if (ok)
        {
            Changed = Changed with { Hdr = false, HdrScreenId = "" };
            _log.Write($"HDR on the TV turned back off ({why})");
        }
        else if (!_hdrPending)
        {
            _log.Write($"couldn't turn HDR back off ({why}): trying again later");   // once, not at every try
        }
        _hdrPending = !ok;
    }

    private bool RestoreLayout(string why)
    {
        if (!Changed.Displays)
        {
            _layoutPending = false;
            return false;
        }
        bool ok = DisplayTopology.RestoreSaved();
        if (ok)
        {
            TvDisconnected = false;
            DeskMainBeforeTvMain = null;   // kept until then: windows going back still go to the right screen
            Changed = Changed with { Displays = false };
            _log.Write($"your display layout is back ({why})");
        }
        else if (!_layoutPending)
        {
            _log.Write($"couldn't put your display layout back ({why}): trying again later");   // once, not at every try
        }
        _layoutPending = !ok;
        return ok;
    }

    /// <summary>The app took the TV out of Windows' layout (TV mode off). Windows may bring it back by itself (the TV
    /// turning on): then it is simply in the layout again, and this stays true until it is reconnected or restored.</summary>
    public bool TvDisconnected { get; private set; }

    private string? _lastDisconnectProblem;

    /// <summary>TV mode is off: the TV leaves Windows' layout (no screen to drag windows onto). When Windows brought it
    /// back by itself as the main display, the desk's main display takes over again in the same change. True when done.</summary>
    public bool DisconnectTv()
    {
        string id = Settings.Tv.ScreenId;
        if (preview || id.Length == 0)
        {
            return false;
        }
        string? deskMain = DeskMainNow() ?? DeskMainBeforeTvMain ?? Settings.Desk.MainScreenId;
        Changes before = Changed;
        Changed = before with { Displays = true };   // first: a crash right after must still bring the TV back at the next start
        string? problem = DisplayTopology.Disconnect(id, deskMain);
        if (problem is not null)
        {
            if (problem != _lastDisconnectProblem)
            {
                _lastDisconnectProblem = problem;   // logged when the reason changes, not at every retry
                _log.Write("couldn't disconnect the TV: " + problem);
            }
            Changed = before;
            return false;
        }
        _lastDisconnectProblem = null;
        _layoutPending = false;   // the desk is as it was; the TV comes back with TV mode
        DeskMainBeforeTvMain = null;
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
        Changed = Changed with { Displays = !ok };   // refused (e.g. Windows shutting down): put back at the next start
        return ok;
    }
}
