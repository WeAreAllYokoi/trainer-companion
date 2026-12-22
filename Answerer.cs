using ADMG101.ModApi.Knowledge;
using ADMG101.ModApi.Servers;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>What became of a question.</summary>
internal enum Outcome
{
    Answered,
    Unknown,
    Refused,
}

/// <summary>What to tell the player, and for a question nobody answered, why, for the server's owner.</summary>
internal sealed record Answer(Outcome Outcome, string Text, string? Why = null);

/// <summary>
/// Answers a question from the game's own facts. A question that names nothing in the game never reaches the model, and an
/// answer with a number or a name the facts don't have never reaches the player (<see cref="AnswerCheck"/>).
/// </summary>
internal sealed class Answerer(
    Func<IGameKnowledge?> knowledge,
    string rules,
    Func<IReadOnlyList<ModelMessage>, CancellationToken, Task<string>> ask,
    Func<string, string?, CancellationToken, Task<bool>>? isHarmful)
{
    // Made at the first question: the game reads its facts once and they never change after
    private (NameIndex Names, FactPicker Facts)? _game;

    /// <summary>Whether the game has read its facts.</summary>
    public bool IsReady => knowledge() is { IsReady: true };

    /// <summary>Answers <paramref name="question"/>. One question at a time.</summary>
    /// <exception cref="InvalidOperationException">The game hasn't read its facts yet.</exception>
    public async Task<Answer> AnswerAsync(string question, CancellationToken stop)
    {
        if (_game is null)
        {
            var known = knowledge() is { IsReady: true } ready
                ? ready
                : throw new InvalidOperationException("The game's facts aren't read yet.");
            _game = (new NameIndex(known), new FactPicker(known));
        }

        var (names, picker) = _game.Value;
        var things = names.Find(question);
        if (things.Count == 0)
        {
            return Unknown("names nothing the game knows");
        }

        if (isHarmful is not null && await isHarmful(question, null, stop).ConfigureAwait(false))
        {
            return new Answer(Outcome.Refused, HelpTexts.Refused);
        }

        string facts = picker.Pick(things, question);
        ModelMessage[] messages = [new("system", rules), new("user", Prompts.Question(facts, question))];
        string reply = OneLine(await ask(messages, stop).ConfigureAwait(false));
        reply = AnswerCheck.WithoutFacts(reply);
        if (reply.Length == 0 || reply.Replace('’', '\'').Contains(Prompts.DontKnow, StringComparison.OrdinalIgnoreCase))
        {
            return Unknown("the facts don't say");
        }

        string[] places = [.. things.Where(thing => thing.Kind == KnowledgeKinds.Place).Select(place => place.Name)];
        if (places.Length > 0 && picker.InNoTable(things).FirstOrDefault(species => AnswerCheck.SaysWhether(reply, species, places)) is { } unlisted)
        {
            return Unknown($"no encounter table lists {unlisted}, so the facts can't say whether it is there: {reply}");
        }

        reply = AnswerCheck.WithoutWrongLead(reply);
        if (AnswerCheck.Problem(reply, facts, question, rules, names) is { } problem)
        {
            return Unknown($"{problem}: {reply}");
        }

        return isHarmful is not null && await isHarmful(question, reply, stop).ConfigureAwait(false)
            ? new Answer(Outcome.Refused, HelpTexts.Refused)
            : new Answer(Outcome.Answered, reply);
    }

    private static Answer Unknown(string why) => new(Outcome.Unknown, HelpTexts.Unknown, why);

    // The chat shows plain text on one line, at most so long; a longer answer ends at a whole word
    private static string OneLine(string reply)
    {
        string plain = string.Concat(reply.Select(c => char.IsControl(c) ? ' ' : c)).Replace("**", "", StringComparison.Ordinal);
        string text = string.Join(' ', plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length <= IServerChatTabs.MaxLineLength)
        {
            return text;
        }

        int end = text.LastIndexOf(' ', IServerChatTabs.MaxLineLength - 1);
        return text[..(end > 0 ? end : IServerChatTabs.MaxLineLength - 1)] + "…";
    }
}
