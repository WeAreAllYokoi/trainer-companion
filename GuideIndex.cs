using ADMG101.ModApi.Knowledge;
using ADMG101.ModApi.Servers;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>A part of a mod's guide that a question may be about.</summary>
/// <param name="Link">Where a player reads it.</param>
/// <param name="Title">The page's title, and the part's heading if it has one.</param>
/// <param name="Text">What it says.</param>
/// <param name="Covers">How much of the question's own words are in it, from 0 to 1.</param>
internal sealed record GuidePart(ServerChatGuideLink Link, string Title, string Text, double Covers);

/// <summary>
/// Finds the parts of the server's guides that a question is about, by the words they share: rare words count for more, and
/// words of a title for more than words of the text (BM25).
/// </summary>
internal sealed class GuideIndex
{
    // A longer part is cut: the model reads several, and has room for about 6,000 words
    private const int LongestText = 2000;
    private const int LongestTitle = 200;
    private const int TitleWeight = 3;

    // "Wild Pokémon: Old Rod" heads a list on dozens of pages, and they would crowd out the page that says who gives you one.
    // Headings that differ only after a colon count as one
    private const int MostOfOneHeading = 2;

    // BM25's usual values: how fast a repeated word stops counting, and how much a long part is held back
    private const double Repeats = 1.2;
    private const double Length = 0.75;

    // Words that say nothing about what is asked
    private static readonly HashSet<string> Empty =
    [
        .. """
        a about after again against all am an and any anyone anything anywhere are as at be been before best but by can cant could did
        do does doesnt dont else ever exactly find for from get gets getting give gives go goes going good got had has have
        help here how i id if im in into is isnt it its ive just know like make me mine more most much my need no not now of
        off ok on once one or other our out past please pls r right should show shows so some someone something tell than that thats the
        their them then there these they thing this those to too u up ur us use used using want was way we well were what whats
        when where wheres which who whos why will with work would yes you your
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries),
    ];

    private readonly List<(GuidePart Part, Dictionary<string, int> Words, int Count)> _parts = [];
    private readonly Dictionary<string, int> _partsWith = [];
    private readonly double _usualCount;

    public GuideIndex(IReadOnlyList<ModGuide> guides)
    {
        foreach (var guide in guides)
        {
            foreach (var page in guide.Pages)
            {
                foreach (var section in page.Sections.Where(section => section.Text.Length > 0))
                {
                    Add(guide.ModId, page, section);
                }
            }
        }

        foreach (string word in _parts.SelectMany(part => part.Words.Keys))
        {
            _partsWith[word] = _partsWith.GetValueOrDefault(word) + 1;
        }

        _usualCount = _parts.Count == 0 ? 1 : _parts.Average(part => part.Count);
    }

    /// <summary>
    /// The parts closest to <paramref name="question"/>, best first and at most <paramref name="most"/>. The names in
    /// <paramref name="meant"/> stand in for the player's misspellings of them, but not trainers': "cheater" isn't Chester.
    /// </summary>
    public IReadOnlyList<GuidePart> Find(string question, IEnumerable<NamedThing> meant, int most)
    {
        var words = Words(question).ToHashSet();
        foreach (var thing in meant)
        {
            if (thing.Typed is { } typed && thing.Kind != KnowledgeKinds.Trainer)
            {
                words.ExceptWith(Words(typed));
                words.UnionWith(Words(thing.Name));
            }
        }

        return [.. _parts
            .Select(part => (part.Part, Score: Score(part.Words, part.Count, words), Found: words.Count(part.Words.ContainsKey)))
            .Where(part => part.Found > 0)
            .OrderByDescending(part => part.Score)
            .GroupBy(part => part.Part.Link.Section is { } heading ? heading.Split(':')[0] : part.Part.Link.Page)
            .SelectMany(same => same.Take(MostOfOneHeading))
            .OrderByDescending(part => part.Score)
            .Take(most)
            .Select(part => part.Part with { Covers = (double)part.Found / words.Count })];
    }

    private void Add(string modId, ModGuidePage page, ModGuideSection section)
    {
        var words = new Dictionary<string, int>();
        void Count(string text, int weight)
        {
            foreach (string word in Words(text))
            {
                words[word] = words.GetValueOrDefault(word) + weight;
            }
        }

        Count(page.Title, TitleWeight);
        Count(section.Heading, TitleWeight);
        Count(section.Text, 1);
        string title = section.Heading.Length == 0 ? page.Title : $"{page.Title}, {section.Heading}";
        // The chat takes no longer heading in a link; without one the link opens the page's top
        var link = new ServerChatGuideLink(modId, page.Name, section.Heading.Length is 0 or > IServerChatTabs.MaxLineLength ? null : section.Heading);
        _parts.Add((new GuidePart(link, title.Length <= LongestTitle ? title : title[..LongestTitle], Cut(section.Text), 0), words, words.Values.Sum()));
    }

    // At the end of a line when there is one
    private static string Cut(string text)
    {
        if (text.Length <= LongestText)
        {
            return text;
        }

        int end = text.LastIndexOf('\n', LongestText);
        return text[..(end > 0 ? end : LongestText)];
    }

    private double Score(Dictionary<string, int> part, int count, HashSet<string> words)
    {
        double score = 0;
        foreach (string word in words)
        {
            if (part.TryGetValue(word, out int times))
            {
                int with = _partsWith[word];
                double rare = Math.Log(1 + ((_parts.Count - with + 0.5) / (with + 0.5)));
                score += rare * times * (Repeats + 1) / (times + (Repeats * (1 - Length + (Length * count / _usualCount))));
            }
        }

        return score;
    }

    // One form for a word and its plural, so "berries" finds "Berry"
    private static IEnumerable<string> Words(string text) =>
        NameIndex.Words(text).Where(word => !Empty.Contains(word)).Select(word => word switch
        {
            { Length: > 4 } when word.EndsWith("ies", StringComparison.Ordinal) => word[..^3] + "y",
            { Length: > 3 } when word[^1] == 's' && word[^2] != 's' => word[..^1],
            _ => word,
        });
}
