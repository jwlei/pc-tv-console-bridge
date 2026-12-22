using System.Text.RegularExpressions;

namespace PcTvConsoleBridge.Core.Tv;

/// <summary>
/// Asks an Android/Google TV over ADB what it shows, and reads the answer.
/// Rule: the TV shows the PC when its input viewer (the app that shows HDMI inputs) is in front AND, when the TV
/// reports its current input in a setting, that input is the PC's.
/// </summary>
public static partial class AdbTvOutput
{
    /// <summary>Which app is in front, and whether the TV is awake. Every line naming a resumed activity: what it is
    /// called depends on the Android version, and <see cref="FrontLine"/> picks the right one.</summary>
    public const string FrontCommand = "dumpsys activity activities | grep ResumedActivity; dumpsys power | grep mWakefulness=";

    /// <summary>Android 13 and later: only there while the TV is awake.</summary>
    private const string FrontName = "topResumedActivity=";

    /// <summary>Android 10–12 "ResumedActivity:" (per screen) next to "mResumedActivity:" (per app stack, so also apps
    /// behind the front one), older only the last. In standby they can go on naming the app that was in front: a
    /// sleeping Android 14 TV does.</summary>
    private static readonly string[] OlderFrontNames = ["ResumedActivity:", "mResumedActivity:"];

    /// <summary>The line of a <see cref="FrontCommand"/> answer that names the app in front; null when none does
    /// (standby, nothing in front, or an Android that words it differently).</summary>
    public static string? FrontLine(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        string[] lines = [.. output.Split('\n').Select(l => l.Trim())];
        string? wakefulness = lines.FirstOrDefault(l => l.StartsWith("mWakefulness=", StringComparison.Ordinal))?["mWakefulness=".Length..];
        if (wakefulness is "Asleep" or "Dozing")
        {
            return null;
        }
        // The older names count only when the TV says it is awake.
        IEnumerable<string> names = wakefulness is null ? [FrontName] : [FrontName, .. OlderFrontNames];
        return names.Select(name => lines.FirstOrDefault(l => l.StartsWith(name, StringComparison.Ordinal) &&
            l.Contains("ActivityRecord{", StringComparison.Ordinal))).FirstOrDefault(l => l is not null);
    }

    /// <summary>The command run in the TV's shell. <paramref name="inputSetting"/> must be validated
    /// (<see cref="Settings.SettingsValidator"/>): it becomes part of a shell command on the TV.</summary>
    public static string ShellCommand(string? inputSetting)
    {
        if (string.IsNullOrEmpty(inputSetting))
        {
            return FrontCommand;
        }
        if (!SafeSettingName().IsMatch(inputSetting))
        {
            throw new ArgumentException("Unsafe setting name.", nameof(inputSetting));
        }
        return FrontCommand + "; settings get secure " + inputSetting;
    }

    public static bool IsSafeSettingName(string? name) => !string.IsNullOrEmpty(name) && SafeSettingName().IsMatch(name);

    /// <summary>adb couldn't reach the TV (offline, unauthorised, not connected).</summary>
    public static bool IsConnectionError(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return ConnectionError().IsMatch(output);
    }

    /// <summary>The device serials "adb devices" lists (any state: device, offline, unauthorized). Lines adb prints
    /// about its own server ("* daemon started successfully") and the header are skipped.</summary>
    public static IReadOnlyList<string> DeviceSerials(string devicesOutput)
    {
        ArgumentNullException.ThrowIfNull(devicesOutput);
        var serials = new List<string>();
        foreach (string raw in devicesOutput.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('*') || line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            string[] parts = line.Split((char[])['\t', ' '], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                serials.Add(parts[0]);
            }
        }
        return serials;
    }

    /// <param name="viewerActivity">The TV's own input viewer, learned by "Learn PC input" when the built-in list
    /// doesn't know it; null = the built-in list.</param>
    public static PcInput Parse(string output, string? inputSetting, string? pcInputId, string? viewerActivity = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (output.Length == 0 || IsConnectionError(output))
        {
            return PcInput.Unknown;
        }
        bool viewerInFront = FrontLine(output) is string front &&
            (InputViewer().IsMatch(front) ||
             (!string.IsNullOrEmpty(viewerActivity) && front.Contains(viewerActivity, StringComparison.OrdinalIgnoreCase)));
        if (string.IsNullOrEmpty(inputSetting) || string.IsNullOrEmpty(pcInputId))
        {
            return viewerInFront ? PcInput.Shown : PcInput.NotShown;
        }
        bool onPcInput = Regex.IsMatch(output, @"^\s*" + Regex.Escape(pcInputId) + @"\s*$",
            RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return viewerInFront && onPcInput ? PcInput.Shown : PcInput.NotShown;
    }

    /// <summary>Apps that show an HDMI/TV input full screen (TCL, Google TV, Android TV Live Channels).</summary>
    [GeneratedRegex(@"InternalTvActivity|com\.tcl\.(?:tv|tvinput|live)|LiveTv|\.TvActivity|com\.google\.android\.tv\.(?:input|livetv)|com\.android\.tv/",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex InputViewer();

    [GeneratedRegex(@"error:|not found|offline|unauthorized|no devices|cannot connect|failed to connect",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ConnectionError();

    [GeneratedRegex(@"^[A-Za-z0-9_.]{1,128}$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SafeSettingName();
}

/// <summary>Finds out whether the TV is on and showing the PC. Implementations never throw for network
/// problems: they report <see cref="TvObservation.NoAnswer"/> or <see cref="PcInput.Unknown"/>.</summary>
public interface ITvDetector
{
    Task<TvObservation> CheckAsync(CancellationToken cancel);
}
