using System.Diagnostics;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Processes;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.Platform.Launchers;

/// <summary>
/// Playnite as the console home. Running Playnite.FullscreenApp.exe does the right thing in every case (Playnite's own
/// behaviour): not running → starts Fullscreen; Desktop running → switches to Fullscreen; Fullscreen running → to the
/// front. "Background" = Fullscreen closed and Playnite Desktop started in the tray.
/// </summary>
public sealed class PlayniteHome(PlayniteSettings settings, Action<string> log) : IConsoleHome
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(15);

    public string Name => "Playnite";
    public bool MovesByRestart => true;
    public bool AlwaysFullScreen => true;

    public string Folder => settings.InstallFolder.Length > 0
        ? settings.InstallFolder
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Playnite");

    private string FullscreenExePath => Path.Combine(Folder, "Playnite.FullscreenApp.exe");
    private string DesktopExePath => Path.Combine(Folder, "Playnite.DesktopApp.exe");

    /// <summary>Installed Playnite keeps its settings in %APPDATA%\Playnite; the portable one next to the program.</summary>
    public string ConfigPath
    {
        get
        {
            string portable = Path.Combine(Folder, "fullscreenConfig.json");
            return File.Exists(portable)
                ? portable
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Playnite", "fullscreenConfig.json");
        }
    }

    public bool IsMainWindow(WindowInfo w) => PlayniteRules.IsFullscreenMain(w);
    public bool IsOverlay(WindowInfo w) => PlayniteRules.IsOverlay(w);

    public IReadOnlyList<WindowInfo> SatelliteWindows(IReadOnlyList<WindowInfo> all, ScreenLayout layout, bool gameOnTv) =>
        PlayniteRules.SatelliteWindows(all, layout, gameOnTv);

    public WindowInfo? MainWindowOffTv(IReadOnlyList<WindowInfo> all, ScreenLayout layout) => PlayniteRules.MainWindowOffTv(all, layout);

    public bool IsRunning() => SafeProcess.IsRunning(PlayniteRules.FullscreenExe);

    /// <summary>
    /// Fullscreen running for a while without any visible window: usually an earlier Playnite stuck while closing (it
    /// waits for a library import), and a new start waits for it.
    /// </summary>
    public string? StartProblem()
    {
        Process[] running = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(PlayniteRules.FullscreenExe));
        try
        {
            var visible = new WindowReader().ReadAll(ScreenReader.Read())
                .Where(w => w.ExeName == PlayniteRules.FullscreenExe && w.IsVisible && !w.IsCloaked)
                .Select(w => w.ProcessId).ToHashSet();
            foreach (Process p in running)
            {
                try
                {
                    if (!visible.Contains(p.Id) && DateTime.Now - p.StartTime > TimeSpan.FromSeconds(40))
                    {
                        return "Playnite is still running without a window, probably stuck while closing. Close it in Task " +
                               "Manager, then press the Xbox button.";
                    }
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // exited meanwhile, or not ours to read
                }
            }
            return null;
        }
        finally
        {
            foreach (Process p in running)
            {
                p.Dispose();
            }
        }
    }

    public Task<bool> OpenAsync(TvScreenSpot tv, CancellationToken cancel)
    {
        bool starting = !IsRunning();
        if (starting)
        {
            PrepareConfig(tv);   // right screen + start preset, only while Fullscreen is closed
        }
        if (!SafeProcess.Start(FullscreenExePath))
        {
            log($"couldn't start {FullscreenExePath} ({SafeProcess.CheckExe(FullscreenExePath) ?? "start failed"})");
            return Task.FromResult(false);
        }
        return Task.FromResult(starting);
    }

    public async Task CloseToBackgroundAsync(Func<bool> stillWanted, CancellationToken cancel)
    {
        if (!IsRunning())
        {
            return;
        }
        var reader = new WindowReader();
        foreach (WindowInfo w in reader.ReadAll(ScreenReader.Read()).Where(w => w.ExeName == PlayniteRules.FullscreenExe && w.IsMainWindow))
        {
            WindowCommands.Close(w.Handle);
        }
        if (!await WaitForExitAsync(PlayniteRules.FullscreenExe, CloseTimeout, cancel).ConfigureAwait(false))
        {
            log("Playnite Fullscreen didn't close within 15 s");
            return;
        }
        await StartInTrayAsync(stillWanted, cancel).ConfigureAwait(false);
    }

    private async Task StartInTrayAsync(Func<bool> stillWanted, CancellationToken cancel)
    {
        await Task.Delay(1500, cancel).ConfigureAwait(false);
        if (!stillWanted())
        {
            log("Playnite: Fullscreen closed, but it is wanted on the TV again: Desktop not started");
            return;
        }
        SafeProcess.Start(DesktopExePath, ["--startclosedtotray", "--hidesplashscreen"]);
        log("Playnite: Fullscreen closed, Desktop started in the tray");
    }

    /// <summary>Closes Fullscreen and starts it again (on the TV: the screen is fixed in its settings first).</summary>
    public async Task<bool> RestartAsync(Func<TvScreenSpot> tv, Func<bool> stillWanted, CancellationToken cancel)
    {
        foreach (WindowInfo w in new WindowReader().ReadAll(ScreenReader.Read()).Where(w => w.ExeName == PlayniteRules.FullscreenExe && w.IsMainWindow))
        {
            WindowCommands.Close(w.Handle);
        }
        if (!await WaitForExitAsync(PlayniteRules.FullscreenExe, CloseTimeout, cancel).ConfigureAwait(false))
        {
            return false;
        }
        if (stillWanted())
        {
            await OpenAsync(tv(), cancel).ConfigureAwait(false);
        }
        else
        {
            await StartInTrayAsync(() => !stillWanted(), cancel).ConfigureAwait(false);   // the TV left meanwhile
        }
        return true;
    }

    public void AfterStopped(TvScreenSpot tv) => PrepareConfig(tv);

    private void PrepareConfig(TvScreenSpot tv)
    {
        if (IsRunning())
        {
            return;   // Playnite rewrites the file when it exits
        }
        string path = ConfigPath;
        try
        {
            if (!File.Exists(path))
            {
                return;
            }
            string text = File.ReadAllText(path);
            string? updated = PlayniteConfig.Prepare(text, tv, settings.StartFilterPresetId, settings.StartFilterInstalledOnly);
            if (updated is null)
            {
                return;
            }
            string temp = path + ".pctv.tmp";
            File.WriteAllText(temp, updated);
            File.Move(temp, path, overwrite: true);
            log((tv.Index < 0 ? "Playnite: screen left as it is (the TV isn't connected now)"
                    : tv.IsMain ? "Playnite: next start on the main display (the TV)" : $"Playnite: next start on screen {tv.Index}") +
                (settings.StartFilterPresetId.Length > 0 ? ", with the start preset" : ""));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log("Playnite: couldn't update its settings: " + e.Message);
        }
    }

    private static async Task<bool> WaitForExitAsync(string exe, TimeSpan timeout, CancellationToken cancel)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (!SafeProcess.IsRunning(exe))
            {
                return true;
            }
            await Task.Delay(250, cancel).ConfigureAwait(false);
        }
        return !SafeProcess.IsRunning(exe);
    }
}
