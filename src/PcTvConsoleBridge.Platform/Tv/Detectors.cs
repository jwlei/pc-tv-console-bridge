using System.Net;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.Platform.Tv;

/// <summary>The detector for the chosen method.</summary>
public static class TvDetectors
{
    public static ITvDetector Create(TvSettings tv)
    {
        ArgumentNullException.ThrowIfNull(tv);
        var address = new TvAddress(tv.Host, tv.FallbackIp);
        return tv.Detection switch
        {
            TvDetection.AndroidTvAdb => new AndroidTvAdbDetector(tv, address),
            TvDetection.PingOnly => new PingOnlyDetector(address),
            TvDetection.Roku => new RokuDetector(tv, address),
            TvDetection.LgWebOs => new LgDetector(tv, address),
            TvDetection.Cec => new CecDetector(tv),
            _ => new ManualDetector(),
        };
    }

    internal static readonly TimeSpan PingTimeout = TimeSpan.FromMilliseconds(900);
}

/// <summary>Manual: the app never knows on its own; only the hotkey, tray menu and Xbox button switch TV mode.</summary>
public sealed class ManualDetector : ITvDetector
{
    public Task<TvObservation> CheckAsync(CancellationToken cancel) => Task.FromResult(new TvObservation(true, PcInput.Unknown));
}

/// <summary>For TVs without ADB: answering ping = showing the PC.</summary>
public sealed class PingOnlyDetector(TvAddress address) : ITvDetector
{
    public async Task<TvObservation> CheckAsync(CancellationToken cancel)
    {
        IPAddress? ip = await address.GetAsync(cancel).ConfigureAwait(false);
        if (ip is null)
        {
            return TvObservation.NoAnswer;
        }
        bool answers = await TvPing.AnswersAsync(ip, TvDetectors.PingTimeout, cancel).ConfigureAwait(false);
        return new TvObservation(answers, answers ? PcInput.Shown : PcInput.NotShown);
    }
}

/// <summary>
/// Android/Google TV: ping for on/off, then ADB over the network for what is on screen. ADB stays authorised across
/// TV restarts; after a restart it needs "adb connect" again (done at most every 30 s).
/// </summary>
public sealed class AndroidTvAdbDetector(TvSettings tv, TvAddress address) : ITvDetector
{
    private static readonly TimeSpan AdbTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReconnectEvery = TimeSpan.FromSeconds(30);
    private DateTime _lastConnect = DateTime.MinValue;

    /// <summary>Last raw answer from the TV (for the Diagnostics screen and the "Learn PC input" wizard).</summary>
    public string LastOutput { get; private set; } = "";

    /// <summary>The TV's adb address ("ip:port") from the last check that reached it; null before.</summary>
    public string? Target { get; private set; }

    public async Task<TvObservation> CheckAsync(CancellationToken cancel)
    {
        IPAddress? ip = await address.GetAsync(cancel).ConfigureAwait(false);
        if (ip is null)
        {
            return TvObservation.NoAnswer;
        }
        if (!await TvPing.AnswersAsync(ip, TvDetectors.PingTimeout, cancel).ConfigureAwait(false))
        {
            return TvObservation.NoAnswer;
        }

        string target = $"{ip}:{tv.AdbPort}";
        Target = target;
        string command = AdbTvOutput.ShellCommand(tv.AdbInputSetting);
        ProcessResult r = await Task.Run(() => SafeProcess.Run(tv.AdbPath, ["-s", target, "shell", command], AdbTimeout, cancel), cancel)
            .ConfigureAwait(false);
        LastOutput = r.Output;
        PcInput input = r.TimedOut ? PcInput.Unknown : AdbTvOutput.Parse(r.Output, tv.AdbInputSetting, tv.PcInputId, tv.AdbViewerActivity);

        if (input == PcInput.Unknown && DateTime.UtcNow - _lastConnect > ReconnectEvery)
        {
            _lastConnect = DateTime.UtcNow;
            await Task.Run(() => SafeProcess.Run(tv.AdbPath, ["connect", target], AdbTimeout, cancel), cancel).ConfigureAwait(false);
        }
        return new TvObservation(true, input);
    }
}
