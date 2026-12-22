using ADMG101.ModApi;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>Which model the questions are worded for, in the order <c>mod.json</c> lists them.</summary>
internal enum PromptStyle
{
    Qwen,
    Bonsai,
}

/// <summary>What the server's owner set in the mod's settings file.</summary>
internal sealed record HelpSettings(Uri ModelAddress, PromptStyle Style, Uri? FilterAddress, TimeSpan BetweenQuestions,
    int QuestionsADay, int MostWaiting, int QuestionLength, TimeSpan AnswerWithin)
{
    public static HelpSettings Read(IModSettings settings) => new(
        Address(settings.GetString("model-address"), "Model address")
            ?? throw new InvalidOperationException("Trainer Companion's Model address is empty. Set it to where the model answers."),
        (PromptStyle)settings.GetEnum("prompt-style"),
        Address(settings.GetString("filter-address"), "Filter address"),
        TimeSpan.FromSeconds(settings.GetNumber("seconds-between")),
        (int)settings.GetNumber("questions-a-day"),
        (int)settings.GetNumber("players-waiting"),
        (int)settings.GetNumber("question-length"),
        TimeSpan.FromSeconds(settings.GetNumber("seconds-to-answer")));

    private static Uri? Address(string text, string name)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return Uri.TryCreate(text.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var address) && address.Scheme is "http" or "https"
            ? address
            : throw new InvalidOperationException($"Trainer Companion's {name} is \"{text}\", which isn't an address that starts with http.");
    }
}
