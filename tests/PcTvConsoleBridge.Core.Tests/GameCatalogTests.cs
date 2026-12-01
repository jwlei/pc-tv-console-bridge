using PcTvConsoleBridge.Core.Games;

namespace PcTvConsoleBridge.Core.Tests;

public class GameCatalogTests
{
    private readonly GameCatalog _catalog = new([@"D:\Games", "E:/Emulators/", @"C:\Program Files (x86)\Steam\steamapps\common"]);

    [Theory]
    [InlineData(@"D:\Games\Foo\foo.exe", true)]
    [InlineData(@"d:\games\foo\FOO.EXE", true)]                       // case doesn't matter
    [InlineData(@"E:\Emulators\Dolphin\Dolphin.exe", true)]          // root given with forward slashes
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\Bar\bar.exe", true)]
    [InlineData(@"D:\Games2\foo.exe", false)]                        // sibling folder with the same prefix
    [InlineData(@"D:\Games\Foo\UnityCrashHandler64.exe", false)]     // helper, ignored
    [InlineData(@"C:\Windows\notepad.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Is_game(string? path, bool expected)
    {
        Assert.Equal(expected, _catalog.IsGame(path));
    }

    [Theory]
    [InlineData(@"D:\Games", @"D:\Games\")]
    [InlineData(@" D:/Games/Sub ", @"D:\Games\Sub\")]
    [InlineData(@"D:\\Games\\", @"D:\Games\")]
    [InlineData(@"\\nas\share\games", @"\\nas\share\games\")]
    [InlineData(@"C:\", null)]                // a whole drive would match everything
    [InlineData("C:", null)]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void Normalize_root(string? input, string? expected)
    {
        Assert.Equal(expected, GameCatalog.NormalizeRoot(input));
    }

    [Fact]
    public void Duplicate_roots_are_merged()
    {
        var c = new GameCatalog([@"D:\Games", @"d:\games\", "D:/Games"]);
        Assert.Single(c.Roots);
    }

    [Fact]
    public void Steam_library_folders_are_read()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"      "C:\\Program Files (x86)\\Steam"
                    "label"     ""
                }
                "1"
                {
                    "path"      "F:\\SteamLibrary"
                }
            }
            """;
        Assert.Equal(
            [@"C:\Program Files (x86)\Steam\steamapps\common", @"F:\SteamLibrary\steamapps\common"],
            GameRootParsers.SteamLibraries(vdf));
    }

    [Theory]
    [InlineData("""{"DisplayName":"X","InstallLocation":"E:\\Epic\\X"}""", @"E:\Epic\X")]
    [InlineData("""{"DisplayName":"X"}""", null)]
    [InlineData("""{"InstallLocation":""}""", null)]
    [InlineData("""{"InstallLocation":5}""", null)]
    [InlineData("not json", null)]
    [InlineData("[]", null)]
    public void Epic_install_location(string json, string? expected)
    {
        Assert.Equal(expected, GameRootParsers.EpicInstallLocation(json));
    }
}
