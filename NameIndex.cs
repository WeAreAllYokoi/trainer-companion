using System.Text;
using ADMG101.ModApi.Knowledge;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>Something the game knows that a question names.</summary>
/// <param name="Name">The name as the game has it.</param>
/// <param name="Kind">Its kind (<see cref="KnowledgeKinds"/>).</param>
/// <param name="Typed">The player's words for it, when they are a misspelling; null when they are the name.</param>
internal sealed record NamedThing(string Name, string Kind, string? Typed);

/// <summary>Finds the game's names in what a player types: any capitals, no spaces or hyphens needed, small mistakes allowed.</summary>
internal sealed class NameIndex
{
    private const int MostWords = 6;
    private const int MostMisspelledWords = 3;

    // A misspelling could be of several names as close as each other; this many are looked up
    private const int MostGuesses = 2;

    // A shorter word is guessed only as a species: "joke" is no trainer called Jose
    private const int ShortWord = 6;

    // Which kind a misspelling is taken for when several names are as close
    private static readonly string[] KindOrder =
    [
        KnowledgeKinds.Species, KnowledgeKinds.Place, KnowledgeKinds.Move, KnowledgeKinds.Item, KnowledgeKinds.Ability,
        KnowledgeKinds.Type, KnowledgeKinds.Trainer, KnowledgeKinds.Setting,
    ];

    // Each name's words joined, so "ultra ball", "ultraball" and "Ultra-Ball" are one key
    private readonly Dictionary<string, List<(string Name, string Kind)>> _names = [];
    private readonly Dictionary<string, List<(string Name, string Kind)>> _otherNames = [];
    private readonly ILookup<char, string> _byFirstLetter;

    public NameIndex(IGameKnowledge knowledge)
    {
        foreach (string kind in KindOrder.Where(knowledge.Kinds.Contains))
        {
            foreach (string name in knowledge.Names(kind).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                Add(_names, string.Concat(Words(name)), name, kind);
                foreach (string other in OtherNames(name, kind))
                {
                    Add(_otherNames, other, name, kind);
                }
            }
        }

        _byFirstLetter = _names.Keys.Concat(_otherNames.Keys).Distinct().ToLookup(key => key[0]);
    }

    /// <summary>What <paramref name="question"/> names, in order and each once.</summary>
    public IReadOnlyList<NamedThing> Find(string question)
    {
        string[] words = Words(question);
        bool[] isTaken = new bool[words.Length];
        var found = new List<(int At, NamedThing Thing)>();
        // Longest first, so "fire stone" is the item and not the type
        for (int count = Math.Min(MostWords, words.Length); count > 0; count--)
        {
            for (int at = 0; at + count <= words.Length; at++)
            {
                if (!isTaken.AsSpan(at, count).Contains(true) && Lookup(string.Concat(words[at..(at + count)])) is { } things)
                {
                    isTaken.AsSpan(at, count).Fill(true);
                    int start = at;
                    found.AddRange(things.Select(thing => (start, new NamedThing(thing.Name, thing.Kind, null))));
                }
            }
        }

        for (int count = Math.Min(MostMisspelledWords, words.Length); count > 0; count--)
        {
            for (int at = 0; at + count <= words.Length; at++)
            {
                if (isTaken.AsSpan(at, count).Contains(true) || CommonWords.Has(words[at]) || CommonWords.Has(words[at + count - 1]))
                {
                    continue;
                }

                var guesses = Guess(string.Concat(words[at..(at + count)]));
                if (guesses.Count > 0)
                {
                    isTaken.AsSpan(at, count).Fill(true);
                    string typed = string.Join(' ', words[at..(at + count)]);
                    int start = at;
                    found.AddRange(guesses.Select(guess => (start, new NamedThing(guess.Name, guess.Kind, typed))));
                }
            }
        }

        return [.. found.OrderBy(item => item.At).Select(item => item.Thing).DistinctBy(thing => (thing.Name, thing.Kind))];
    }

