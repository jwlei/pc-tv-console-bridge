namespace PcTvConsoleBridge.Core.Tests;

public class LocalizationTests
{
    [Fact]
    public void Translations_are_used_and_missing_ones_stay_english()
    {
        try
        {
            Localization.Use("xx", Localization.Parse("""{ "Only in this test": "Nur in diesem Test", "Count {0}": "Anzahl {0}", "Broken {0}": "Kaputt {7}" }""")!);
            Assert.Equal("Nur in diesem Test", Localization.Tr("Only in this test"));
            Assert.Equal("Untranslated text in this test", Localization.Tr("Untranslated text in this test"));
            Assert.Equal("Anzahl 3", Localization.Tr("Count {0}", 3));
            Assert.Equal("Broken 3", Localization.Tr("Broken {0}", 3));   // a broken translation falls back to English
            Assert.Contains("\"Untranslated text in this test\": \"\"", Localization.Template(), StringComparison.Ordinal);
            Assert.Contains("\"Only in this test\": \"Nur in diesem Test\"", Localization.Template(), StringComparison.Ordinal);
        }
        finally
        {
            Localization.Use("", new Dictionary<string, string>());
        }
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("""{ "a": { "nested": "x" } }""")]
    public void Bad_files_are_refused(string json) => Assert.Null(Localization.Parse(json));
}
