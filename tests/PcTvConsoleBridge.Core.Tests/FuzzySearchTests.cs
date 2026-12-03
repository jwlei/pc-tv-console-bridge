using PcTvConsoleBridge.Core.Search;

namespace PcTvConsoleBridge.Core.Tests;

public class FuzzySearchTests
{
    [Theory]
    [InlineData("hdr", "Turn on HDR on the TV")]
    [InlineData("HDR", "Turn on HDR on the TV")]
    [InlineData("hotkey", "Hotkeys")]
    [InlineData("notifcation", "Notification position")]   // a letter missing
    [InlineData("hmdi", "HDMI-CEC adapter")]               // two letters swapped
    [InlineData("start windows", "Start with Windows")]    // words apart
    [InlineData("wake tv", "Wake the TV with the controller")]
    [InlineData("tvmd", "TV mode on/off")]                 // letters in order
    [InlineData("method", "M E T H O D")]                  // spaced-out heading
    public void Finds(string query, string text) => Assert.NotNull(FuzzySearch.Score(query, text));

    [Theory]
    [InlineData("hdr", "Start with Windows")]
    [InlineData("zebra", "Notification position")]
    [InlineData("", "Anything")]
    [InlineData("xq", "Sound")]
    public void Ignores(string query, string text) => Assert.Null(FuzzySearch.Score(query, text));

    [Fact]
    public void Exact_and_early_matches_rank_first()
    {
        int exactStart = FuzzySearch.Score("sound", "Sound follows windows")!.Value;
        int exactLater = FuzzySearch.Score("sound", "Reset every program's sound output")!.Value;
        int typo = FuzzySearch.Score("sonud", "Sound follows windows")!.Value;
        int letters = FuzzySearch.Score("sfw", "Sound follows windows")!.Value;
        Assert.True(exactStart > exactLater);
        Assert.True(exactLater > typo);
        Assert.True(typo > letters);
    }
}
