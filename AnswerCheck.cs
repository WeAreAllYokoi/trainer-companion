using System.Globalization;
using System.Text.RegularExpressions;
using ADMG101.ModApi.Knowledge;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>
/// Finds what an answer says that it can't have from the facts: a model that guesses gives a number or a name. Numbers count
/// in digits and names with a capital, as models write them.
/// </summary>
internal static partial class AnswerCheck
{
    // This many of the rules' words in a row are the rules, not an answer
    private const int RuleWords = 7;

    // Trainers' names that begin an ordinary sentence. May isn't one of them, so nothing made up about her gets through
    private static readonly HashSet<string> s_alsoWords = [.. "autumn chase daisy dusty grace hope joy ray red rich rose violet".Split(' ')];

    // "Yes, it is." and no more
    private const int FewWords = 4;

    /// <summary>
    /// What is wrong with <paramref name="answer"/>, for the owner, or null when nothing is. Small talk may
    /// mention any species and a Poké Ball, and a trainer's name may be an ordinary word there, as in "Hope you have fun".
    /// </summary>
    public static string? Problem(string answer, string facts, string question, string rules, NameIndex names, bool isChat = false)
    {
        var known = Numbers(facts).Concat(Numbers(question)).ToHashSet();
        foreach (string number in Numbers(answer))
        {
            if (!known.Contains(number))
            {
                return $"it says {number}, which the facts don't";
            }
        }

        string words = $" {string.Join(' ', NameIndex.Words(facts))} {string.Join(' ', NameIndex.Words(question))} ";
        foreach (var (typed, couldBe) in names.NamesIn(answer, kind => isChat && kind == KnowledgeKinds.Species))
        {
            if (isChat && (typed is "poke ball" or "pokeball" or "poke balls" or "pokeballs"
                || (s_alsoWords.Contains(typed) && couldBe.All(names.IsTrainer))))
            {
                continue;
            }

            if (!words.Contains($" {typed} ", StringComparison.Ordinal)
                && !couldBe.Any(name => words.Contains($" {string.Join(' ', NameIndex.Words(name))} ", StringComparison.Ordinal)))
            {
                return $"it says {couldBe[0]}, which the facts don't";
            }
        }

        string told = $" {string.Join(' ', NameIndex.Words(rules))} ";
        string[] said = NameIndex.Words(answer);
        for (int at = 0; at + RuleWords <= said.Length; at++)
        {
            if (told.Contains($" {string.Join(' ', said[at..(at + RuleWords)])} ", StringComparison.Ordinal))
            {
                return "it repeats its rules";
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the answer reads as a yes or a no to <paramref name="species"/> being at one of <paramref name="places"/>: any
    /// that opens with No, one of a few words that opens with Yes, one that opens with Yes and names a place, and one that
    /// says no of the species and names a place, or "there".
    /// </summary>
    public static bool SaysWhether(string answer, string species, IEnumerable<string> places)
    {
        string opening = Opening().Match(answer).Groups["word"].Value;
        bool hasPlace = places.Append("there").Any(place => answer.Contains(place, StringComparison.OrdinalIgnoreCase));
        return opening switch
        {
            "No" => true,
            "Yes" when hasPlace || NameIndex.Words(answer).Length <= FewWords => true,
            _ => hasPlace && Negative().IsMatch(answer) && answer.Contains(species, StringComparison.OrdinalIgnoreCase),
        };
    }

    /// <summary>
    /// Whether the answer says that something isn't at one of <paramref name="places"/>: it opens with No, or, unless it opens
    /// with Yes, has a "not" in the sentence that names the place, Mauville City as Mauville too, or is one sentence with "not"
    /// and "there".
    /// </summary>
    public static bool SaysItIsnt(string answer, IReadOnlyCollection<string> places) => places.Count > 0 && Opening().Match(answer).Groups["word"].Value switch
    {
        "No" => true,
        "Yes" => false,
        _ => Sentence().Split(answer) is var sentences && sentences.Any(sentence => Not().IsMatch(sentence)
            && (places.Any(place => sentence.Contains(TownOrCity().Replace(place, ""), StringComparison.OrdinalIgnoreCase))
                || (sentences.Length == 1 && There().IsMatch(sentence)))),
    };

    /// <summary>
    /// The answer without the page numbers in it, and the first of them: the page it is from, or null when it names none of
    /// the <paramref name="most"/> there are.
    /// </summary>
    public static (string Answer, int? Page) WithoutPageNumbers(string answer, int most)
    {
        int? page = PageNumber().Matches(answer).Select(match => int.Parse(match.Groups["page"].Value, CultureInfo.InvariantCulture))
            .Where(number => number >= 1 && number <= most).Select(number => (int?)number).FirstOrDefault();
        return (PageNumber().Replace(answer, "").Trim(), page);
    }

    /// <summary>
    /// The answer without an opening Yes or No that its own sentence goes against ("Yes, Dragon moves have no effect on
    /// Fairy"): a small model picks the word first and reads the facts after.
    /// </summary>
    public static string WithoutWrongLead(string answer)
    {
        var lead = Lead().Match(answer);
        if (!lead.Success || lead.Groups["word"].Value == "No" == Negative().IsMatch(answer[lead.Length..]))
        {
            return answer;
        }

        return char.ToUpperInvariant(answer[lead.Length]) + answer[(lead.Length + 1)..];
    }

    /// <summary>The answer without a closing "because the facts say …": the player never sees any facts.</summary>
    public static string WithoutFacts(string answer) => Because().Replace(answer, ".");

    /// <summary>
    /// The answer without ", as stated on page 2" and without the sentences that are about the guide and not the game, or
    /// nothing when one of them says that the guide doesn't say.
    /// </summary>
    public static string WithoutGuide(string answer)
    {
        string plain = AsStated().Replace(answer, "").TrimStart();
        string[] sentences = Sentence().Split(plain.Length == 0 ? plain : char.ToUpperInvariant(plain[0]) + plain[1..]);
        string[] about = [.. sentences.Where(sentence => AboutGuide().IsMatch(sentence))];
        return about.Any(sentence => Negative().IsMatch(sentence)) ? "" : string.Join(' ', sentences.Except(about));
    }

    private static IEnumerable<string> Numbers(string text) =>
        Number().Matches(text.Replace("½", "0.5", StringComparison.Ordinal).Replace("¼", "0.25", StringComparison.Ordinal))
            .Select(match => match.Value.Replace(",", "", StringComparison.Ordinal));

    // A comma counts only as a thousands separator, so "20,40" is two numbers
    [GeneratedRegex(@"\d{1,3}(?:,\d{3})+(?!\d)|\d+(?:\.\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex(@",? (?:because|since|as) (?:the |these |those )?facts\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex Because();

    // After a word or a number, but not after "Mt." or "S.S.": those are a name's own full stops
    [GeneratedRegex(@"(?<=(?:\w{3}|\d)[.!?]) (?=[A-Z])")]
    private static partial Regex Sentence();

    [GeneratedRegex(" (?:Town|City)$")]
    private static partial Regex TownOrCity();

    [GeneratedRegex(@"\bthere\b", RegexOptions.IgnoreCase)]
    private static partial Regex There();

    // "According to the guide, …" at the start, and ", as stated on page 2" further on
    [GeneratedRegex(@"^(?:according to|as (?:stated|mentioned|listed|noted|described|shown) (?:on|in)) (?:the |this )?(?:guide|pages?)(?: \d+)?,? |,? (?:according to|(?:as|which is) (?:stated|mentioned|listed|noted|described|shown) (?:on|in)) (?:the |this )?(?:guide|pages?)\b(?: \d+)?",
        RegexOptions.IgnoreCase)]
    private static partial Regex AsStated();

    // The verb is something else: "Steven will guide you"
    [GeneratedRegex(@"\b(?:the|this|a|player|your) guide\b|\bpages?\b", RegexOptions.IgnoreCase)]
    private static partial Regex AboutGuide();

    [GeneratedRegex(@" ?\[(?:page )?(?<page>\d{1,2})\]", RegexOptions.IgnoreCase)]
    private static partial Regex PageNumber();

    [GeneratedRegex(@"^(?<word>Yes|No)\b")]
    private static partial Regex Opening();

    [GeneratedRegex(@"^(?<word>Yes|No)[,.] (?=\S)")]
    private static partial Regex Lead();

    [GeneratedRegex(@"\b(?:no|not|never|cannot)\b|n['’]t\b", RegexOptions.IgnoreCase)]
    private static partial Regex Not();

    [GeneratedRegex(@"\b(?:no|not|never|cannot|none|nothing|without|immune|resists?|neither|nor)\b|n['’]t\b", RegexOptions.IgnoreCase)]
    private static partial Regex Negative();
}
