namespace PcTvConsoleBridge.Core.Launchers;

/// <summary>
/// The loading screen's time estimate, learned from how long the console home really took to appear the last few
/// times (kept in state.json). The median of the last <see cref="Keep"/> times, so one slow start (an update, a cold
/// disk) doesn't spoil it.
/// </summary>
public static class LoadingEta
{
    public const int Keep = 7;
    public static readonly TimeSpan DefaultStart = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan DefaultReturn = TimeSpan.FromSeconds(4);
    private const double MinSeconds = 1.5, MaxSeconds = 60;

    /// <summary>The expected time: the median of the history, or the default when there is none.</summary>
    public static TimeSpan Expected(IReadOnlyList<double> history, bool starting)
    {
        ArgumentNullException.ThrowIfNull(history);
        double[] valid = [.. history.Where(IsPlausible).Order()];
        if (valid.Length == 0)
        {
            return starting ? DefaultStart : DefaultReturn;
        }
        double median = valid.Length % 2 == 1 ? valid[valid.Length / 2] : (valid[(valid.Length / 2) - 1] + valid[valid.Length / 2]) / 2;
        return TimeSpan.FromSeconds(Math.Round(median, 1));
    }

    /// <summary>The history with this time added (implausible times are ignored), at most <see cref="Keep"/> long.</summary>
    public static IReadOnlyList<double> Add(IReadOnlyList<double> history, TimeSpan took)
    {
        ArgumentNullException.ThrowIfNull(history);
        double seconds = Math.Round(took.TotalSeconds, 1);
        if (!IsPlausible(seconds))
        {
            return history;
        }
        return [.. history.Append(seconds).TakeLast(Keep)];
    }

    private static bool IsPlausible(double seconds) => double.IsFinite(seconds) && seconds is >= MinSeconds and <= MaxSeconds;

    /// <summary>
    /// How full the bar is (0–1) after <paramref name="elapsed"/>: eases out to 90 % at the expected time, then creeps
    /// towards 97 % (it never claims to be done; it fills when the console home is really there).
    /// </summary>
    public static double Progress(TimeSpan elapsed, TimeSpan expected)
    {
        double t = Math.Max(0, elapsed.TotalSeconds), e = Math.Max(1, expected.TotalSeconds);
        return t <= e
            ? 0.90 * (1 - Math.Pow(1 - (t / e), 1.7))
            : 0.90 + (0.07 * (1 - Math.Exp(-(t - e) / 6)));
    }

    /// <summary>The words right of the bar: "About 6 s left", "Almost there", "Taking a little longer".</summary>
    public static string Remaining(TimeSpan elapsed, TimeSpan expected)
    {
        double t = elapsed.TotalSeconds, e = expected.TotalSeconds;
        if (t > e + 4)
        {
            return Localization.Tr("Taking a little longer");
        }
        if (t < e - 0.5)
        {
            return Localization.Tr("About {0} s left", Math.Max(1, (int)Math.Ceiling(e - t)));
        }
        return Localization.Tr("Almost there");
    }
}
