using PcTvConsoleBridge.Core.Sound;

namespace PcTvConsoleBridge.Core.Tests;

public class RestartWatchTests
{
    private readonly RestartWatch _watch = new();

    [Fact]
    public void Only_new_processes_mean_a_restart()
    {
        Assert.False(_watch.Restarted("game.exe", [10]));       // the first look
        Assert.False(_watch.Restarted("game.exe", [10, 11]));   // a browser opening a tab
        Assert.False(_watch.Restarted("game.exe", [11]));
        Assert.True(_watch.Restarted("GAME.exe", [20]));
        Assert.False(_watch.Restarted("game.exe", [20]));       // said once
    }

    [Fact]
    public void Closing_isnt_a_restart_but_starting_after_it_is()
    {
        _watch.Restarted("game.exe", [10]);
        Assert.False(_watch.Restarted("game.exe", []));
        Assert.True(_watch.Restarted("game.exe", [20]));
    }

    [Fact]
    public void What_started_while_nobody_looked_isnt_a_restart()
    {
        _watch.Restarted("a.exe", [10]);
        _watch.Restarted("b.exe", [11]);
        _watch.Forget("b.exe");
        Assert.False(_watch.Restarted("b.exe", [21]));
        _watch.Clear();   // TV mode was off for a day
        Assert.False(_watch.Restarted("a.exe", [20]));
    }
}
