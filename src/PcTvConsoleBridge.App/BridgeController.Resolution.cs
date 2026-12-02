using System.Security;
using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Games;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.App;

/// <summary>Games use the TV's full resolution: a game that would see a scaled-down TV gets Windows' per-program
/// "high DPI scaling: Application" setting (current user only), applied from its next start.</summary>
internal sealed partial class BridgeController
{
    private readonly HashSet<string> _fullResolutionChecked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Called for game windows on (or going to) the TV. Each game is checked once per run.</summary>
    private void EnsureFullResolution(WindowInfo w, ScreenSnapshot screens)
    {
        if (!_settings.Games.FullResolutionOnTv || _preview || w.ExePath.Length == 0 || !_fullResolutionChecked.Add(w.ExePath))
        {
            return;
        }
        ScreenDetails? tv = screens.Screens.FirstOrDefault(s => string.Equals(s.Screen.HardwareId, _settings.Tv.ScreenId, StringComparison.OrdinalIgnoreCase));
        int mainScale = screens.Primary?.ScalePercent ?? 100;
        if (tv is null)
        {
            return;
        }
        DpiAwareness awareness = DpiCompat.AwarenessOf(w.Handle);
        if (!FullResolution.IsScaledDown(awareness, tv.ScalePercent, mainScale))
        {
            return;
        }
        int seenScale = awareness == DpiAwareness.Unaware ? 100 : mainScale;
        int seenW = tv.Screen.Bounds.Width * seenScale / tv.ScalePercent, seenH = tv.Screen.Bounds.Height * seenScale / tv.ScalePercent;
        try
        {
            if (DpiCompat.HasFullResolutionFlag(w.ExePath))
            {
                _log.Write($"{w.ExeName} sees the TV as {seenW}x{seenH}: the full-resolution setting is in place and applies when the game restarts");
                return;
            }
            if (!DpiCompat.AddFullResolutionFlag(w.ExePath))
            {
                _log.Write($"{w.ExeName} sees the TV as {seenW}x{seenH}, but you chose another scaling setting for it: left as it is");
                return;
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or SecurityException)
        {
            _log.Write($"couldn't set full resolution for {w.ExeName}: {e.Message}");
            return;
        }
        AppState state = _stateStore.Load().Value;
        _stateStore.Save(state with { FullResolutionExes = [.. state.FullResolutionExes.Append(w.ExePath).Distinct(StringComparer.OrdinalIgnoreCase)] });
        _log.Write($"{w.ExeName} ({awareness} DPI) saw the TV as {seenW}x{seenH}: Windows' \"high DPI scaling: Application\" setting added");
        _notify($"Restart {(w.Title.Length > 0 ? w.Title : w.ExeName)} for full resolution",
            $"It only sees the TV as {seenW}×{seenH}. From its next start it can use {tv.Screen.Bounds.Width}×{tv.Screen.Bounds.Height}.",
            NotifyKind.Info);
    }

    /// <summary>Setting switched off: take the flag away from exactly the games the app gave it to.</summary>
    private void UndoFullResolutionIfOff()
    {
        if (_settings.Games.FullResolutionOnTv || _preview)
        {
            return;
        }
        AppState state = _stateStore.Load().Value;
        if (state.FullResolutionExes.Count == 0)
        {
            return;
        }
        foreach (string exe in state.FullResolutionExes)
        {
            try
            {
                DpiCompat.RemoveFullResolutionFlag(exe);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or SecurityException)
            {
                _log.Write($"couldn't remove the full-resolution setting from {exe}: {e.Message}");
            }
        }
        _stateStore.Save(state with { FullResolutionExes = [] });
        _log.Write($"full resolution off: setting removed from {state.FullResolutionExes.Count} game(s)");
    }
}
