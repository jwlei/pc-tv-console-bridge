using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.App;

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

    /// <summary>TV mode just turned on (and Windows sees the TV).</summary>
    public void Apply()
    {
        TvSettings tv = Settings.Tv;
        if (preview || (!WantsDisplayChange(tv) && !tv.HdrInTvMode))
        {
            return;
        }
        if (WantsDisplayChange(tv))
        {
            DeskMainBeforeTvMain ??= ScreenReader.Read().Primary?.Screen.HardwareId;
            MarkDisplaysChanged(true);
            string? problem = DisplayTopology.Apply(tv.ScreenId, makeMain: tv.TvMainDisplay, othersOff: tv.DeskScreensOff);
            if (problem is null)
            {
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
                _log.Write("TV mode: HDR turned on on the TV");
            }
            else
            {
                _log.Write("couldn't turn HDR on on the TV");
                MarkHdrTurnedOn(false);
            }
        }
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
