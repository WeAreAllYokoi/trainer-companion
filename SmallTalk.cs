using System.Text.RegularExpressions;
using ADMG101.ModApi.Knowledge;
using ADMG101.ModApi.Servers;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>
/// What Help has for words that aren't about a thing in the game: the general page of the server's guides, and what kind of
/// words they are.
/// </summary>
internal sealed partial class SmallTalk
{
    /// <summary>The mark of a reply that the general facts have.</summary>
    public const string FromFacts = "fact";

    /// <summary>The mark of a reply that isn't about the game.</summary>
    public const string Chat = "chat";

    /// <summary>The mark of a question that the general facts don't answer.</summary>
    public const string Unknown = "?";

    /// <summary>The name of a guide's page of general facts, in the package: <c>wiki/Good-to-Know.md</c>.</summary>
    public const string GeneralPage = "Good-to-Know";

    // The model has room for about 6,000 words, and the reply is quicker with fewer
    private const int MostCharacters = 6000;

    // What goes with the name in "give me 3 free shiny Ralts please"
    private static readonly HashSet<string> Extras =
        [.. "a all an and couple few for free infinite lots many me more my now of one perfect please pls plz really shiny some the unlimited".Split(' ')];

    public SmallTalk(IReadOnlyList<ModGuide> guides)
    {
        var sections = guides.SelectMany(guide => guide.Pages)
            .Where(IsGeneral)
            .SelectMany(page => page.Sections)
            .Where(section => section.Text.Length > 0)
            .Select(section => section.Heading.Length == 0 ? section.Text : $"{section.Heading}\n{section.Text}");
        Facts = Cut(string.Join("\n\n", sections));
    }

    /// <summary>What the general pages of the guides say.</summary>
    public string Facts { get; }

    /// <summary>Whether a guide has the general page.</summary>
    public static bool HasGeneralPage(IEnumerable<ModGuide> guides) =>
        guides.Any(guide => guide.Pages.Any(IsGeneral));

    /// <summary>Whether the player asks what Help is for.</summary>
    public static bool AsksWhatHelpKnows(string question) => AboutHelp().IsMatch(question);

    /// <summary>
    /// Whether the player wants a poem or a joke, and not to know something about what they name. "Tell me what Perish Song
    /// does" is about a move.
    /// </summary>
    public static bool AsksForVerse(string question, IReadOnlyList<NamedThing> things) => SingForMe().IsMatch(question)
        || (Verse().IsMatch(question) && !things.Any(thing => thing.Kind == KnowledgeKinds.Move && VerseWord().IsMatch(thing.Name)));

    /// <summary>
    /// Whether the player wants Help to hand over the Pokémon, item or move they name, as in "give me 3 free shiny Ralts". "Give me
    /// Ralts's stats" wants to know something.
    /// </summary>
    public static bool AsksForPresent(string question, IReadOnlyList<NamedThing> things)
    {
        var ask = Present().Match(question);
        if (!ask.Success || things.Count == 0 || things.Any(thing => thing.Kind is KnowledgeKinds.Place or KnowledgeKinds.Trainer))
        {
            return false;
        }

        // The first letters are enough to tell a name's words from "stats" or "price": "candies" is Candy
        string[] names = [.. things.SelectMany(thing => NameIndex.Words(thing.Name))];
        return NameIndex.Words(AtLevel().Replace(question[ask.Length..], "")).All(word => word.All(char.IsDigit) || Extras.Contains(word)
            || names.Any(name => name.StartsWith(word[..Math.Min(3, word.Length)], StringComparison.Ordinal)));
    }

    /// <summary>
    /// A reply's mark, in lower case, and the reply without marks. The mark is null when the reply doesn't open with one, and "?"
    /// when any says so.
    /// </summary>
    public static (string? Mark, string Said) Marked(string reply)
    {
        var marks = Mark().Matches(reply);
        string? first = marks.Count > 0 && reply[..marks[0].Index].All(letter => !char.IsLetterOrDigit(letter)) ? marks[0].Groups["mark"].Value.ToLowerInvariant() : null;
        return (marks.Any(mark => mark.Groups["mark"].Value == Unknown) ? Unknown : first, Mark().Replace(reply, "").Trim());
    }

    private static bool IsGeneral(ModGuidePage page) => page.Name.Equals(GeneralPage, StringComparison.OrdinalIgnoreCase);

    private static string Cut(string text)
    {
        if (text.Length <= MostCharacters)
        {
            return text;
        }

        int end = text.LastIndexOf('\n', MostCharacters);
        return text[..(end > 0 ? end : MostCharacters)];
    }

    [GeneratedRegex(@"\[(?<mark>fact|chat|\?)\]", RegexOptions.IgnoreCase)]
    private static partial Regex Mark();

    [GeneratedRegex(@"^\W*(?:(?:hi|hey|hello|ok|so|and|pls|please)\W+)?(?:help(?: me)?|commands?"
        + @"|what (?:can|do|could) (?:(?:you|u) (?:do|know|help(?: me)? with|answer)|i ask(?: (?:you|u))?)"
        + @"|what are you(?: for)?|how do (?:you|u) work|how does this work)\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex AboutHelp();

    // One word may stand between, as in "tell me a silly joke", but "any song moves" is about moves
    [GeneratedRegex(@"\b(?:give|hear|know|make|sing|tell|write)(?: (?:a|an|another|any|me|one|some|us|your))*(?: \w+)? (?:haiku|joke|poem|rap|rhyme|song)s?\b(?! (?:do|does|is|moves?)\b)",
        RegexOptions.IgnoreCase)]
    private static partial Regex Verse();

    [GeneratedRegex(@"\bsing (?:for |to )?(?:me|us)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SingForMe();

    [GeneratedRegex(@"\b(?:rap|sing|song)\b", RegexOptions.IgnoreCase)]
    private static partial Regex VerseWord();

    [GeneratedRegex(@"\b(?:at |on )?(?:level|lvl|lv) ?\d+\b", RegexOptions.IgnoreCase)]
    private static partial Regex AtLevel();

    [GeneratedRegex(@"^\W*(?:(?:can|could|will) (?:you|u) |pls |please )?(?:just )?(?:give me|gimme|spawn(?: me| in)?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Present();
}
