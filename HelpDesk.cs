using System.Threading.Channels;
using ADMG101.ModApi.Servers;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>
/// Takes players' questions, keeps each player to the owner's limits, and has them answered one at a time, in the order they
/// came. Nothing here runs on a game's thread.
/// </summary>
internal sealed class HelpDesk
{
    private readonly HelpSettings _settings;
    private readonly Answerer _answerer;
    private readonly Func<string, ServerChatLine, bool> _send;
    private readonly Action<string> _report;
    private readonly Action<string> _warn;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Asker> _askers = [];
    private readonly Channel<Question> _waiting;
    private DateOnly _day;
    private long _lastKey;
    private bool _isFailing;

    public HelpDesk(HelpSettings settings, Answerer answerer, Func<string, ServerChatLine, bool> send, Action<string> report,
        Action<string> warn, TimeProvider time)
    {
        (_settings, _answerer, _send, _report, _warn, _time) = (settings, answerer, send, report, warn, time);
        _waiting = Channel.CreateBounded<Question>(new BoundedChannelOptions(settings.MostWaiting) { SingleReader = true });
        _ = Task.Run(AnswerAllAsync);
    }

    /// <summary>A player typed a line in the tab.</summary>
    public void Asked(ServerChatTyped typed)
    {
        if (typed.Text.Length > _settings.QuestionLength)
        {
            Tell(typed.Account, HelpTexts.TooLong(_settings.QuestionLength));
            return;
        }

        if (!_answerer.IsReady)
        {
            Tell(typed.Account, HelpTexts.Unavailable);
            return;
        }

        if (Refusal(typed.Account) is { } refusal)
        {
            Tell(typed.Account, refusal);
            return;
        }

        // The dots go first, so an answer that comes at once still takes their place
        var question = new Question(typed, $"{Interlocked.Increment(ref _lastKey)}");
        Tell(typed.Account, HelpTexts.Working, question.Key);
        if (!_waiting.Writer.TryWrite(question))
        {
            Finish(typed.Account, counts: false);
            Tell(typed.Account, HelpTexts.Busy, question.Key);
        }
    }

    // Why the player can't ask now, or null once their question is counted
    private string? Refusal(string account)
    {
        lock (_gate)
        {
            StartDay();
            if (!_askers.TryGetValue(account, out var player))
            {
                _askers.Add(account, player = new Asker());
            }

            if (player.IsWaiting || (player.LastAsked is { } last && _time.GetElapsedTime(last) < _settings.BetweenQuestions))
            {
                return HelpTexts.TooSoon;
            }

            if (player.Today >= _settings.QuestionsADay)
            {
                return HelpTexts.DayIsUp;
            }

            player.IsWaiting = true;
            player.LastAsked = _time.GetTimestamp();
            player.Today++;
            return null;
        }
    }

    // At the server's midnight everyone's count starts again. Those still waiting for an answer keep their place
    private void StartDay()
    {
        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        if (today == _day)
        {
            return;
        }

        _day = today;
        foreach (var (account, asker) in _askers.ToList())
        {
            asker.Today = 0;
            if (!asker.IsWaiting)
            {
                _askers.Remove(account);
            }
        }
    }

    // A question that got no answer because of the server doesn't use up one of the player's
    private void Finish(string account, bool counts)
    {
        lock (_gate)
        {
            if (_askers.TryGetValue(account, out var player))
            {
                player.IsWaiting = false;
                player.Today = counts ? player.Today : Math.Max(0, player.Today - 1);
            }
        }
    }

    private async Task AnswerAllAsync()
    {
        await foreach (var question in _waiting.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            string text = HelpTexts.Unavailable;
            ServerChatGuideLink? guide = null;
            bool isAnswered = false;
            try
            {
                using var stop = new CancellationTokenSource(_settings.AnswerWithin, _time);
                var answer = await _answerer.AnswerAsync(question.Typed.Text, stop.Token).ConfigureAwait(false);
                (text, guide, isAnswered) = (answer.Text, answer.Guide, true);
                // A question may go unanswered without the model being asked, so only an answer of its own shows that it works
                _isFailing &= !answer.IsFromModel || answer.Outcome != Outcome.Answered;
                Report(question.Typed, answer);
            }
            catch (Exception error)
            {
                // Said once until an answer works again: a model that is off would fill the log
                if (!_isFailing)
                {
                    _isFailing = true;
                    string why = error is OperationCanceledException
                        ? $"The model took longer than {_settings.AnswerWithin.TotalSeconds:0} seconds."
                        : $"The model couldn't answer: {error.Message}";
                    _warn($"{why} Players see \"{HelpTexts.Unavailable}\"");
                }
            }

            Finish(question.Typed.Account, isAnswered);
            try
            {
                Tell(question.Typed.Account, text, question.Key, showsOverGame: true, guide);
            }
            catch (Exception error)
            {
                // The next player's question is still to be answered
                _warn($"An answer couldn't be sent: {error.Message}");
            }
        }
    }

    private void Report(ServerChatTyped typed, Answer answer)
    {
        if (answer.Outcome != Outcome.Answered)
        {
            string outcome = answer.Outcome == Outcome.Refused ? "Refused" : "Unanswered";
            string why = answer.Why is null ? "" : $" ({answer.Why})";
            why += answer.Guide is { } guide ? $" The player was offered the guide's page {guide.Page}." : "";
            _report($"{outcome}, from {typed.Trainer ?? typed.Account}: {typed.Text}{why}");
        }
    }

    private void Tell(string account, string text, string? key = null, bool showsOverGame = false, ServerChatGuideLink? guide = null) =>
        _send(account, new ServerChatLine(HelpTexts.Name, text) { Key = key, ShowsOverGame = showsOverGame, Guide = guide });

    private sealed record Question(ServerChatTyped Typed, string Key);

    private sealed class Asker
    {
        public bool IsWaiting { get; set; }

        public long? LastAsked { get; set; }

        public int Today { get; set; }
    }
}
