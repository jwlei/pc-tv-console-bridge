using System.Text.RegularExpressions;

namespace PcTvConsoleBridge.Core.Tv;

/// <summary>What "Learn PC input" found out about a TV.</summary>
/// <param name="InputSetting">Android secure setting that holds the current input (null when none changes).</param>
/// <param name="PcInputId">Its value on the PC input.</param>
/// <param name="ViewerActivity">The app in front while the PC is shown, when the built-in list doesn't know it.</param>
/// <param name="Quality">How well the PC can be told apart.</param>
/// <param name="Summary">One or two sentences for the user.</param>
public sealed record LearnedInput(string? InputSetting, string? PcInputId, string? ViewerActivity, LearnQuality Quality, string Summary);

public enum LearnQuality
{
    /// <summary>The PC input is told apart from every other input.</summary>
    Exact,

    /// <summary>Only "an input is shown" vs "something else": other HDMI inputs count as the PC too.</summary>
    AnyInput,

    /// <summary>Nothing told the two situations apart.</summary>
    Failed,
}

/// <summary>
/// "Learn PC input": compares two snapshots of the TV — on the PC, then on another input — and finds what tells the
/// PC apart: the app in front (the TV's input viewer) and an Android setting holding the current input. Works for any
/// Android/Google TV, not just the one it was developed on.
/// </summary>
public static partial class TvInputLearning
{
    /// <summary>"settings list secure" output → key/value pairs.</summary>
    public static IReadOnlyDictionary<string, string> ParseSettings(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            int eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0)
            {
                result[line[..eq]] = line[(eq + 1)..];
            }
        }
        return result;
    }

    /// <summary>"topResumedActivity=ActivityRecord{5af2 u0 com.x.y/.ui.TvActivity t531}" → "com.x.y/.ui.TvActivity"
    /// (<see cref="AdbTvOutput.FrontLine"/>: older Android words it differently).</summary>
    public static string? FrontActivity(string dumpsys)
    {
        ArgumentNullException.ThrowIfNull(dumpsys);
        return AdbTvOutput.FrontLine(dumpsys) is string line && ActivityRecord().Match(line) is { Success: true } m ? m.Groups[1].Value : null;
    }

    public static LearnedInput Learn(string frontOnPc, string settingsOnPc, string frontElsewhere, string settingsElsewhere)
    {
        string? viewerPc = FrontActivity(frontOnPc ?? "");
        string? viewerElse = FrontActivity(frontElsewhere ?? "");
        IReadOnlyDictionary<string, string> pc = ParseSettings(settingsOnPc ?? ""), other = ParseSettings(settingsElsewhere ?? "");

        if (viewerPc is null)
        {
            // Without the app in front the PC input can't be told from an app or the home screen: nothing learned here
            // would ever turn TV mode on.
            return new LearnedInput(null, null, null, LearnQuality.Failed,
                "The TV didn't say which app shows the PC. Make sure it is on and showing the PC in step 1, then try again. " +
                "If it keeps failing, choose \"Ping only\" as the detection.");
        }

        // A setting whose value differs between the two inputs, and looks like an input ID (short, safe characters).
        string? setting = pc
            .Where(kv => other.TryGetValue(kv.Key, out string? v) && v != kv.Value && SafeValue().IsMatch(kv.Value) &&
                         AdbTvOutput.IsSafeSettingName(kv.Key) && !Volatile().IsMatch(kv.Key))
            .Select(kv => kv.Key)
            .OrderBy(Rank)
            .ThenBy(k => k.Length)
            .FirstOrDefault(k => Rank(k) < 3);
        string? pcValue = setting is null ? null : pc[setting];

        // Remember the viewer only when the built-in list wouldn't recognise it.
        string? viewer = AdbTvOutput.Parse(frontOnPc!, null, null) != PcInput.Shown ? viewerPc : null;

        if (setting is not null)
        {
            return new LearnedInput(setting, pcValue, viewer, LearnQuality.Exact,
                $"Found it: the TV reports its input in \"{setting}\" (PC = {pcValue}), and shows inputs with {Short(viewerPc)}.");
        }
        if (viewerPc != viewerElse)
        {
            return new LearnedInput(null, null, viewer, LearnQuality.AnyInput,
                $"The TV shows inputs with {Short(viewerPc)}, but no setting tells which input. Other HDMI inputs will " +
                "count as the PC too. (Tip: for the second step, switch to another HDMI input, not the home screen.)");
        }
        return new LearnedInput(null, null, null, LearnQuality.Failed,
            "Nothing told the two apart. Make sure the TV really switched between the steps, then try again.");
    }

    /// <summary>Lower is more likely the input: names with "input", then "source", then "hdmi"; anything else is ignored.</summary>
    private static int Rank(string key) =>
        key.Contains("input", StringComparison.OrdinalIgnoreCase) ? 0
        : key.Contains("source", StringComparison.OrdinalIgnoreCase) ? 1
        : key.Contains("hdmi", StringComparison.OrdinalIgnoreCase) ? 2
        : 3;

    private static string Short(string activity) => activity.Length > 60 ? "…" + activity[^59..] : activity;

    [GeneratedRegex(@"ActivityRecord\{\S+\s+u\d+\s+(\S+/\S+?)(?:\s+t\d+)?\}", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ActivityRecord();

    [GeneratedRegex(@"^[A-Za-z0-9_.:-]{1,64}$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SafeValue();

    /// <summary>Settings that change all the time and must never be mistaken for the input.</summary>
    [GeneratedRegex(@"time|date|count|last_|_ms$|session|token|random|uuid|serial", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Volatile();
}
