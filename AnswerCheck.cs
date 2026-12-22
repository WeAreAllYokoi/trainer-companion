using System.Text.RegularExpressions;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>
/// Finds what an answer says that it can't have from the facts: a model that guesses gives a number or a name. Numbers count
/// in digits and names with a capital, as models write them.
/// </summary>
internal static partial class AnswerCheck
{
    // This many of the rules' words in a row are the rules, not an answer
    private const int RuleWords = 7;

    // "Yes, it is." and no more
    private const int FewWords = 4;

    /// <summary>What is wrong with <paramref name="answer"/>, for the owner, or null when nothing is.</summary>
    public static string? Problem(string answer, string facts, string question, string rules, NameIndex names)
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
        foreach (var (typed, couldBe) in names.NamesIn(answer))
        {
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

    private static IEnumerable<string> Numbers(string text) =>
        Number().Matches(text.Replace("½", "0.5", StringComparison.Ordinal).Replace("¼", "0.25", StringComparison.Ordinal))
            .Select(match => match.Value.Replace(",", "", StringComparison.Ordinal));

    // A comma counts only as a thousands separator, so "20,40" is two numbers
    [GeneratedRegex(@"\d{1,3}(?:,\d{3})+(?!\d)|\d+(?:\.\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex(@",? (?:because|since|as) (?:the |these |those )?facts\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex Because();

    [GeneratedRegex(@"^(?<word>Yes|No)\b")]
    private static partial Regex Opening();

    [GeneratedRegex(@"^(?<word>Yes|No)[,.] (?=\S)")]
    private static partial Regex Lead();

    [GeneratedRegex(@"\b(?:no|not|never|cannot|none|nothing|without|immune|resists?|neither|nor)\b|n['’]t\b", RegexOptions.IgnoreCase)]
    private static partial Regex Negative();
}
