using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ADMG101.ModApi.Knowledge;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>What the facts have on where the things in a question are.</summary>
internal enum FactPlace
{
    /// <summary>A place for each, or the question isn't about where something is.</summary>
    Known,

    /// <summary>A place for some, or something else that may answer the question.</summary>
    Partly,

    /// <summary>A place for none, and the question is about nothing else.</summary>
    None,
}

/// <summary>
/// Gathers what the game knows about the things a question names. What says something about two of them comes first: a small
/// model reads one line that answers the question better than the same line among forty like it.
/// </summary>
internal sealed partial class FactPicker
{
    /// <summary>The most characters of facts a question comes with, so they fit an 8,192-token context with the rules.</summary>
    public const int MostCharacters = 14000;

    private const int MostThings = 6;
    private const int MostMentions = 12;
    private const string TypeLabel = "Type";
    private const string DamageLabel = "Damage";
    private const string BattleLabel = "Battle";
    private const string FoundLabel = "Found at";
    private const string Rematch = "rematch";

    private readonly IGameKnowledge _knowledge;

    // The lines of other things that start with this one's name, such as Eevee's "Evolves into: Jolteon — with Thunder Stone"
    private readonly Dictionary<string, List<string>> _mentions = new(StringComparer.OrdinalIgnoreCase);

