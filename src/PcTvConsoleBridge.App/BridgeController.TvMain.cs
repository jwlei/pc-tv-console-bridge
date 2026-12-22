using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.App;

/// <summary>
/// Keeps the TV the main display for as long as TV mode wants it. The app never saves that in Windows' display
/// settings, so Windows goes back to its saved layout (desk screen = main) whenever the screens are re-read in the
/// middle of TV mode: a game switching to exclusive fullscreen or HDR, the TV changing its picture mode. After that
/// games and the console home's menus opened at the desk and were dragged to the TV one by one. This check (every 2 s
/// in TV mode) notices it and puts the TV back; <see cref="TvMainGuard"/> limits how often.
/// </summary>
internal sealed partial class BridgeController
{
    private readonly TvMainGuard _tvMainGuard = new();

    /// <summary>TV mode is on but Windows didn't list the TV then: the display options are applied when it does.</summary>
    private bool _applyWhenTvAppears;

    private void StartTvMainWatch()
    {
        Every("TV stays the main display", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5),
            () => TvMode && !_preview && _display.TvMainByApp && _screensReady.IsCompleted, () => false, KeepTvMain);
        Every("display options for a late TV", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5),
            () => TvMode && !_preview && _applyWhenTvAppears && _screensReady.IsCompleted, () => false, () =>
            {
                if (Layout().Tv is not null)
                {
                    _log.Write("Windows sees the TV now: applying TV mode's display options");
                    ApplyDisplayOptions();
                }
            });
        Every("displays back", TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), () => _display.RestoreDue, () => false,
            () => RetryRestoringDisplays("tried again"));
    }

    /// <summary>What Windows refused to put back earlier (layout, HDR), again.</summary>
    private void RetryRestoringDisplays(string why)
    {
        if (_display.RetryRestore(why))
        {
            _deskBounds = null;
            InvalidateSnap();
        }
    }

    private void KeepTvMain()
    {
        string tvId = _settings.Tv.ScreenId;
        ScreenSnapshot screens = ScreenReader.Read();
        bool inLayout = screens.IndexOf(tvId) >= 0;
        bool isMain = string.Equals(screens.Primary?.Screen.HardwareId, tvId, StringComparison.OrdinalIgnoreCase);
        switch (_tvMainGuard.Check(inLayout, isMain, Now))
        {
            case TvMainAction.Reapply:
                _log.Write("Windows put its own display layout back during TV mode (a game or the TV changed the picture): " +
                           "making the TV the main display again");
                if (_display.ReapplyTvMain())
                {
                    _deskBounds = null;
                    InvalidateSnap();
                    _screensReady = WaitForScreensAsync(tvMustBeMain: true);
                }
                break;
            case TvMainAction.GiveUp:
                _log.Write($"the TV stopped being the main display {TvMainGuard.MaxTries} times within " +
                           $"{TvMainGuard.Window.TotalMinutes:F0} min: left as Windows has it until TV mode turns on again");
                _notify("The TV isn't the main display", "Something keeps changing the screens back, so PlayBridge stopped " +
                    "correcting it. Games may open at the desk first until TV mode turns on again.", NotifyKind.Warning);
                break;
        }
    }
}
