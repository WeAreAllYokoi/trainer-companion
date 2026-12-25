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

/// <summary>
/// What to tell the player, the guide page to offer with it, and for a question nobody answered, why, for the server's owner.
/// One that isn't from the model says nothing about whether the model works.
/// </summary>
internal sealed record Answer(Outcome Outcome, string Text, string? Why = null, ServerChatGuideLink? Guide = null, bool IsFromModel = true);

/// <summary>
/// Answers a question from the game's own facts, then from the guides the server's mods carry. What names nothing in the game
/// and isn't what a guide is about, and what asks for fun, gets a friendly reply from the guides' general page
/// (<see cref="SmallTalk"/>). An answer with a number or a name that the facts or the guide's pages don't have never reaches
/// the player (<see cref="AnswerCheck"/>), but small talk may mention any species, and what
/// <see cref="AnswerCheck"/> lists.
/// </summary>
internal sealed class Answerer(
    Func<IGameKnowledge?> knowledge,
    string rules,
    Func<IReadOnlyList<ModelMessage>, CancellationToken, Task<string>> ask,
    Func<string, string?, CancellationToken, Task<bool>>? isHarmful,
    IReadOnlyList<ModGuide>? guides = null)
{
    // How many parts of the guides the model reads
    private const int GuideParts = 5;

    // A part with this much of the question's words is about it: enough to offer its page, or to ask the model for an answer
    // from the guides, unless the question is where something is or the facts say that it isn't somewhere
    private const double IsAbout = 0.6;

    private readonly GuideIndex _guide = new(guides ?? []);

    // Made at the first question: the game reads its facts once and they never change after
    private (NameIndex Names, FactPicker Facts, SmallTalk Talk)? _game;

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
            _game = (new NameIndex(known), new FactPicker(known), new SmallTalk(guides ?? []));
        }

        var (names, _, talk) = _game.Value;
        if (SmallTalk.AsksWhatHelpKnows(question))
        {
            return new Answer(Outcome.Answered, HelpTexts.WhatItKnows, IsFromModel: false);
        }

        var things = names.Find(question);
        var parts = _guide.Find(question, things, GuideParts);
        var closest = parts.FirstOrDefault(part => part.Covers >= IsAbout);
        if (isHarmful is not null && await isHarmful(question, null, stop).ConfigureAwait(false))
        {
            return new Answer(Outcome.Refused, HelpTexts.Refused);
        }

        bool isVerse = SmallTalk.AsksForVerse(question, things);
        bool isTalk = isVerse || SmallTalk.AsksForPresent(question, things) || (things.Count == 0 && closest is null);
        var answer = isTalk ? Unknown("names nothing that the game or a guide knows") : await BestAsync(question, things, parts, stop).ConfigureAwait(false);
        if (isTalk || (answer.Outcome == Outcome.Unknown && things.Count == 0))
        {
            answer = await TalkAsync(question, isVerse, talk, names, stop).ConfigureAwait(false);
        }

        if (answer.Outcome == Outcome.Unknown)
        {
            return answer with { Guide = closest?.Link };
        }

        return isHarmful is not null && await isHarmful(question, answer.Text, stop).ConfigureAwait(false)
            ? new Answer(Outcome.Refused, HelpTexts.Refused)
            : answer;
    }

    private async Task<Answer> BestAsync(string question, IReadOnlyList<NamedThing> things, IReadOnlyList<GuidePart> parts, CancellationToken stop)
    {
        var (names, picker, _) = _game!.Value;
        // A model asked where an item is makes the answer up from what the item does, so there the guide comes first, and the
        // facts aren't asked at all when they have a place for nothing in the question
        var place = picker.PlaceInFacts(things, question);
        bool isGuideFirst = place != FactPlace.Known && parts.Count > 0;
        if (isGuideFirst && await FromGuideAsync(question, parts, names, stop).ConfigureAwait(false) is { } first)
        {
            return first;
        }

        var answer = things.Count == 0 ? Unknown("names nothing that the game knows")
            : place == FactPlace.None ? Unknown("the facts have no place for it, and no guide says")
            : await FromFactsAsync(question, things, names, picker, stop).ConfigureAwait(false);
        // The facts don't have fixed encounters either, so a guide may know better than their "No" about a place
        string[] places = [.. things.Where(thing => thing.Kind == KnowledgeKinds.Place).Select(thing => thing.Name)];
        bool isDoubtful = answer.Outcome == Outcome.Unknown ? parts.Any(part => part.Covers >= IsAbout) : AnswerCheck.SaysItIsnt(answer.Text, places);
        return isDoubtful && !isGuideFirst && parts.Count > 0
            && await FromGuideAsync(question, parts, names, stop).ConfigureAwait(false) is { } better
            && (answer.Outcome == Outcome.Unknown || !AnswerCheck.SaysItIsnt(better.Text, places))
            ? better
            : answer;
    }

    private async Task<Answer> FromFactsAsync(string question, IReadOnlyList<NamedThing> things, NameIndex names, FactPicker picker, CancellationToken stop)
    {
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
        return AnswerCheck.Problem(reply, facts, question, rules, names) is { } problem
            ? Unknown($"{problem}: {reply}")
            : new Answer(Outcome.Answered, reply);
    }

    // A reply without its mark could be a guess, so it counts as one the facts don't have. Small talk has no facts to lean on: a
    // name from the general page could be said to have or do anything
    private async Task<Answer> TalkAsync(string question, bool isVerse, SmallTalk talk, NameIndex names, CancellationToken stop)
    {
        ModelMessage[] messages = [new("system", Prompts.Talk), new("user", Prompts.TalkQuestion(talk.Facts, question, isVerse))];
        string reply = OneLine(await ask(messages, stop).ConfigureAwait(false));
        var (mark, said) = SmallTalk.Marked(reply);
        string? problem = mark is not (SmallTalk.FromFacts or SmallTalk.Chat) ? "the general facts don't say"
            : said.Length == 0 ? "the model said nothing"
            : AnswerCheck.Problem(said, mark == SmallTalk.Chat ? "" : talk.Facts, question,
                Prompts.Talk.Replace(Prompts.NothingToGive, "", StringComparison.Ordinal), names,
                isChat: mark == SmallTalk.Chat);
        return problem is null ? new Answer(Outcome.Answered, said) : Unknown($"{problem}: {reply}");
    }

    // Null when the guides don't say, or the model says what they don't
    private async Task<Answer?> FromGuideAsync(string question, IReadOnlyList<GuidePart> parts, NameIndex names, CancellationToken stop)
    {
        ModelMessage[] messages = [new("system", Prompts.Guide), new("user", Prompts.GuideQuestion(parts, question))];
        var (reply, page) = AnswerCheck.WithoutPageNumbers(OneLine(await ask(messages, stop).ConfigureAwait(false)), parts.Count);
        reply = AnswerCheck.WithoutGuide(reply);
        if (reply.Length == 0 || reply.Replace('’', '\'').Contains(Prompts.DontKnow, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string pages = string.Join('\n', parts.Select(part => $"{part.Title}\n{part.Text}"));
        return AnswerCheck.Problem(reply, pages, question, Prompts.Guide, names) is null
            ? new Answer(Outcome.Answered, reply, Guide: parts[(page ?? 1) - 1].Link)
            : null;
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