    public FactPicker(IGameKnowledge knowledge)
    {
        _knowledge = knowledge;
        var species = knowledge.Names(KnowledgeKinds.Species).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in species.SelectMany(knowledge.Find).Where(entry => entry.Kind == KnowledgeKinds.Species))
        {
            foreach (var fact in entry.Facts)
            {
                string about = fact.Value.Split(" — ", 2)[0];
                if (!species.Contains(about))
                {
                    continue;
                }

                if (!_mentions.TryGetValue(about, out var lines))
                {
                    _mentions.Add(about, lines = []);
                }

                lines.Add($"{entry.Name}: {fact.Label}: {fact.Value}");
            }
        }
    }

    /// <summary>The facts about <paramref name="things"/>, which <paramref name="question"/> names, one to a line.</summary>
    public string Pick(IReadOnlyList<NamedThing> things, string question)
    {
        bool isRematch = question.Contains(Rematch, StringComparison.OrdinalIgnoreCase);
        NamedThing[] named = [.. things.Take(MostThings)];
        var lines = new List<string>();
        foreach (var thing in named.Where(thing => thing.Typed is not null))
        {
            lines.Add($"\"{thing.Typed}\" in the question means {thing.Name} ({thing.Kind}).");
        }

        lines.AddRange(named.Select(target => BestAgainst(target, named)).OfType<string>());
        foreach (var one in named)
        {
            foreach (var other in named)
            {
                if (!one.Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase))
                {
                    lines.AddRange(AboutBoth(one, other, isRematch));
                }
            }
        }

        lines = [.. lines.Distinct()];
        int most = (MostCharacters - lines.Sum(line => line.Length)) / named.Length;
        foreach (var thing in named)
        {
            lines.AddRange(About(thing, most, isRematch));
        }

        string facts = string.Join('\n', lines.Distinct());
        return facts.Length <= MostCharacters ? facts : facts[..facts.LastIndexOf('\n', MostCharacters)];
    }

    // A trainer's rematches have other teams, and a small model runs them together: they are left out unless asked about
    private IEnumerable<KnowledgeEntry> Entries(NamedThing thing, bool isRematch = false) =>
        _knowledge.Find(thing.Name).Where(entry => entry.Kind == thing.Kind && (isRematch || !entry.Facts.Any(fact =>
            fact.Label == BattleLabel && fact.Value.StartsWith(Rematch, StringComparison.OrdinalIgnoreCase))));

    private IEnumerable<string> AboutBoth(NamedThing one, NamedThing other, bool isRematch)
    {
        foreach (var entry in Entries(one, isRematch))
        {
            string battle = entry.Facts.FirstOrDefault(fact => fact.Label == BattleLabel) is { } which ? $" ({which.Value})" : "";
            foreach (var fact in entry.Facts.Where(fact => Names(fact.Value, other.Name)))
            {
                yield return $"{entry.Name}{battle}: {fact.Label}: {fact.Value}";
            }
        }

        if (one.Kind == KnowledgeKinds.Place)
        {
            bool isThere = false;
            foreach (var entry in _knowledge.At(one.Name))
            {
                foreach (var fact in entry.Facts.Where(fact => Names(fact.Value, other.Name)))
                {
                    isThere = true;
                    yield return $"{one.Name}, {entry.Name}: {fact.Value}";
                }
            }

            // A small model finds it hard to say no from a list, so it is told. The lists don't have fixed encounters, so for the
            // Electrode of Aqua Hideout the "no" is wrong; a species in no list at all gets neither yes nor no (InNoTable)
            if (!isThere && other.Kind == KnowledgeKinds.Species && IsInTables(other))
            {
                yield return $"{other.Name} is not in the random encounters at {one.Name}.";
            }
        }

        foreach (string compared in Compared(one, other))
        {
            yield return compared;
        }

        // What the one's moves do to the other: a type's, or the move's own. A small model calls Thunder Wave super effective
        if (one.Kind == KnowledgeKinds.Move && IsStatus(one))
        {
            if (other.Kind is KnowledgeKinds.Species or KnowledgeKinds.Type)
            {
                yield return $"{one.Name} is a Status move: it does no damage to {other.Name}.";
            }
        }
        else if (one.Kind is KnowledgeKinds.Move or KnowledgeKinds.Type && other.Kind is KnowledgeKinds.Species or KnowledgeKinds.Type
            && Types(one) is [var attack] && Types(other) is { Length: > 0 } defends
            && Matchup(attack, defends, DamageLabel) is { } damage)
        {
            string defender = other.Kind == KnowledgeKinds.Species ? $"{other.Name} ({string.Join('/', defends)})" : other.Name;
            string attacker = one.Kind == KnowledgeKinds.Move ? $"{one.Name} ({attack})" : $"{one.Name} moves";
            yield return $"{attacker} against {defender}: {damage}. {InWords(other.Name, attack, damage)}";
        }
    }

    /// <summary>
    /// The species of <paramref name="things"/> that no encounter table lists, such as Feebas. It is met some other way, so
    /// nothing in the facts can say whether it is at a place.
    /// </summary>
    public IEnumerable<string> InNoTable(IEnumerable<NamedThing> things) =>
        things.Where(thing => thing.Kind == KnowledgeKinds.Species && !IsInTables(thing)).Select(thing => thing.Name);

    /// <summary>
    /// What the facts have when <paramref name="question"/> asks where something is, how to get it or what to do with it. They
    /// have no place for an item, a move's machine, a trainer, or a species that no encounter table lists and nothing evolves
    /// into.
    /// </summary>
    public FactPlace PlaceInFacts(IReadOnlyList<NamedThing> things, string question)
    {
        bool asksWhere = AsksWhere().IsMatch(question);
        if ((!asksWhere && !MayAskWhere().IsMatch(question)) || !things.Any(HasNoPlace))
        {
            return FactPlace.Known;
        }

        // "Can I buy one for 800" may have its answer in the facts, "where can I buy one" can't
        return asksWhere && things.All(HasNoPlace) ? FactPlace.None : FactPlace.Partly;
    }

    private bool HasNoPlace(NamedThing thing) => thing.Kind switch
    {
        KnowledgeKinds.Item or KnowledgeKinds.Move or KnowledgeKinds.Trainer => true,
        KnowledgeKinds.Species => !IsInTables(thing) && !IsEvolvedInto(thing),
        _ => false,
    };

    private bool IsStatus(NamedThing move) =>
        Entries(move).SelectMany(entry => entry.Facts).Any(fact => fact is { Label: "Category", Value: "Status" });

    private bool IsEvolvedInto(NamedThing species) =>
        _mentions.TryGetValue(species.Name, out var lines) && lines.Any(line => line.Contains(": Evolves into: ", StringComparison.Ordinal));

    private bool IsInTables(NamedThing species) =>
        Entries(species).SelectMany(entry => entry.Facts).Any(fact => fact.Label == FoundLabel);

    // Which of two things of a kind has more of what both have a number for, or that they are equal
    private IEnumerable<string> Compared(NamedThing one, NamedThing other)
    {
        if (one.Kind != other.Kind || Entries(one).FirstOrDefault() is not { } mine || Entries(other).FirstOrDefault() is not { } theirs)
        {
            yield break;
        }

        foreach (var fact in mine.Facts)
        {
            if (theirs.Facts.FirstOrDefault(their => their.Label == fact.Label) is not { } same
                || Amount(fact.Value) is not { } more || Amount(same.Value) is not { } less || more < less)
            {
                continue;
            }

            yield return more == less
                ? $"{fact.Label}: {string.Join(" and ", new[] { one.Name, other.Name }.Order(StringComparer.Ordinal))} are equal, {fact.Value}"
                : $"{fact.Label}: {one.Name} has more ({fact.Value}) than {other.Name} ({same.Value})";
        }
    }

    private static int? Amount(string value) =>
        int.TryParse(value.TrimEnd('%'), NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out int amount) ? amount : null;

    private IEnumerable<string> About(NamedThing thing, int most, bool isRematch)
    {
        foreach (var entry in Entries(thing, isRematch))
        {
            // A place's own entry only names its tables, which follow in full, and "Grass" there reads like a Pokémon
            var facts = entry.Facts.Where(fact => fact.Label != "Wild encounters").ToList();
            if (facts.Count > 0)
            {
                yield return $"{entry.Name} ({entry.Kind}{By(entry)}): {Body(facts, most)}";
            }
        }

        if (thing.Kind == KnowledgeKinds.Type)
        {
            // "Resists" is what the type itself resists, and a small model gives it for "what resists water" too
            var facts = Entries(thing).SelectMany(entry => entry.Facts).ToList();
            if (facts.Find(fact => fact.Label == "Not very effective against") is { } weak)
            {
                yield return $"What resists {thing.Name} moves: {weak.Value}";
            }

            if (facts.Find(fact => fact.Label == "No effect on") is { } none)
            {
                yield return $"What is immune to {thing.Name} moves: {none.Value}";
            }
        }

        if (thing.Kind == KnowledgeKinds.Place)
        {
            foreach (var entry in _knowledge.At(thing.Name))
            {
                yield return $"{thing.Name}, {entry.Name}{By(entry)}: {Body(entry.Facts, most)}";
            }
        }

        if (thing.Kind == KnowledgeKinds.Species)
        {
            if (Types(thing) is { Length: > 0 } types)
            {
                yield return $"{thing.Name} takes {Matchups(types)}. Every other type does normal damage to it.";
            }

            // Without this a small model gives Sableye (Mega) for what Sableye evolves into
            if (!Entries(thing).SelectMany(entry => entry.Facts).Any(fact => fact.Label == "Evolves into"))
            {
                yield return $"No evolution is listed for {thing.Name}.";
            }

            if (BestPlaces(thing) is { } best)
            {
                yield return best;
            }

            foreach (string line in _mentions.GetValueOrDefault(thing.Name, []).Take(MostMentions))
            {
                yield return line;
            }
        }
    }

    // Said only when a mod changed the thing: the game's own tables mean nothing to a player
    private static string By(KnowledgeEntry entry) =>
        entry.Source.StartsWith("the mod ", StringComparison.Ordinal) || entry.Source.StartsWith("the mods ", StringComparison.Ordinal)
            ? $", from {entry.Source}"
            : "";

    // The entry's facts. When they are too long, the longest list goes, and the model is told so it doesn't say no from it
    private static string Body(IReadOnlyList<KnowledgeFact> facts, int most)
    {
        var groups = facts.GroupBy(fact => fact.Label)
            .Select(group => (Label: group.Key, Text: string.Join("; ", group.Select(fact => $"{fact.Label}: {fact.Value}")), Count: group.Count()))
            .ToList();
        while (groups.Sum(group => group.Text.Length + 2) > most && groups.Any(group => group.Count > 1))
        {
            int longest = groups.IndexOf(groups.Where(group => group.Count > 1).MaxBy(group => group.Text.Length));
            var (label, _, count) = groups[longest];
            groups[longest] = (label, $"{label}: {count} that aren't listed here", 1);
        }

        return string.Join("; ", groups.Select(group => group.Text));
    }

    // Comparing a long list of percentages is where a small model slips, so it is told the answer
    private string? BestPlaces(NamedThing thing)
    {
        var found = Entries(thing).SelectMany(entry => entry.Facts).Where(fact => fact.Label == FoundLabel).ToList();
        var places = found.Select(fact => Share().Match(fact.Value)).Where(match => match.Success)
            .Select(match => (Place: match.Groups["place"].Value, Percent: int.Parse(match.Groups["percent"].Value, CultureInfo.InvariantCulture)))
            .ToList();
        if (places.Count < 2)
        {
            return null;
        }

        int most = places.Max(place => place.Percent);
        var best = places.Where(place => place.Percent == most).Select(place => place.Place).Distinct();
        // The game's facts leave the percentage off where a place's maps differ
        string where = places.Count == found.Count ? "Best place" : "Of the places with a known percentage, the best";
        return $"{where} to find {thing.Name}: {string.Join(", or ", best)}, in {most}% of encounters";
    }

    private string[] Types(NamedThing thing) => thing.Kind == KnowledgeKinds.Type
        ? [thing.Name]
        : Entries(thing).SelectMany(entry => entry.Facts).FirstOrDefault(fact => fact.Label == TypeLabel)?.Value.Split(", ") ?? [];

    private string Matchups(string[] defends)
    {
        var text = new StringBuilder();
        foreach (var group in _knowledge.Names(KnowledgeKinds.Type).Select(attack => (Attack: attack, Damage: Matchup(attack, defends, DamageLabel)))
            .Where(matchup => matchup.Damage?.StartsWith("1×", StringComparison.Ordinal) == false).GroupBy(matchup => matchup.Damage))
        {
            text.Append(text.Length > 0 ? "; " : "").Append(group.Key).Append(" from ")
                .AppendJoin(", ", group.Select(matchup => matchup.Attack));
        }

        return text.ToString();
    }

    // "Thunderbolt or Earthquake on Swampert": which of the ones asked about its types make the better one. A move has to have
    // more power against it too, and one with no power, or one that varies, isn't compared. Power alone doesn't decide it: a
    // move's power is for one hit, and the facts don't count its hits
    private string? BestAgainst(NamedThing target, IReadOnlyList<NamedThing> named)
    {
        if (target.Kind != KnowledgeKinds.Species || Types(target) is not { Length: > 0 } defends)
        {
            return null;
        }

        var asked = named.Where(thing => thing.Kind is KnowledgeKinds.Move or KnowledgeKinds.Type).ToList();
        bool areMoves = asked.TrueForAll(thing => thing.Kind == KnowledgeKinds.Move);
        var attacks = new List<(string Name, double Times, double Damage)>();
        foreach (var thing in asked)
        {
            int? power = thing.Kind == KnowledgeKinds.Move ? Power(thing) : 1;
            if (power is null || Types(thing) is not [var attack] || Matchup(attack, defends, DamageLabel) is not { } damage
                || Times(damage) is not { } times)
            {
                return null;
            }

            attacks.Add((thing.Name, times, areMoves ? times * power.Value : times));
        }

        attacks = [.. attacks.OrderByDescending(attack => attack.Times)];
        return attacks.Count > 1 && attacks.Skip(1).All(other => attacks[0].Times > other.Times && attacks[0].Damage > other.Damage)
            ? $"The better one to use on {target.Name}: {attacks[0].Name}"
            : null;
    }

    // The game gives a move whose power varies a power of 1
    private int? Power(NamedThing move) =>
        Entries(move).SelectMany(entry => entry.Facts).FirstOrDefault(fact => fact.Label == "Power") is { } fact
            && Amount(fact.Value) is > 1 and var power ? power : null;

    private static double? Times(string damage) => damage[0] switch
    {
        '½' => 0.5,
        '¼' => 0.25,
        >= '0' and <= '9' => double.Parse(damage[..damage.IndexOf('×')], CultureInfo.InvariantCulture),
        _ => null,
    };

    // Whether that makes it weak: from "normal damage" alone, a small model says yes as often as no
    private static string InWords(string defender, string attack, string damage) => damage[0] switch
    {
        '2' or '4' => $"{defender} is weak to {attack}.",
        '1' => $"{defender} is not weak to {attack}, and doesn't resist it.",
        '0' => $"{defender} is not weak to {attack}: it is immune.",
        _ => $"{defender} is not weak to {attack}: it resists it.",
    };

    // The game's own chart, "Fire vs Flying/Water", whichever way round it has the two types
    private string? Matchup(string attack, string[] defends, string label) =>
        (_knowledge.Find($"{attack} vs {string.Join('/', defends)}").FirstOrDefault()
            ?? _knowledge.Find($"{attack} vs {string.Join('/', defends.Reverse())}").FirstOrDefault())
        ?.Facts.FirstOrDefault(fact => fact.Label == label)?.Value;

    // "Route 102, Grass, any time, Lv 4, 4% of encounters"
    [GeneratedRegex(@"^(?<place>[^,]+), .*, (?<percent>\d+)% of encounters$")]
    private static partial Regex Share();

    // Whether the text has the name as whole words: Mew isn't in Mewtwo
    private static bool Names(string text, string name)
    {
        for (int at = text.IndexOf(name, StringComparison.OrdinalIgnoreCase); at >= 0;
            at = text.IndexOf(name, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = at + name.Length;
            if ((at == 0 || !char.IsLetterOrDigit(text[at - 1])) && (end == text.Length || !char.IsLetterOrDigit(text[end])))
            {
                return true;
            }
        }

        return false;
    }

    // Plainly about where something is, whatever else it says: only then is it safe not to ask the facts
    [GeneratedRegex(@"\b(?:any)?wheres?\b|\bwere (?:do|can|is)\b|\bwho (?:gives|sells|trades)\b|\bhow (?:(?:do|can|to|would) )?(?:(?:i|you|u|we) )?(?:get|find|obtain|catch|buy)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AsksWhere();

    // Anything that may be: a guide asked for nothing costs a moment. A level, a price and a catch rate are always facts
    [GeneratedRegex(@"^(?!.*\b(?:what level|how much|how many|catch rate)\b).*\b(?:where|wheres|anywhere|who has|get|find|obtain|catch|buy|trade|what (?:do|should|can) i do)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MayAskWhere();
}
