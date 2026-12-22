using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Placement;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.Core.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pctv-tests-" + Guid.NewGuid().ToString("N"));

    public StorageTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var store = new JsonFileStore<AppSettings>(Path.Combine(_dir, "settings.json"));
        (AppSettings s, LoadOutcome o) = store.Load();
        Assert.Equal(LoadOutcome.Missing, o);
        Assert.Equal(TvDetection.Manual, s.Tv.Detection);
        Assert.Equal(10, s.Tv.OffDelaySeconds);
    }

    [Fact]
    public void Settings_round_trip_with_readable_enums_and_no_temp_file_left()
    {
        string path = Path.Combine(_dir, "sub", "settings.json");
        var store = new JsonFileStore<AppSettings>(path);
        var s = new AppSettings
        {
            Tv = new TvSettings { ScreenId = "TVX0001", Detection = TvDetection.AndroidTvAdb, Host = "living-room-tv" },
            Games = new GameSettings { ExtraFolders = [@"D:\Games\"] },
        };
        store.Save(s);

        string json = File.ReadAllText(path);
        Assert.Contains("\"detection\": \"AndroidTvAdb\"", json, StringComparison.Ordinal);
        Assert.False(File.Exists(path + ".tmp"));

        (AppSettings back, LoadOutcome o) = store.Load();
        Assert.Equal(LoadOutcome.Loaded, o);
        Assert.Equal("living-room-tv", back.Tv.Host);
        Assert.Equal([@"D:\Games\"], back.Games.ExtraFolders);
    }

    [Fact]
    public void State_with_placements_round_trips()
    {
        var store = new JsonFileStore<AppState>(Path.Combine(_dir, "state.json"));
        store.Save(new AppState
        {
            SoundOnTv = ["foo.exe"],
            Placements = new Dictionary<string, SavedPlacement> { ["foo.exe|tv"] = new("TVX0001", 1, 2, 300, 400, true) },
        });
        AppState back = store.Load().Value;
        Assert.Equal(["foo.exe"], back.SoundOnTv);
        Assert.Equal(new SavedPlacement("TVX0001", 1, 2, 300, 400, true), back.Placements["foo.exe|tv"]);
    }

    [Fact]
    public void Update_changes_only_what_is_asked_and_keeps_earlier_updates()
    {
        var store = new JsonFileStore<AppState>(Path.Combine(_dir, "state.json"));
        Assert.True(store.Update(s => s with { DisplaysChanged = true }));
        Assert.True(store.Update(s => s with { HdrTurnedOn = true, HdrScreenId = "TVX0001" }));
        AppState back = store.Load().Value;
        Assert.True(back.DisplaysChanged);
        Assert.Equal((true, "TVX0001"), (back.HdrTurnedOn, back.HdrScreenId));
    }

    [Fact]
    public void Update_without_a_change_writes_nothing()
    {
        string path = Path.Combine(_dir, "state.json");
        var store = new JsonFileStore<AppState>(path);
        Assert.True(store.Update(s => s with { DisplaysChanged = false }));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Update_of_a_locked_file_says_so_instead_of_throwing()
    {
        string path = Path.Combine(_dir, "state.json");
        var store = new JsonFileStore<AppState>(path);
        store.Save(new AppState { DisplaysChanged = true });
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(store.Update(s => s with { DisplaysChanged = false }));
        }
        Assert.True(store.Load().Value.DisplaysChanged);   // untouched, and not set aside as broken
    }

    [Fact]
    public void Broken_file_is_set_aside_and_defaults_used()
    {
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ this is not json");
        (AppSettings s, LoadOutcome o) = new JsonFileStore<AppSettings>(path).Load();
        Assert.Equal(LoadOutcome.Corrupt, o);
        Assert.NotNull(s);
        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(_dir, "settings.json.bad-*"));
    }

    [Fact]
    public void Comments_and_trailing_commas_are_accepted()
    {
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """
            {
              // hand-edited
              "tv": { "offDelaySeconds": 30, },
            }
            """);
        Assert.Equal(30, new JsonFileStore<AppSettings>(path).Load().Value.Tv.OffDelaySeconds);
    }

    [Fact]
    public void Log_writes_single_lines_and_rolls_over()
    {
        string path = Path.Combine(_dir, "logs", "bridge.log");
        var log = new RollingLog(path, maxBytes: 1024, clock: () => new DateTime(2026, 12, 1, 8, 30, 0, DateTimeKind.Local));
        log.Write("title with\r\nnew line");
        Assert.Equal("2026-12-01 08:30:00 title with  new line", File.ReadAllLines(path).Single());

        for (int i = 0; i < 40; i++)
        {
            log.Write(new string('x', 60));
        }
        Assert.True(File.Exists(log.OlderFilePath));
        Assert.True(new FileInfo(path).Length < 1024 + 100);
    }
}

public class SettingsValidatorTests
{
    private static readonly AppSettings Good = new()
    {
        Tv = new TvSettings
        {
            ScreenId = "TVX0001",
            Detection = TvDetection.AndroidTvAdb,
            Host = "living-room-tv",
            AdbPath = @"C:\Tools\platform-tools\adb.exe",
            PcInputId = "15",
            AdbInputSetting = "vendor_tv_input_current",
        },
    };

    [Fact]
    public void Defaults_are_valid()
    {
        Assert.Empty(SettingsValidator.Validate(new AppSettings()));
    }

    [Fact]
    public void Complete_adb_setup_is_valid()
    {
        Assert.Empty(SettingsValidator.Validate(Good));
    }

    [Theory]
    [InlineData("tv & calc")]
    [InlineData("tv;rm")]
    [InlineData("-oProxyCommand=x")]
    [InlineData("tv name")]
    [InlineData("\"tv\"")]
    public void Hosts_that_a_command_line_could_misread_are_rejected(string host)
    {
        Assert.False(SettingsValidator.IsValidHost(host));
        Assert.NotEmpty(SettingsValidator.Validate(Good with { Tv = Good.Tv with { Host = host } }));
    }

    [Theory]
    [InlineData("living-room-tv")]
    [InlineData("tv.local")]
    [InlineData("192.168.1.50")]
    [InlineData("fe80::1")]
    public void Normal_hosts_are_accepted(string host)
    {
        Assert.True(SettingsValidator.IsValidHost(host));
    }

    [Theory]
    [InlineData("adb.exe")]                     // not a full path
    [InlineData(@"C:\Tools\adb")]              // not an .exe
    [InlineData(@"C:\Tools\adb.exe"" & calc")] // quote
    [InlineData(@"\\server\share\adb.exe")]   // someone else's computer
    [InlineData("//server/share/adb.exe")]
    [InlineData(@"\\?\UNC\server\share\adb.exe")]
    [InlineData("")]
    public void Adb_path_must_be_a_full_exe_path(string path)
    {
        Assert.Contains(SettingsValidator.Validate(Good with { Tv = Good.Tv with { AdbPath = path } }),
            e => e.Contains("adb.exe", StringComparison.Ordinal));
    }

    [Fact]
    public void Pc_input_id_is_a_safe_token()
    {
        Assert.NotEmpty(SettingsValidator.Validate(Good with { Tv = Good.Tv with { PcInputId = "15; reboot" } }));
        Assert.NotEmpty(SettingsValidator.Validate(Good with { Tv = Good.Tv with { PcInputId = "" } }));
    }

    [Fact]
    public void Input_setting_name_must_be_safe()
    {
        Assert.NotEmpty(SettingsValidator.Validate(Good with { Tv = Good.Tv with { AdbInputSetting = "x; reboot" } }));
    }

    [Fact]
    public void Invalid_hotkey_is_reported()
    {
        Assert.NotEmpty(SettingsValidator.Validate(new AppSettings { General = new GeneralSettings { MouseLockHotkey = "Z" } }));
    }

    [Fact]
    public void Ranges_are_checked()
    {
        Assert.NotEmpty(SettingsValidator.Validate(Good with { Tv = Good.Tv with { AdbPort = 0 } }));
        Assert.NotEmpty(SettingsValidator.Validate(Good with { Tv = Good.Tv with { OffDelaySeconds = -1 } }));
    }

    [Fact]
    public void Whole_drive_game_folder_is_rejected()
    {
        Assert.NotEmpty(SettingsValidator.Validate(new AppSettings { Games = new GameSettings { ExtraFolders = [@"C:\"] } }));
    }
}

public class HardwareIdTests
{
    [Theory]
    [InlineData(@"MONITOR\XYZ5678\{4d36e96e-e325-11ce-bfc1-08002be10318}\0003", "XYZ5678")]
    [InlineData(@"monitor\ABC1234", "ABC1234")]
    [InlineData(@"MONITOR\\x", null)]
    [InlineData(@"PCI\VEN_10DE", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void From_monitor_device_id(string? deviceId, string? expected)
    {
        Assert.Equal(expected, Geometry.HardwareIds.FromMonitorDeviceId(deviceId));
    }

    [Theory]
    [InlineData(@"\\?\DISPLAY#XYZ5678#5&1a2b3c&0&UID4352#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", "XYZ5678")]
    [InlineData(@"\\?\display#abc1234", "abc1234")]
    [InlineData(@"\\?\DISPLAY##x", null)]
    [InlineData(@"\\?\PCI#VEN_10DE", null)]
    [InlineData(null, null)]
    public void From_monitor_device_path(string? path, string? expected) =>
        Assert.Equal(expected, Geometry.HardwareIds.FromMonitorDevicePath(path));

    [Fact]
    public void Desk_bounds_cover_every_screen_except_the_tv()
    {
        Assert.Equal(new Geometry.ScreenRect(-1920, 0, 2560, 1440), TestScreens.Layout().DeskBounds);
    }
}
