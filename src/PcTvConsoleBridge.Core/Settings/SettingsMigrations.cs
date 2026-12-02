using System.Text.Json.Nodes;

namespace PcTvConsoleBridge.Core.Settings;

/// <summary>
/// Upgrades settings.json files written by older versions, step by step, before they are read. Each step changes the
/// raw JSON (renamed or reshaped settings) and raises "version". Unknown fields are left alone; a file from a newer
/// version is read as it is.
/// </summary>
public static class SettingsMigrations
{
    /// <summary>The settings version this build writes.</summary>
    public const int Current = 2;

    /// <summary>Returns true when the file was changed (the caller saves it back).</summary>
    public static bool Upgrade(JsonObject root)
    {
        ArgumentNullException.ThrowIfNull(root);
        int version = root["version"] is JsonValue v && v.TryGetValue(out int n) ? n : 1;
        int start = version;
        if (version < 2)
        {
            V1ToV2(root);
            version = 2;
        }
        if (version == start)
        {
            return false;
        }
        root["version"] = version;
        return true;
    }

    /// <summary>v2: "games.fullResolutionOnTv" (on/off, on by default) became "games.fullResolution" (Off / Ask /
    /// Automatic, Ask by default). Existing users keep what they had: on (also when never changed) = Automatic.</summary>
    private static void V1ToV2(JsonObject root)
    {
        if (root["games"] is not JsonObject games)
        {
            games = new JsonObject();
            root["games"] = games;
        }
        bool on = games["fullResolutionOnTv"] is not JsonValue old || !old.TryGetValue(out bool value) || value;
        games["fullResolution"] ??= on ? nameof(FullResolutionMode.Automatic) : nameof(FullResolutionMode.Off);
        games.Remove("fullResolutionOnTv");
    }
}

/// <summary>The settings file store, with upgrades of older files.</summary>
public static class SettingsStore
{
    public static JsonFileStore<AppSettings> Open(string path) => new(path, SettingsMigrations.Upgrade);
}
