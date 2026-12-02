using PcTvConsoleBridge.Core.Games;

namespace PcTvConsoleBridge.Core.Tests;

public class FullResolutionTests
{
    [Theory]
    [InlineData(DpiAwareness.System, 300, 100, true)]      // the LEGO City Undercover case: sees 1280×720
    [InlineData(DpiAwareness.System, 100, 100, false)]
    [InlineData(DpiAwareness.System, 150, 150, false)]
    [InlineData(DpiAwareness.Unaware, 300, 100, true)]
    [InlineData(DpiAwareness.Unaware, 100, 100, false)]
    [InlineData(DpiAwareness.PerMonitor, 300, 100, false)]
    [InlineData(DpiAwareness.Unknown, 300, 100, false)]
    public void Scaled_down(DpiAwareness a, int tv, int main, bool expected)
    {
        Assert.Equal(expected, FullResolution.IsScaledDown(a, tv, main));
    }

    [Theory]
    [InlineData(null, "~ HIGHDPIAWARE")]
    [InlineData("", "~ HIGHDPIAWARE")]
    [InlineData("~ RUNASADMIN", "~ RUNASADMIN HIGHDPIAWARE")]
    [InlineData("WIN7RTM", "~ WIN7RTM HIGHDPIAWARE")]
    [InlineData("~ HIGHDPIAWARE", null)]                 // already there
    [InlineData("~ DPIUNAWARE", null)]                   // the user chose another override: leave it
    [InlineData("~ GDIDPISCALING DPIUNAWARE", null)]
    public void Adds_the_flag_and_keeps_others(string? before, string? after)
    {
        Assert.Equal(after, FullResolution.WithFlag(before));
    }

    [Theory]
    [InlineData("~ HIGHDPIAWARE", "")]
    [InlineData("~ RUNASADMIN HIGHDPIAWARE", "~ RUNASADMIN")]
    [InlineData("~ RUNASADMIN", "~ RUNASADMIN")]
    [InlineData(null, "")]
    public void Removes_only_the_flag(string? before, string after)
    {
        Assert.Equal(after, FullResolution.WithoutFlag(before));
    }
}