    /// <summary>
    /// The names <paramref name="answer"/> gives, by its own capitals: "Rest" is the move and "the rest" isn't. Each comes
    /// with the words the answer has for it and everything they could name: Roxanne is Leader Roxanne.
    /// Those only of kinds that <paramref name="isFree"/> allows are left out.
    /// </summary>
    public IEnumerable<(string Said, IReadOnlyList<string> Names)> NamesIn(string answer, Func<string, bool>? isFree = null)
    {
        var spans = WordSpans(answer);
        bool[] isTaken = new bool[spans.Count];
        for (int count = Math.Min(MostWords, spans.Count); count > 0; count--)
        {
            for (int at = 0; at + count <= spans.Count; at++)
            {
                var (start, word) = spans[at];
                bool isName = char.IsUpper(answer[start]) || char.IsDigit(answer[start]);
                // The first word of a sentence has a capital whatever it is
                bool isPlain = count == 1 && CommonWords.Has(word) && StartsSentence(answer, start);
                if (!isName || isPlain || isTaken.AsSpan(at, count).Contains(true)
                    || Lookup(string.Concat(spans.Skip(at).Take(count).Select(span => span.Word))) is not { } things
                    || (isFree is not null && things.All(thing => isFree(thing.Kind))))
                {
                    continue;
                }

                isTaken.AsSpan(at, count).Fill(true);
                yield return (string.Join(' ', spans.Skip(at).Take(count).Select(span => span.Word)), [.. things.Select(thing => thing.Name)]);
            }
        }
    }

    /// <summary>Whether <paramref name="name"/> is a trainer's and nothing else's.</summary>
    public bool IsTrainer(string name) =>
        Lookup(string.Concat(Words(name))) is { } things && things.All(thing => thing.Kind == KnowledgeKinds.Trainer);

    /// <summary>The words of <paramref name="text"/>, in small letters without accents, apostrophes or punctuation.</summary>
    public static string[] Words(string text) => [.. WordSpans(text).Select(span => span.Word)];

    private static List<(int Start, string Word)> WordSpans(string text)
    {
        var words = new List<(int, string)>();
        var word = new StringBuilder();
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            char c = i < text.Length ? text[i] : ' ';
            if (c is '\'' or '’' or '‘')
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                start = word.Length == 0 ? i : start;
                word.Append(Plain(c));
                continue;
            }

            if (word.Length > 0)
            {
                words.Add((start, word.ToString()));
                word.Clear();
            }

