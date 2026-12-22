namespace PcTvConsoleBridge.Core.Launchers;

/// <summary>Where the user wants the console home.</summary>
public enum HomeWish
{
    OnTv,
    InBackground,
}

/// <summary>
/// One thing at a time with the console home. Closing Playnite takes up to a quarter of a minute; when the TV comes
/// back in that time, opening must wait for it (a Playnite that is closing takes the new start down with it) and must
/// then really happen. So the newest wish is kept while something runs, and carried out next. A wish for what is
/// already being done isn't queued. Use it from one thread (the UI thread).
/// </summary>
/// <param name="failed">Told about work that threw; the next wish is still carried out.</param>
public sealed class HomeTurns(Action<Exception> failed)
{
    private HomeWish? _doing;
    private (HomeWish Wish, Func<Task> Work)? _next;

    public bool Busy => _doing is not null;

    /// <summary>The newest wish. Long work asks this after each wait: is it still what the user wants?</summary>
    public HomeWish? Wanted { get; private set; }

    /// <summary>Carries it out now, or after what is running. Completes when nothing is left to do (at once when it
    /// has to wait its turn).</summary>
    public async Task RunAsync(HomeWish wish, Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        Wanted = wish;
        if (_doing is HomeWish doing)
        {
            _next = doing == wish ? null : (wish, work);
            return;
        }
        _next = (wish, work);
        while (_next is { } turn)
        {
            _next = null;
            _doing = turn.Wish;
            try
            {
                await turn.Work();
            }
            catch (OperationCanceledException)
            {
                // the app is exiting
            }
#pragma warning disable CA1031 // a failed start or close must not block every later one
            catch (Exception e)
#pragma warning restore CA1031
            {
                failed(e);
            }
        }
        _doing = null;
    }
}
