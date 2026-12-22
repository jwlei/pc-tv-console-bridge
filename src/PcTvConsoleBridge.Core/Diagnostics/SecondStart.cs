namespace PcTvConsoleBridge.Core.Diagnostics;

/// <summary>A copy of the app: its program file and version.</summary>
public sealed record AppCopy(string ExePath, Version Version);

/// <summary>What starting the app a second time means.</summary>
public static class SecondStart
{
    /// <summary>The app's process, also under a release's file name ("PlayBridge-1.2.0-win-x64").</summary>
    public static bool IsThisApp(string? processName) =>
        processName is not null &&
        (processName.Equals(AppIdentity.Name, StringComparison.OrdinalIgnoreCase) ||
         processName.StartsWith(AppIdentity.Name + "-", StringComparison.OrdinalIgnoreCase));

    /// <summary>True for another version from another file: an update was downloaded and started, so offer to switch to
    /// it. Otherwise the user just wants the running copy's Settings.</summary>
    public static bool IsOtherVersion(AppCopy? started, AppCopy? running) =>
        started is not null && running is not null && started.Version != running.Version &&
        !string.Equals(started.ExePath, running.ExePath, StringComparison.OrdinalIgnoreCase);
}
