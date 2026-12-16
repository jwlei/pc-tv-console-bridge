namespace PcTvConsoleBridge.Core.Tv;

public enum TvMainAction
{
    Nothing,

    /// <summary>Make the TV the main display again.</summary>
    Reapply,

    /// <summary>It was put back too often in a short time: stop, and say so once.</summary>
    GiveUp,
}

/// <summary>
/// TV mode makes the TV Windows' main display without saving that in Windows' display settings. Windows loads its
/// saved layout again whenever the screens are re-read: a game switching to exclusive fullscreen or HDR, the TV
/// changing its picture mode, an HDMI blip. From then on the desk screen is the main display in the middle of TV mode:
/// games and the console home's menus open at the desk and have to be moved, and a game that insists on the main
/// display fights the move. Feed this the screens every couple of seconds: it says when to put the TV back, and stops
/// after a few tries so it can never loop against a program that keeps changing the layout.
/// </summary>
public sealed class TvMainGuard
{
    /// <summary>The loss must last this long: Windows passes through in-between layouts while it rearranges.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(1.5);

    /// <summary>At most <see cref="MaxTries"/> times within this long.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    public const int MaxTries = 3;

    private readonly List<TimeSpan> _tries = [];
    private TimeSpan? _lostSince;
    private bool _gaveUp;

    /// <summary>TV mode turned on (a new start).</summary>
    public void Reset()
    {
        _tries.Clear();
        _lostSince = null;
        _gaveUp = false;
    }

    /// <param name="tvInLayout">Windows lists the TV (when it doesn't, there is nothing to make main).</param>
    /// <param name="now">A monotonic clock.</param>
    public TvMainAction Check(bool tvInLayout, bool tvIsMain, TimeSpan now)
    {
        if (!tvInLayout || tvIsMain)
        {
            _lostSince = null;
            return TvMainAction.Nothing;
        }
        _lostSince ??= now;
        if (now - _lostSince.Value < Settle)
        {
            return TvMainAction.Nothing;
        }
        _tries.RemoveAll(t => now - t > Window);
        if (_tries.Count >= MaxTries)
        {
            if (_gaveUp)
            {
                return TvMainAction.Nothing;
            }
            _gaveUp = true;
            return TvMainAction.GiveUp;
        }
        _gaveUp = false;
        _tries.Add(now);
        _lostSince = null;   // the next loss is timed from when it is seen
        return TvMainAction.Reapply;
    }
}
