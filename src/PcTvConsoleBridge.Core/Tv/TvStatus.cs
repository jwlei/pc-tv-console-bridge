using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.Core.Tv;

/// <summary>The one line about the TV in the tray menu and the log.</summary>
public static class TvStatus
{
    public static string For(TvObservation check, TvDetection detection) =>
        !check.Answers ? "TV is off (not answering)"
        : check.Input switch
        {
            PcInput.Shown => "TV is showing the PC",
            PcInput.NotShown => "TV is on another input",
            _ => $"TV is on; couldn't ask what it shows ({MethodName(detection)})",
        };

    private static string MethodName(TvDetection detection) => detection switch
    {
        TvDetection.AndroidTvAdb => "ADB",
        TvDetection.Roku => "Roku",
        TvDetection.LgWebOs => "LG webOS",
        TvDetection.Cec => "HDMI-CEC",
        TvDetection.PingOnly => "ping",
        _ => "no detection",
    };
}
