using PcTvConsoleBridge.Core.Launchers;

namespace PcTvConsoleBridge.Core.Tests;

public class HomeTurnsTests
{
    private readonly List<string> _done = [];
    private readonly List<string> _failures = [];
    private readonly HomeTurns _turns;

    public HomeTurnsTests() => _turns = new HomeTurns(e => _failures.Add(e.Message));

    private Func<Task> Work(string name, Task? until = null) => async () =>
    {
        _done.Add(name + " starts");
        await (until ?? Task.CompletedTask);
        _done.Add(name + " done");
    };

    [Fact]
    public async Task The_tv_coming_back_while_it_closes_opens_it_after_it_has_closed()
    {
        var closed = new TaskCompletionSource();
        Task closing = _turns.RunAsync(HomeWish.InBackground, Work("close", closed.Task));
        await _turns.RunAsync(HomeWish.OnTv, Work("open"));
        Assert.Equal(["close starts"], _done);
        Assert.True(_turns.Busy);
        Assert.Equal(HomeWish.OnTv, _turns.Wanted);   // the closing work sees it and doesn't start the tray program

        closed.SetResult();
        await closing;
        Assert.Equal(["close starts", "close done", "open starts", "open done"], _done);
        Assert.False(_turns.Busy);
    }

    [Fact]
    public async Task Only_the_newest_wish_is_carried_out()
    {
        var closed = new TaskCompletionSource();
        Task closing = _turns.RunAsync(HomeWish.InBackground, Work("close", closed.Task));
        await _turns.RunAsync(HomeWish.OnTv, Work("open"));
        await _turns.RunAsync(HomeWish.InBackground, Work("close again"));   // the TV left again: closing is enough
        closed.SetResult();
        await closing;
        Assert.Equal(["close starts", "close done"], _done);
    }

    [Fact]
    public async Task Pressing_the_button_twice_opens_it_once()
    {
        var open = new TaskCompletionSource();
        Task opening = _turns.RunAsync(HomeWish.OnTv, Work("open", open.Task));
        await _turns.RunAsync(HomeWish.OnTv, Work("open 2"));
        open.SetResult();
        await opening;
        Assert.Equal(["open starts", "open done"], _done);
    }

    [Fact]
    public async Task Failed_work_is_reported_and_the_next_wish_still_runs()
    {
        var closed = new TaskCompletionSource();
        Task closing = _turns.RunAsync(HomeWish.InBackground, Work("close", closed.Task));
        await _turns.RunAsync(HomeWish.OnTv, Work("open"));
        closed.SetException(new InvalidOperationException("stuck"));
        await closing;
        Assert.Equal(["stuck"], _failures);
        Assert.Contains("open done", _done);

        await _turns.RunAsync(HomeWish.InBackground, () => throw new OperationCanceledException());
        Assert.False(_turns.Busy);
        Assert.Single(_failures);   // exiting isn't a failure
    }
}
