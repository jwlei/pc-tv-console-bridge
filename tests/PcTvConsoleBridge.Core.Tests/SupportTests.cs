using PcTvConsoleBridge.Core.Diagnostics;

namespace PcTvConsoleBridge.Core.Tests;

public class SupportTests
{
    private static readonly Redactor R = new(["living-room-tv"], ["ABC1234", "XYZ5678"], ["secret-key-123"], "alice");

    [Fact]
    public void Personal_details_are_replaced()
    {
        string text = """
            TV detection: AndroidTvAdb, host 'Living-Room-TV' (fallback 10.0.0.42)
              0: ABC1234  \.\DISPLAY2 [TV]   1: XYZ5678 [desk main]
            settings C:\Users\alice\AppData\Roaming\PcTvConsoleBridge\settings.json
            mac AA:BB:CC:DD:EE:FF key secret-key-123 version 0.1.0.0
            """;
        string clean = R.Clean(text);
        Assert.DoesNotContain("living-room", clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("10.0.0.42", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("ABC1234", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("alice", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("AA:BB", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-key", clean, StringComparison.Ordinal);
        Assert.Contains("screen-1", clean, StringComparison.Ordinal);
        Assert.Contains("screen-2", clean, StringComparison.Ordinal);
        Assert.Contains(@"C:\Users\<user>\AppData", clean, StringComparison.Ordinal);
        Assert.Contains("version 0.1.0.0", clean, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_lose_their_personal_fields()
    {
        string json = """{ "tv": { "host": "living-room-tv", "fallbackIp": "10.0.0.42", "lgClientKey": "k", "offDelaySeconds": 10 } }""";
        string clean = R.CleanSettings(json);
        Assert.Contains("\"host\": \"<removed>\"", clean, StringComparison.Ordinal);
        Assert.Contains("\"lgClientKey\": \"<removed>\"", clean, StringComparison.Ordinal);
        Assert.Contains("\"offDelaySeconds\": 10", clean, StringComparison.Ordinal);
    }

    [Fact]
    public void Latest_release_is_read_and_compared()
    {
        string json = """{ "tag_name": "v1.2.0", "html_url": "https://github.com/jwlei/pc-tv-console-bridge/releases/tag/v1.2.0", "draft": false, "prerelease": false }""";
        var r = UpdateCheck.Parse(json);
        Assert.Equal(new Version(1, 2, 0), r!.Value.Version);
        Assert.True(UpdateCheck.IsNewer(r.Value.Version, new Version(1, 1, 9, 0)));
        Assert.False(UpdateCheck.IsNewer(r.Value.Version, new Version(1, 2, 0, 0)));
        Assert.Null(UpdateCheck.Parse(json.Replace("jwlei/pc-tv-console-bridge", "evil/other", StringComparison.Ordinal)));
        Assert.Null(UpdateCheck.Parse(json.Replace("\"prerelease\": false", "\"prerelease\": true", StringComparison.Ordinal)));
        Assert.Null(UpdateCheck.Parse("nope"));
    }
}

public class SupportMoreTests
{
    [Fact]
    public void Json_paths_and_old_window_titles_are_cleaned()
    {
        var r = new Redactor([], [], [], "alice");
        Assert.Equal("""{"p": "C:\Users\<user>\x"}""", r.Clean("""{"p": "C:\Users\alice\x"}"""));
        Assert.Equal("game window '<title>' (game.exe) moved", r.Clean("game window 'My Secret Doc' (game.exe) moved"));
    }
}
