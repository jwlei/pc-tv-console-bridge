using System.Text.RegularExpressions;

namespace PcTvConsoleBridge.Core.Tv;

/// <summary>
/// Asks an Android/Google TV over ADB what it shows, and reads the answer.
/// Rule: the TV shows the PC when its input viewer (the app that shows HDMI inputs) is in front AND, when the TV
/// reports its current input in a setting, that input is the PC's.
/// </summary>
public static partial class AdbTvOutput
{
    /// <summary>The command run in the TV's shell. <paramref name="inputSetting"/> must be validated
    /// (<see cref="Settings.SettingsValidator"/>): it becomes part of a shell command on the TV.</summary>
    public static string ShellCommand(string? inputSetting)
    {
        const string front = "dumpsys activity activities | grep -m1 topResumedActivity";
        if (string.IsNullOrEmpty(inputSetting))
        {
            return front;
        }
        if (!SafeSettingName().IsMatch(inputSetting))
        {
            throw new ArgumentException("Unsafe setting name.", nameof(inputSetting));
        }
        return front + "; settings get secure " + inputSetting;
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
        bool viewerInFront = string.IsNullOrEmpty(viewerActivity)
            ? InputViewer().IsMatch(output)
            : output.Contains(viewerActivity, StringComparison.OrdinalIgnoreCase) || InputViewer().IsMatch(output);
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
