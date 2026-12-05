using System.Text.Json;
using System.Text.Json.Nodes;

namespace PcTvConsoleBridge.Core.Launchers;

/// <summary>
/// Edits Playnite Fullscreen's settings file (fullscreenConfig.json) before a start: which screen it opens on and,
/// optionally, the filter preset it opens with. Playnite rewrites this file when it exits, so it is only edited while
/// Fullscreen mode is closed. Unknown fields are kept as they are.
/// <para>The screen: "Monitor" is a position in Windows' screen list, and Windows reorders that list when the main
/// display changes (the TV was 2, then 1, on the same PC). So when the TV is Windows' main display, Playnite's own
/// "UsePrimaryDisplay" is switched on: Playnite then finds the TV whatever the order, also when the screens change
/// while it runs. Otherwise it is switched off and "Monitor" is set.</para>
/// </summary>
public static class PlayniteConfig
{
    /// <summary>Returns the new file text, or null when nothing needs to change (or the text isn't a JSON object).</summary>
    public static string? Prepare(string json, TvScreenSpot tv, string? startFilterPresetId, bool installedOnlyFilter)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true }) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
        if (root is null)
        {
            return null;
        }

        bool changed = false;
        if (tv.Index >= 0)
        {
            if (Get<int?>(root, "Monitor") != tv.Index)
            {
                root["Monitor"] = tv.Index;
                changed = true;
            }
            // Written when the TV is the main display; taken away again only where it is set (older Playnite
            // versions don't have it).
            bool usePrimary = Get<bool?>(root, "UsePrimaryDisplay") == true;
            if (usePrimary != tv.IsMain)
            {
                root["UsePrimaryDisplay"] = tv.IsMain;
                changed = true;
            }
        }
        if (!string.IsNullOrEmpty(startFilterPresetId))
        {
            if (Get<string>(root, "SelectedFilterPreset") != startFilterPresetId)
            {
                root["SelectedFilterPreset"] = startFilterPresetId;
                changed = true;
            }
            if (installedOnlyFilter)
            {
                // Playnite remembers the last filter separately from the preset: put the preset's own filter back
                // (installed games, sorted by name).
                var filter = new JsonObject
                {
                    ["UseAndFilteringStyle"] = false, ["IsInstalled"] = true, ["IsUnInstalled"] = false,
                    ["Hidden"] = false, ["Favorite"] = false,
                };
                var view = new JsonObject { ["SortingOrder"] = 0, ["SortingOrderDirection"] = 0 };
                if (!JsonNode.DeepEquals(root["FilterSettings"], filter))
                {
                    root["FilterSettings"] = filter;
                    changed = true;
                }
                if (!JsonNode.DeepEquals(root["ViewSettings"], view))
                {
                    root["ViewSettings"] = view;
                    changed = true;
                }
            }
        }
        return changed ? root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) : null;
    }

    private static T? Get<T>(JsonObject o, string key)
    {
        try
        {
            return o[key] is JsonNode n ? n.GetValue<T>() : default;
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            return default;
        }
    }
}
