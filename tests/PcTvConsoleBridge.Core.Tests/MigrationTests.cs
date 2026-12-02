using System.Text.Json.Nodes;
using PcTvConsoleBridge.Core.Input;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.Core.Tests;

public sealed class MigrationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pctv-migrate-" + Guid.NewGuid().ToString("N"));

    public MigrationTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(true, "Automatic")]
    [InlineData(false, "Off")]
    public void V1_full_resolution_switch_becomes_a_choice(bool on, string expected)
    {
        var root = new JsonObject { ["version"] = 1, ["games"] = new JsonObject { ["fullResolutionOnTv"] = on, ["autoDetect"] = false } };
        Assert.True(SettingsMigrations.Upgrade(root));
        Assert.Equal(SettingsMigrations.Current, root["version"]!.GetValue<int>());
        Assert.Equal(expected, root["games"]!["fullResolution"]!.GetValue<string>());
        Assert.Null(root["games"]!["fullResolutionOnTv"]);
        Assert.False(root["games"]!["autoDetect"]!.GetValue<bool>());   // other settings untouched
    }

    [Fact]
    public void V1_file_that_never_changed_it_keeps_the_old_default()
    {
        var root = new JsonObject { ["version"] = 1, ["tv"] = new JsonObject() };
        Assert.True(SettingsMigrations.Upgrade(root));
        Assert.Equal("Automatic", root["games"]!["fullResolution"]!.GetValue<string>());
    }

    [Fact]
    public void Current_and_newer_files_are_left_alone()
    {
        Assert.False(SettingsMigrations.Upgrade(new JsonObject { ["version"] = SettingsMigrations.Current }));
        Assert.False(SettingsMigrations.Upgrade(new JsonObject { ["version"] = SettingsMigrations.Current + 5 }));
    }

    [Fact]
    public void Old_file_is_upgraded_saved_and_kept_as_a_copy()
    {
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{ "version": 1, "tv": { "offDelaySeconds": 20 }, "games": { "fullResolutionOnTv": true } }""");
        (AppSettings s, LoadOutcome o) = SettingsStore.Open(path).Load();
        Assert.Equal(LoadOutcome.Upgraded, o);
        Assert.Equal(FullResolutionMode.Automatic, s.Games.FullResolution);
        Assert.Equal(20, s.Tv.OffDelaySeconds);
        Assert.True(File.Exists(path + ".before-upgrade"));
        Assert.Equal(LoadOutcome.Loaded, SettingsStore.Open(path).Load().Outcome);   // saved back in the new format
    }

    [Fact]
    public void New_users_are_asked_and_get_hotkeys_every_keyboard_has()
    {
        var s = new AppSettings();
        Assert.Equal(FullResolutionMode.Ask, s.Games.FullResolution);
        Assert.Equal(SettingsMigrations.Current, s.Version);
        foreach (string hotkey in new[] { s.General.ToggleTvModeHotkey, s.General.MoveWindowHotkey, s.General.MouseLockHotkey })
        {
            Assert.NotNull(Hotkey.Parse(hotkey));
            Assert.DoesNotContain("Oem", hotkey, StringComparison.OrdinalIgnoreCase);
        }
        Assert.True(s.Tv.StopAdbOnExit);
        Assert.Empty(SettingsValidator.Validate(s));
    }
}
