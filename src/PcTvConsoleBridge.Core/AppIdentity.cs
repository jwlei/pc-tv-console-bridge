namespace PcTvConsoleBridge.Core;

/// <summary>Names and folders the app uses on the user's machine.</summary>
public static class AppIdentity
{
    public const string FolderName = "PcTvConsoleBridge";

    /// <summary>"Local\" = per user session, so two users signed in at once each get their own copy.</summary>
    public const string SingleInstanceMutexName = @"Local\PcTvConsoleBridge-8B1F4E2A-5C77-4D0E-9A63-2F1C0D9E7B41";

    /// <summary>Set by a second start: the running copy opens its Settings window.</summary>
    public const string OpenSettingsEventName = @"Local\PcTvConsoleBridge-OpenSettings-8B1F4E2A";

    /// <summary>Set by "--exit": the running copy closes cleanly (used for updates).</summary>
    public const string ExitEventName = @"Local\PcTvConsoleBridge-Exit-8B1F4E2A";

    /// <summary>Folder for settings.json, state.json and logs: %APPDATA%\PcTvConsoleBridge.</summary>
    public static string DataFolder(string appDataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDataRoot);
        return Path.Combine(appDataRoot, FolderName);
    }
}

/// <summary>The app's files under one data folder.</summary>
public sealed record AppPaths(string DataFolder)
{
    public static AppPaths ForCurrentUser() =>
        new(AppIdentity.DataFolder(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));

    public string SettingsFile => Path.Combine(DataFolder, "settings.json");
    public string StateFile => Path.Combine(DataFolder, "state.json");
    public string LogFile => Path.Combine(DataFolder, "logs", "bridge.log");
}
