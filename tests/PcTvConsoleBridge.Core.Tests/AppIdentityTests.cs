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
        Assert.Equal(Path.Combine(root, "PcTvConsoleBridge"), AppIdentity.DataFolder(root));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void DataFolderRejectsEmptyRoot(string root)
    {
        Assert.ThrowsAny<ArgumentException>(() => AppIdentity.DataFolder(root));
    }
}
