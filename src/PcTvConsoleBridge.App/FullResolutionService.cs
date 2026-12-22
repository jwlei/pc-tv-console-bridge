using System.Security;
using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Games;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.App;

/// <summary>Games use the TV's full resolution: a game that would see a scaled-down TV gets Windows' per-program
/// "high DPI scaling: Application" setting (current user only), applied from its next start — without asking
/// (Automatic), after asking once per game (Ask), or never (Off).</summary>
internal sealed class FullResolutionService
{
    private readonly HashSet<string> _fullResolutionChecked = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<AppSettings> _currentSettings;
    private readonly JsonFileStore<AppState> _stateStore;
    private readonly RollingLog _log;
    private readonly Action<string, string, NotifyKind> _notify;
    private readonly Action<UserQuestion> _ask;
    private readonly bool _preview;

    /// <param name="ask">Queues a question: it is asked after the game (on the TV, with the controller).</param>
    public FullResolutionService(Func<AppSettings> settings, JsonFileStore<AppState> stateStore, RollingLog log,
        Action<string, string, NotifyKind> notify, Action<UserQuestion> ask, bool preview)
    {
        _currentSettings = settings;
        _stateStore = stateStore;
        _log = log;
        _notify = notify;
        _ask = ask;
        _preview = preview;
    }

    private AppSettings Settings => _currentSettings();

    /// <summary>Games are checked again (settings changed).</summary>
    public void Reset() => _fullResolutionChecked.Clear();

    /// <summary>Called for game windows on (or going to) the TV. Each game is checked once per run.</summary>
    public void Check(WindowInfo w, ScreenSnapshot screens)
    {
        FullResolutionMode mode = Settings.Games.FullResolution;
        if (mode == FullResolutionMode.Off || _preview || w.ExePath.Length == 0 || !_fullResolutionChecked.Add(w.ExePath))
        {
            return;
        }
        if (Settings.Games.NoFullResolutionExes.Contains(w.ExeName, StringComparer.OrdinalIgnoreCase))
        {
            return;   // the user chose so for this program
        }
        ScreenDetails? tv = screens.Screens.FirstOrDefault(s => string.Equals(s.Screen.HardwareId, Settings.Tv.ScreenId, StringComparison.OrdinalIgnoreCase));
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
        var seen = (W: tv.Screen.Bounds.Width * seenScale / tv.ScalePercent, H: tv.Screen.Bounds.Height * seenScale / tv.ScalePercent);
        try
        {
            if (DpiCompat.HasFullResolutionFlag(w.ExePath))
            {
                _log.Write($"{w.ExeName} sees the TV as {seen.W}x{seen.H}: the full-resolution setting is in place and applies when the game restarts");
                return;
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or SecurityException)
        {
            _log.Write($"couldn't read the scaling setting of {w.ExeName}: {e.Message}");
            return;
        }
        string game = w.Title.Length > 0 ? w.Title : w.ExeName;
        if (mode == FullResolutionMode.Automatic)
        {
            AddFullResolution(w, game, awareness, seen, tv.Screen.Bounds);
            return;
        }
        if (_stateStore.Load().Value.FullResolutionDeclined.Contains(w.ExePath, StringComparer.OrdinalIgnoreCase))
        {
            _log.Write($"{w.ExeName} sees the TV as {seen.W}x{seen.H}: you chose to keep its scaling");
            return;
        }
        AskFullResolution(w, game, awareness, seen, tv.Screen.Bounds);
    }

    private void AskFullResolution(WindowInfo w, string game, DpiAwareness awareness, (int W, int H) seen, ScreenRect tv)
    {
        _log.Write($"{w.ExeName} sees the TV as {seen.W}x{seen.H}: asking whether to use full resolution (after the game)");
        _ask(new UserQuestion("full resolution|" + w.ExePath, $"full resolution for {w.ExeName}", $"Full resolution for {game}?",
            $"It only sees the TV as {seen.W}×{seen.H}. With Windows' \"high DPI scaling: Application\" setting it can use " +
            $"{tv.Width}×{tv.Height} from its next start. At the desk its text may get smaller.",
            [
                ("Not for this game", () =>
                {
                    Remember(s => s with { FullResolutionDeclined = [.. s.FullResolutionDeclined.Append(w.ExePath).Distinct(StringComparer.OrdinalIgnoreCase)] });
                    _log.Write($"{w.ExeName}: you chose to keep its scaling");
                }),
                ("Use full resolution", () => AddFullResolution(w, game, awareness, seen, tv)),
            ],
            NoAnswer: () => _fullResolutionChecked.Remove(w.ExePath)));   // closed without answering: ask again later
    }

    private void AddFullResolution(WindowInfo w, string game, DpiAwareness awareness, (int W, int H) seen, ScreenRect tv)
    {
        try
        {
            if (!DpiCompat.AddFullResolutionFlag(w.ExePath))
            {
                _log.Write($"{w.ExeName} sees the TV as {seen.W}x{seen.H}, but you chose another scaling setting for it: left as it is");
                return;
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or SecurityException)
        {
            _log.Write($"couldn't set full resolution for {w.ExeName}: {e.Message}");
            return;
        }
        Remember(s => s with { FullResolutionExes = [.. s.FullResolutionExes.Append(w.ExePath).Distinct(StringComparer.OrdinalIgnoreCase)] });
        _log.Write($"{w.ExeName} ({awareness} DPI) saw the TV as {seen.W}x{seen.H}: Windows' \"high DPI scaling: Application\" setting added");
        _notify($"Restart {game} for full resolution",
            $"It only sees the TV as {seen.W}×{seen.H}. From its next start it can use {tv.Width}×{tv.Height}.",
            NotifyKind.Info);
    }

    /// <summary>Setting switched off: take the flag away from exactly the games the app gave it to.</summary>
    public void UndoIfOff()
    {
        if (Settings.Games.FullResolution != FullResolutionMode.Off || _preview)
        {
            return;
        }
        int removed = RemoveFullResolutionFlags();
        if (removed > 0)
        {
            _log.Write($"full resolution off: setting removed from {removed} game(s)");
        }
    }

    /// <summary>Removes the flag from the games the app gave it to. Returns how many.</summary>
    private int RemoveFullResolutionFlags()
    {
        AppState state = _stateStore.Load().Value;
        foreach (string exe in state.FullResolutionExes)
        {
            try
            {
                DpiCompat.RemoveFullResolutionFlag(exe);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or SecurityException)
            {
                _log.Write($"couldn't remove the full-resolution setting from {WindowInfo.ExeNameOf(exe)}: {e.Message}");
            }
        }
        Remember(s => s with { FullResolutionExes = [] });
        return state.FullResolutionExes.Count;
    }

    /// <summary>"Forget my answers": games the user said no to are asked again.</summary>
    public void ForgetAnswers()
    {
        Remember(s => s with { FullResolutionDeclined = [] });
        _fullResolutionChecked.Clear();
        _log.Write("full resolution: earlier answers forgotten");
    }

    private void Remember(Func<AppState, AppState> change)
    {
        if (!_stateStore.Update(change))
        {
            _log.Write("full resolution: couldn't save state.json (in use by another program, or the disk is full)");
        }
    }
}
