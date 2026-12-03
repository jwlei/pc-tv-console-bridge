namespace PcTvConsoleBridge.App.Ui;

/// <summary>Links to the guides in the README on GitHub (fixed addresses in this repository only).</summary>
internal static class Guides
{
    public const string Readme = "https://github.com/jwlei/pc-tv-console-bridge#readme";
    public const string Adb = "https://github.com/jwlei/pc-tv-console-bridge#setting-up-adb-android--google-tv";

    public static void OpenAdb() => Open(Adb);

    private static void Open(string url)
    {
        using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    }
}