            if (c is '♀' or '♂')
            {
                words.Add((i, c == '♀' ? "female" : "male"));
            }
        }

        return words;
    }

    // Written out, because string.Normalize leaves accents on where .NET has no language data, as on a Linux server without ICU
    private static char Plain(char c) => char.ToLowerInvariant(c) switch
    {
        >= 'à' and <= 'å' => 'a',
        'ç' => 'c',
        >= 'è' and <= 'ë' => 'e',
        >= 'ì' and <= 'ï' => 'i',
        'ñ' => 'n',
        >= 'ò' and <= 'ö' => 'o',
        >= 'ù' and <= 'ü' => 'u',
        'ý' or 'ÿ' => 'y',
        var letter => letter,
    };

    private static bool StartsSentence(string text, int at)
    {
        string before = text[..at].TrimEnd(' ', '"', '“', '(');
        return before.Length == 0 || before[^1] is '.' or '!' or '?' or ':';
    }

    private static void Add(Dictionary<string, List<(string Name, string Kind)>> names, string key, string name, string kind)
    {
        if (key.Length == 0)
        {
            return;
        }

        if (!names.TryGetValue(key, out var things))
        {
            names.Add(key, things = []);
        }

        if (!things.Contains((name, kind)))
        {
            things.Add((name, kind));
        }
    }

    // Other ways players say a name, joined as the names are
    private static IEnumerable<string> OtherNames(string name, string kind)
    {
        string[] words = Words(name);
        if (words.Length < 2)
        {
            yield break;
        }

        int form = name.IndexOf(" (", StringComparison.Ordinal);
        if (form > 0)
        {
            // Raichu (Alola) is Alolan Raichu, and Charizard (Mega X) is Mega Charizard X
            string plain = string.Concat(Words(name[..form]));
            string[] forms = Words(name[form..]);
            string rest = string.Concat(forms.Skip(1));
            foreach (string ending in (string[])["", "n", "an", "ian"])
            {
                yield return forms[0] + ending + plain + rest;
            }

            yield break;
        }

        switch (kind)
        {
            case KnowledgeKinds.Trainer:
                // Leader Roxanne is Roxanne, and Interviewer Gabby & Ty is Gabby and Ty
                if (!name.Contains(" & ", StringComparison.Ordinal))
                {
                    yield return words[^1];
                }
                else if (words.Length > 2)
                {
                    yield return words[^2] + words[^1];
                    yield return words[^2] + "and" + words[^1];
                }

                break;
            case KnowledgeKinds.Place:
                if (words[^1] is "town" or "city")
                {
                    yield return string.Concat(words[..^1]);
                }
                else if (words[0] == "mt")
                {
                    yield return "mount" + string.Concat(words[1..]);
                }

                break;
            case KnowledgeKinds.Setting:
                // B_CRIT_CHANCE is crit chance
                yield return string.Concat(words.SkipWhile(word => word.Length <= 2));
                break;
            default:
                if (words[^1] is "female" or "male")
                {
                    yield return string.Concat(words[..^1]);
                }

                break;
        }
    }

    private List<(string Name, string Kind)>? Lookup(string key)
    {
        foreach (string word in Singulars(key))
        {
            // Another way to say a name counts only where nothing has that name itself: a trainer called Ruby isn't what
            // "ruby" asks about when there is an item called Ruby
            if (_names.TryGetValue(word, out var things)
                || (!CommonWords.Has(word) && _otherNames.TryGetValue(word, out things)))
            {
                return things;
            }
        }

        return null;
    }

    // The word, then what it is the plural or the possessive of
    private static IEnumerable<string> Singulars(string key)
    {
        yield return key;
        if (key.Length > 3 && key[^1] == 's')
        {
            yield return key[..^1];
            if (key.EndsWith("ies", StringComparison.Ordinal))
            {
                yield return key[..^3] + "y";
            }
        }
    }

    // The names a misspelled word is closest to. People get a name's first letter right, and asking for it keeps "test" from
    // being Rest
    private List<(string Name, string Kind)> Guess(string typed)
    {
        if (typed.Length < 4 || typed.All(char.IsDigit))
        {
            return [];
        }

        int closest = typed.Length < 8 ? 1 : 2;
        var names = new List<(string Name, string Kind)>();
        foreach (string word in Singulars(typed))
        {
            foreach (string key in _byFirstLetter[word[0]])
            {
                // One letter of three is another word, not a slip
                if (key.Length < 4 || Math.Abs(key.Length - word.Length) > closest || HasOtherNumber(key, word))
                {
                    continue;
                }

                var things = (_names.GetValueOrDefault(key) ?? _otherNames[key])
                    .Where(thing => typed.Length >= ShortWord || thing.Kind == KnowledgeKinds.Species).ToList();
                int distance = Distance(word, key);
                if (distance > closest || things.Count == 0)
                {
                    continue;
                }

                if (distance < closest)
                {
                    closest = distance;
                    names.Clear();
                }

                names.AddRange(things);
            }
        }

        return [.. names.Distinct().OrderBy(name => Array.IndexOf(KindOrder, name.Kind)).Take(MostGuesses)];
    }

    // Route 102 isn't a misspelling of Route 101, nor TM12 of TM13
    private static bool HasOtherNumber(string a, string b) => !a.Where(char.IsDigit).SequenceEqual(b.Where(char.IsDigit));

    // How many letters were added, left out, changed or swapped with the next
    private static int Distance(string a, string b)
    {
        int[] before = new int[b.Length + 1];
        int[] last = [.. Enumerable.Range(0, b.Length + 1)];
        for (int i = 1; i <= a.Length; i++)
        {
            int[] row = new int[b.Length + 1];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int change = a[i - 1] == b[j - 1] ? 0 : 1;
                row[j] = Math.Min(Math.Min(last[j], row[j - 1]) + 1, last[j - 1] + change);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    row[j] = Math.Min(row[j], before[j - 2] + 1);
                }
            }

            (before, last) = (last, row);
        }

        return last[b.Length];
    }
}
