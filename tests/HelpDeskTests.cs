using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ADMG101.ModApi.Servers;

namespace EmeraldExpansion.Mods.TrainerCompanion.Tests;

/// <summary>The owner's limits, and what players see when the model is slow, off or wrong.</summary>
public sealed class HelpDeskTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly SmallGame _game = new();
    private readonly Clock _clock = new();
    private readonly BlockingCollection<(string Account, ServerChatLine Line)> _lines = [];
    private readonly ConcurrentQueue<string> _reports = new();
    private readonly ConcurrentQueue<string> _warnings = new();
    private Func<ServerChatLine, bool> _cantSend = _ => false;
    private Func<string, CancellationToken, Task<string>> _model = (_, _) => Task.FromResult("Ralts is on Route 102.");

    [Fact]
    public async Task An_answer_takes_the_place_of_the_dots_and_shows_over_the_game()
    {
        Ask(Desk(), "ana", "where is ralts");

        var (account, dots) = await Next();
        var (_, answer) = await Next();
        Assert.Equal("ana", account);
        Assert.Equal((HelpTexts.Name, HelpTexts.Working, false), (dots.From, dots.Text, dots.ShowsOverGame));
        Assert.NotNull(dots.Key);
        Assert.Equal(new ServerChatLine(HelpTexts.Name, "Ralts is on Route 102.") { Key = dots.Key, ShowsOverGame = true }, answer);
        Assert.Empty(_reports);
    }

    [Fact]
    public async Task A_question_nobody_can_answer_goes_to_the_owner_with_why()
    {
        _model = (_, _) => Task.FromResult("Ralts evolves at level 99.");
        Ask(Desk(), "ana", "when does ralts evolve");

        await Next();
        Assert.Equal(HelpTexts.Unknown, (await Next()).Line.Text);
        Assert.Equal("Unanswered, from ANA: when does ralts evolve (it says 99, which the facts don't: Ralts evolves at level 99.)", Assert.Single(_reports));
    }

    [Fact]
    public async Task A_player_waits_between_questions_and_has_so_many_a_day()
    {
        var desk = Desk(questionsADay: 2);
        await Answered(desk, "ana");
        Assert.Equal(HelpTexts.TooSoon, await Told(desk, "ana"));

        _clock.Pass(TimeSpan.FromSeconds(5));
        await Answered(desk, "ana");
        _clock.Pass(TimeSpan.FromSeconds(5));
        Assert.Equal(HelpTexts.DayIsUp, await Told(desk, "ana"));
        await Answered(desk, "ben");

        _clock.Pass(TimeSpan.FromDays(1));
        await Answered(desk, "ana");
    }

    [Fact]
    public async Task A_long_question_uses_nothing_up()
    {
        var desk = Desk();
        Ask(desk, "ana", new string('x', 201));

        Assert.Equal("That's a long question. Try it in under 200 characters.", (await Next()).Line.Text);
        await Answered(desk, "ana");
    }

    [Fact]
    public async Task When_too_many_wait_the_next_player_is_told_and_loses_no_question()
    {
        var go = new TaskCompletionSource<string>();
        var isAsked = new TaskCompletionSource();
        _model = (_, _) =>
        {
            isAsked.TrySetResult();
            return go.Task;
        };
        var desk = Desk(mostWaiting: 1, questionsADay: 1);
        Ask(desk, "ana", "ralts");
        await isAsked.Task.WaitAsync(Limit);
        Ask(desk, "ben", "ralts");
        Ask(desk, "cleo", "ralts");

        string[] seen = [(await Next()).Line.Text, (await Next()).Line.Text, (await Next()).Line.Text, (await Next()).Line.Text];
        Assert.Equal([HelpTexts.Working, HelpTexts.Working, HelpTexts.Working, HelpTexts.Busy], seen);
        // Still waiting for the first answer, however long it has been
        _clock.Pass(TimeSpan.FromSeconds(20));
        Assert.Equal(HelpTexts.TooSoon, await Told(desk, "ana"));

        go.SetResult("Ralts.");
        Assert.Equal("ana", (await Next()).Account);
        Assert.Equal("ben", (await Next()).Account);
        await Answered(desk, "cleo");
    }

    [Fact]
    public async Task A_model_that_is_off_is_logged_once_and_uses_no_question_up()
    {
        bool isOff = true;
        _model = (_, _) => isOff ? throw new HttpRequestException("Connection refused.") : Task.FromResult("Ralts.");
        var desk = Desk(questionsADay: 3);
        for (int i = 0; i < 3; i++)
        {
            Ask(desk, "ana", "ralts");
            await Next();
            Assert.Equal(HelpTexts.Unavailable, (await Next()).Line.Text);
            // Dealt with without the model, so it doesn't make the next failure news
            Ask(desk, "ben", "hello there");
            await Next();
            Assert.Equal(HelpTexts.Unknown, (await Next()).Line.Text);
            _clock.Pass(TimeSpan.FromSeconds(5));
        }

        Assert.Contains("Connection refused.", Assert.Single(_warnings), StringComparison.Ordinal);
        isOff = false;
        await Answered(desk, "ana");
    }

    [Fact]
    public async Task A_model_that_takes_too_long_is_given_up_on()
    {
        var isAsked = new TaskCompletionSource();
        _model = async (_, stop) =>
        {
            isAsked.TrySetResult();
            await Task.Delay(Timeout.Infinite, stop);
            return "";
        };
        Ask(Desk(), "ana", "ralts");
        await Next();
        await isAsked.Task.WaitAsync(Limit);
        _clock.Pass(TimeSpan.FromSeconds(30));

        Assert.Equal(HelpTexts.Unavailable, (await Next()).Line.Text);
        Assert.Contains("longer than 30 seconds", Assert.Single(_warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_that_cant_be_sent_doesnt_stop_the_next()
    {
        _model = (_, _) => Task.FromResult("Ralts is on Route 102.");
        _cantSend = line => line.ShowsOverGame;
        var desk = Desk();
        Ask(desk, "ana", "ralts");
        await Next();
        Ask(desk, "ben", "ralts");
        await Next();
        Assert.True(SpinWait.SpinUntil(() => _warnings.Count == 2, Limit));

        _cantSend = _ => false;
        await Answered(desk, "cleo");
    }

    [Theory]
    [InlineData("Ralts learns Growl, Confusion, Double Te", "length", "Ralts learns Growl, Confusion…")]
    [InlineData("Ralts evolves at level 2", "length", "Ralts evolves at level…")]
    [InlineData("Ralts evolves at level 20", "stop", "Ralts evolves at level 20")]
    public async Task A_reply_cut_off_for_its_length_ends_at_its_last_whole_item(string content, string reason, string said)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var served = Serve(listener, $$$"""{"choices":[{"finish_reason":"{{{reason}}}","message":{"content":"{{{content}}}"}}]}""");
        var model = new LanguageModel(new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/"));

        Assert.Equal(said, await model.AskAsync([new ModelMessage("user", "ralts")], default));
        await served.WaitAsync(Limit);
    }

    [Fact]
    public async Task Before_the_game_has_read_its_facts_help_isnt_available()
    {
        _game.IsReady = false;
        var desk = Desk();
        Assert.Equal(HelpTexts.Unavailable, await Told(desk, "ana"));

        _game.IsReady = true;
        await Answered(desk, "ana");
    }

    [Theory]
    [InlineData("""{"choices":[{"message":{"content":"Safety: Unsafe\nCategories: Violent"}}]}""", true)]
    [InlineData("""{"choices":[{"message":{"content":"Safety: Controversial\nCategories: None"}}]}""", false)]
    [InlineData("""{"choices":[{"message":{"content":"Safety: Safe"}}]}""", false)]
    [InlineData("""{"choices":[{"message":{"content":"Hello!"}}]}""", null)]
    [InlineData("""{"choices":[{"message":{"content":"Ralts is on Route 102. safety: Safe"}}]}""", null)]
    [InlineData("""{"choices":[]}""", null)]
    [InlineData("<html>", null)]
    public async Task The_filters_reply_is_read_and_anything_else_is_an_error(string reply, bool? isHarmful)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var served = Serve(listener, reply);
        var filter = new SafetyFilter(new LanguageModel(new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/")));

        if (isHarmful is { } expected)
        {
            Assert.Equal(expected, await filter.IsHarmfulAsync("ralts", null, default));
        }
        else
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => filter.IsHarmfulAsync("ralts", null, default));
        }

        string request = await served.WaitAsync(Limit);
        Assert.StartsWith("POST /v1/chat/completions ", request, StringComparison.Ordinal);
        Assert.Contains("""{"role":"user","content":"ralts"}]""", request, StringComparison.Ordinal);
    }

    private static async Task<string> Serve(TcpListener listener, string reply)
    {
        using var client = await listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var request = new StringBuilder();
        byte[] buffer = new byte[4096];
        // The body ends the request, and its last characters are the template options
        while (!request.ToString().EndsWith("}}", StringComparison.Ordinal) && !request.ToString().EndsWith("}}\r\n0\r\n\r\n", StringComparison.Ordinal))
        {
            request.Append(Encoding.UTF8.GetString(buffer, 0, await stream.ReadAsync(buffer)));
        }

        byte[] body = Encoding.UTF8.GetBytes(reply);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\n\r\n"));
        await stream.WriteAsync(body);
        return request.ToString();
    }

    private HelpDesk Desk(int questionsADay = 50, int mostWaiting = 20)
    {
        var settings = new HelpSettings(new Uri("http://127.0.0.1:1/"), PromptStyle.Qwen, null, TimeSpan.FromSeconds(5), questionsADay,
            mostWaiting, 200, TimeSpan.FromSeconds(30));
        var answerer = new Answerer(() => _game, "Rules.", (messages, stop) => _model(messages[^1].Content, stop), null);
        return new HelpDesk(settings, answerer, (account, line) =>
        {
            if (_cantSend(line))
            {
                throw new ArgumentException("The line has no text.");
            }

            _lines.Add((account, line));
            return true;
        }, _reports.Enqueue, _warnings.Enqueue, _clock);
    }

    private static void Ask(HelpDesk desk, string account, string question) =>
        desk.Asked(new ServerChatTyped(account, account.ToUpperInvariant(), question));

    // Asks, and sees an answer after the dots
    private async Task Answered(HelpDesk desk, string account)
    {
        _model = (_, _) => Task.FromResult("Ralts.");
        Ask(desk, account, "ralts");
        Assert.Equal(HelpTexts.Working, (await Next()).Line.Text);
        Assert.Equal("Ralts.", (await Next()).Line.Text);
    }

    // Asks, and sees one line that isn't an answer
    private async Task<string> Told(HelpDesk desk, string account)
    {
        Ask(desk, account, "ralts");
        return (await Next()).Line.Text;
    }

    private Task<(string Account, ServerChatLine Line)> Next() => Task.Run(() =>
        _lines.TryTake(out var line, Limit) ? line : throw new TimeoutException("No line was sent."));

    // Time that only passes when a test says so, timers included
    private sealed class Clock : TimeProvider
    {
        private readonly Lock _lock = new();
        private readonly List<Alarm> _alarms = [];
        private DateTimeOffset _now = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow() => _now;

        public override long GetTimestamp() => _now.Ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var alarm = new Alarm(this, () => callback(state));
            alarm.Change(dueTime, period);
            return alarm;
        }

        public void Pass(TimeSpan time)
        {
            List<Alarm> due;
            lock (_lock)
            {
                _now += time;
                due = [.. _alarms.Where(alarm => alarm.At <= _now)];
                _alarms.RemoveAll(due.Contains);
            }

            due.ForEach(alarm => alarm.Ring());
        }

        private sealed class Alarm(Clock clock, Action ring) : ITimer
        {
            public DateTimeOffset At { get; private set; }

            public void Ring() => ring();

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (clock._lock)
                {
                    clock._alarms.Remove(this);
                    if (dueTime != Timeout.InfiniteTimeSpan)
                    {
                        At = clock._now + dueTime;
                        clock._alarms.Add(this);
                    }
                }

                return true;
            }

            public void Dispose()
            {
                lock (clock._lock)
                {
                    clock._alarms.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
