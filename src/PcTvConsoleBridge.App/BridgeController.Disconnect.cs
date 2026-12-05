using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>
/// "Disconnect the TV while TV mode is off" (Settings → Behaviour): the TV leaves Windows' screen layout once it is off
/// or on another input and everything has come back to the desk, so windows can't be dragged onto it (they would jump
/// to its scaling) and the mouse can't get lost on it. It comes back when TV mode turns on (<see cref="DisplayOptionsService.Apply"/>),
/// while the setup or Settings' TV or Sound page is open, when the app pauses, and on exit. When Windows brings it back by itself (the
/// TV turning on) the same check takes it out again, at most every <see cref="DisconnectGap"/>.
/// </summary>
internal sealed partial class BridgeController
{
    private static readonly TimeSpan DisconnectGap = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DisconnectRetry = TimeSpan.FromMinutes(5);

    private TimeSpan? _tvModeOffAt;
    private TimeSpan? _lastDisconnectAt;
    private TimeSpan? _disconnectFailedAt;
    private readonly HashSet<string> _keepTvConnected = [];
    private string? _disconnectWait;

    private void StartDisconnectWatch() =>
        Every("disconnect the TV", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2), WantsDisconnect,
            () => Layout().Tv is not null, DisconnectTvIfIdle);

    private bool WantsDisconnect() =>
        !TvMode && _settings.Tv.DisconnectOutsideTvMode && !_preview && _keepTvConnected.Count == 0
        && (_lastDisconnectAt is null || Now - _lastDisconnectAt.Value > DisconnectGap)
        && (_disconnectFailedAt is null || Now - _disconnectFailedAt.Value > DisconnectRetry);

    private void DisconnectTvIfIdle()
    {
        if (Layout().Tv is null)
        {
            _disconnectWait = null;
            return;   // already out (or Windows doesn't see it)
        }
        (_, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        bool OnTv(WindowInfo w) => layout.IsTv(w.ScreenId) && w.IsVisible && !w.IsMinimized;
        string? whyNot = TvDisconnect.WhyNot(new DisconnectContext(
            TvMode,
            layout.Tv is not null,
            _last,
            _tvModeOffAt is TimeSpan off ? Now - off : null,
            HomeOnTv: windows.Any(w => OnTv(w) && IsHomeMain(w)),
            HomeBusy: _homeBusy || _closeHomeAfterGame || _splashUp,
            GameOnTv: windows.Any(w => OnTv(w) && _rules.Games.IsGame(w.ExePath))));
        if (whyNot is not null)
        {
            if (whyNot != _disconnectWait)
            {
                _disconnectWait = whyNot;   // logged when the reason changes, not every check
                _log.Write($"TV stays connected for now: {whyNot}");
            }
            return;
        }
        _disconnectWait = null;
        _lastDisconnectAt = Now;
        if (_display.DisconnectTv())
        {
            _disconnectFailedAt = null;
            _deskBounds = null;
            InvalidateSnap();
        }
        else
        {
            _disconnectFailedAt = Now;   // e.g. the TV is the main display in Windows' own settings
        }
    }

    /// <summary>The setup or Settings' TV/Sound page is open (they list the TV's screen and sound output, identify
    /// the screen, learn the PC input): the TV stays connected until none of them needs it.</summary>
    public void KeepTvConnected(string who, bool keep)
    {
        if (keep && _keepTvConnected.Add(who))
        {
            ReconnectTv($"{who} needs it");
        }
        else if (!keep)
        {
            _keepTvConnected.Remove(who);
        }
    }

    private void ReconnectTv(string why)
    {
        if (_display.ReconnectTv(why))
        {
            _lastDisconnectAt = Now;   // not straight out again
            _deskBounds = null;
            InvalidateSnap();
        }
    }
}
