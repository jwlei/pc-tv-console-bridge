using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.Core.Tests;

public class ImportedProgramsTests
{
    private static readonly AppSettings Mine = new() { Tv = new TvSettings { AdbPath = @"C:\platform-tools\adb.exe" } };

    [Fact]
    public void My_own_backup_asks_nothing()
    {
        Assert.Empty(ImportedPrograms.NewIn(Mine, Mine));
        Assert.Empty(ImportedPrograms.NewIn(Mine with { Tv = Mine.Tv with { AdbPath = @"c:\Platform-Tools\ADB.exe" } }, Mine));
        Assert.Empty(ImportedPrograms.NewIn(new AppSettings(), Mine));
    }

    [Fact]
    public void Every_program_the_file_names_is_listed_with_its_arguments()
    {
        var other = new AppSettings
        {
            Tv = new TvSettings { AdbPath = @"D:\x\adb.exe", CecClientPath = @"D:\x\cec-client.exe" },
            Sound = new SoundSettings { SvclPath = @"D:\x\svcl.exe" },
            Launcher = new LauncherSettings
            {
                Steam = new SteamSettings { ExePath = @"D:\x\steam.exe" },
                Playnite = new PlayniteSettings { InstallFolder = @"D:\x\Playnite" },
                Custom = new CustomLauncherSettings { ExePath = @"C:\Windows\System32\cmd.exe", Arguments = ["/c", "del everything"] },
            },
        };
        Assert.Equal(
        [
            @"D:\x\adb.exe", @"D:\x\cec-client.exe", @"D:\x\svcl.exe", @"D:\x\steam.exe", @"D:\x\Playnite\Playnite.FullscreenApp.exe",
            @"C:\Windows\System32\cmd.exe /c ""del everything""",
        ], ImportedPrograms.NewIn(other, Mine), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_same_program_with_other_arguments_is_asked_about()
    {
        AppSettings With(params string[] arguments) =>
            Mine with { Launcher = new LauncherSettings { Custom = new CustomLauncherSettings { ExePath = @"C:\es-de.exe", Arguments = arguments } } };
        Assert.Single(ImportedPrograms.NewIn(With("--script", "x"), With("--fullscreen")));
        Assert.Contains("more characters", ImportedPrograms.NewIn(With(new string('a', 900)), Mine).Single(), StringComparison.Ordinal);
    }
}
