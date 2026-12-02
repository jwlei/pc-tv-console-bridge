namespace PcTvConsoleBridge.Core;

/// <summary>Names and folders the app uses on the user's machine.</summary>
public static class AppIdentity
{
    public const string Name = "PlayBridge";
    public const string FolderName = "PlayBridge";

    /// <summary>The folder (and program) name before the app was called PlayBridge.</summary>
    public const string LegacyName = "PcTvConsoleBridge";

    /// <summary>"Local\" = per user session, so two users signed in at once each get their own copy.</summary>
    public const string SingleInstanceMutexName = @"Local\PlayBridge-8B1F4E2A-5C77-4D0E-9A63-2F1C0D9E7B41";

    /// <summary>Set by a second start: the running copy opens its Settings window.</summary>
    public const string OpenSettingsEventName = @"Local\PlayBridge-OpenSettings-8B1F4E2A";

    /// <summary>Set by "--exit": the running copy closes cleanly (used for updates).</summary>
    public const string ExitEventName = @"Local\PlayBridge-Exit-8B1F4E2A";

    /// <summary>Folder for settings.json, state.json and logs: %APPDATA%\PlayBridge. A folder from before the rename is
    /// moved there the first time (or used as it is when it can't be moved).</summary>
    public static string DataFolder(string appDataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDataRoot);
        string folder = Path.Combine(appDataRoot, FolderName);
        string legacy = Path.Combine(appDataRoot, LegacyName);
        if (!Directory.Exists(folder) && Directory.Exists(legacy))
        {
            try
            {
                Directory.Move(legacy, folder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return legacy;   // in use (an old copy still running): keep using it
            }
        }
        return folder;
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
