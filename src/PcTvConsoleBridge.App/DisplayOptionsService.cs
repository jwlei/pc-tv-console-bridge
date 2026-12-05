using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.App;

/// <summary>What <see cref="DisplayOptionsService.Apply"/> changed.</summary>
internal enum DisplayChange
{
    None,
    HdrOnly,
    TvIsMain,
}

/// <summary>
/// Display options while TV mode is on: the TV as Windows' main display (games that always open on the main display
/// start on the TV), the desk screens off, and HDR on the TV. All are temporary: Windows' saved display layout is never
/// changed, so turning TV mode off, exiting, or starting after a crash puts the user's own layout back.
/// </summary>
internal sealed class DisplayOptionsService(Func<AppSettings> settings, JsonFileStore<AppState> stateStore, RollingLog log, bool preview)
{
    private readonly JsonFileStore<AppState> _stateStore = stateStore;
    private readonly RollingLog _log = log;

    private AppSettings Settings => settings();

    /// <summary>The main display from before the TV became the main display (windows going back go there).</summary>
    public string? DeskMainBeforeTvMain { get; private set; }

    private static bool WantsDisplayChange(TvSettings tv) => tv.TvMainDisplay || tv.DeskScreensOff;

    /// <summary>TV mode just turned on (and Windows sees the TV). Returns what changed, so the caller can wait for
    /// Windows to finish rearranging the screens (<see cref="Core.Geometry.ScreenSettle"/>) before placing anything on
    /// the TV.</summary>
    public DisplayChange Apply()
    {
        TvSettings tv = Settings.Tv;
        if (preview || (!WantsDisplayChange(tv) && !tv.HdrInTvMode))
        {
            return DisplayChange.None;
        }
        DisplayChange changed = DisplayChange.None;
        if (WantsDisplayChange(tv))
        {
            DeskMainBeforeTvMain ??= ScreenReader.Read().Primary?.Screen.HardwareId;
            MarkDisplaysChanged(true);
            string? problem = DisplayTopology.Apply(tv.ScreenId, makeMain: tv.TvMainDisplay, othersOff: tv.DeskScreensOff);
            if (problem is null)
            {
                changed = DisplayChange.TvIsMain;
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
                changed = changed == DisplayChange.None ? DisplayChange.HdrOnly : changed;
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
        _log.Write(restored ? "the game ended: your main display is back" : "the game ended, but your main display couldn't be put back");
        MarkDisplaysChanged(false);
        DeskMainBeforeTvMain = null;
        return restored;
    }

    /// <summary>TV mode off, exit, or a start after a crash: the user's own layout and HDR state back. True when the
    /// screens changed (windows should wait a moment before moving).</summary>
    public bool Restore(string why)
    {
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
        bool restored = DisplayTopology.RestoreSaved();
        _log.Write(restored ? $"your display layout is back ({why})" : $"couldn't put your display layout back ({why}): use Settings → Display");
        MarkDisplaysChanged(false);
        DeskMainBeforeTvMain = null;
        return restored;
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
