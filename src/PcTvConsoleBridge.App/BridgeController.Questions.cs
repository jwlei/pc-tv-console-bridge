using PcTvConsoleBridge.App.Ui;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>A question for the user with a few answers. <paramref name="Key"/> keeps the same question from being asked
/// twice at once; <paramref name="LogText"/> names it in the log (program names only, never window titles).</summary>
internal sealed record UserQuestion(string Key, string LogText, string Title, string Body,
    IReadOnlyList<(string Text, Action Pick)> Answers, Action? NoAnswer = null);

/// <summary>
/// Questions the app asks by itself (full resolution for a game, marking a game's launcher). They wait until no game
/// runs and no loading screen shows, then appear one at a time: in TV mode in the middle of the TV, to answer with the
/// controller; otherwise bottom-right at the desk, without taking focus.
/// </summary>
internal sealed partial class BridgeController
{
    private readonly List<UserQuestion> _questions = [];
    private (UserQuestion Question, PromptWindow Window, bool OnTv)? _asking;
    private bool _takingQuestionBack;

    /// <summary>Queues a question (ignored when the same one is already waiting or showing).</summary>
    private void Ask(UserQuestion question)
    {
        if (_asking?.Question.Key == question.Key || _questions.Any(q => q.Key == question.Key))
        {
            return;
        }
        _questions.Add(question);
    }

    private void StartQuestions() =>
        Every("questions", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), () => _questions.Count > 0 && _asking is null,
            () => true, ShowNextQuestion);

    private void ShowNextQuestion()
    {
        (_, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        bool onTv = TvMode && layout.Tv is not null;
        if (onTv && (_rules.IsGameRunning(windows) || _splashUp || _homeTurns.Busy))
        {
            return;   // after the game, once the console home is back
        }
        UserQuestion q = _questions[0];
        _questions.RemoveAt(0);
        var window = new PromptWindow(q.Title, q.Body, q.Answers, noAnswer: () =>
        {
            if (!_takingQuestionBack)
            {
                q.NoAnswer?.Invoke();
            }
        });
        window.Closed += (_, _) => QuestionClosed(window);
        _asking = (q, window, onTv);
        if (onTv)
        {
            _log.Write($"asking on the TV: {q.LogText}");
            window.ShowOnTv(layout.Tv!.Bounds, Math.Max(1.25, NotificationSizes.Scale(_settings.Appearance.NotificationSize)));
        }
        else
        {
            _log.Write($"asking at the desk: {q.LogText}");
            window.ShowAt(layout.DeskMain?.WorkArea ?? WindowPlacement.WorkAreaAt(0, 0));
        }
    }

    private void QuestionClosed(PromptWindow window)
    {
        if (_asking is not { } asking || asking.Window != window)
        {
            return;
        }
        _asking = null;
        if (asking.OnTv && TvMode && !_takingQuestionBack)
        {
            GiveFocusBackToHome();
        }
    }

    /// <summary>The controller goes back to the console home on the TV (it only reads it while it is active).</summary>
    private void GiveFocusBackToHome()
    {
        if (_home is null || _preview)
        {
            return;
        }
        (_, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        if (windows.FirstOrDefault(w => IsHomeMain(w) && layout.IsTv(w.ScreenId) && !w.IsMinimized) is WindowInfo home)
        {
            WindowCommands.Activate(home.Handle);
        }
    }

    /// <summary>A question on the TV while it is up: the console home must not be told it is still active (it would read
    /// the controller too, and A would also start a game).</summary>
    private bool QuestionOnTv => _asking is { OnTv: true };

    /// <summary>TV mode ended (or the app pauses/exits) with a question on the TV: taken back unanswered, asked again at
    /// the desk.</summary>
    private void TakeQuestionOffTv()
    {
        if (_asking is not { OnTv: true } asking)
        {
            return;
        }
        _takingQuestionBack = true;
        try
        {
            asking.Window.Close();
        }
        finally
        {
            _takingQuestionBack = false;
        }
        _questions.Insert(0, asking.Question);
    }

    private void CloseQuestions()
    {
        _questions.Clear();
        _takingQuestionBack = true;
        try
        {
            _asking?.Window.Close();
        }
        finally
        {
            _takingQuestionBack = false;
        }
    }
}
