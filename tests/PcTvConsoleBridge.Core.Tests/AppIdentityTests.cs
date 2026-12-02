using PcTvConsoleBridge.Core;

namespace PcTvConsoleBridge.Core.Tests;

public class AppIdentityTests
{
    [Fact]
    public void MutexIsPerSession()
    {
        Assert.StartsWith(@"Local\", AppIdentity.SingleInstanceMutexName, StringComparison.Ordinal);
    }

    [Fact]
    public void DataFolderIsUnderAppData()
    {
        string root = Path.Combine("C:", "Users", "someone", "AppData", "Roaming");
        Assert.Equal(Path.Combine(root, "PlayBridge"), AppIdentity.DataFolder(root));
    }

    [Fact]
    public void Folder_from_before_the_rename_is_moved_with_its_files()
    {
        string root = Path.Combine(Path.GetTempPath(), "pctv-identity-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, AppIdentity.LegacyName));
            File.WriteAllText(Path.Combine(root, AppIdentity.LegacyName, "settings.json"), "{}");
            string folder = AppIdentity.DataFolder(root);
            Assert.Equal(Path.Combine(root, "PlayBridge"), folder);
            Assert.True(File.Exists(Path.Combine(folder, "settings.json")));
            Assert.False(Directory.Exists(Path.Combine(root, AppIdentity.LegacyName)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void DataFolderRejectsEmptyRoot(string root)
    {
        Assert.ThrowsAny<ArgumentException>(() => AppIdentity.DataFolder(root));
    }
}
