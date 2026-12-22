namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>Everything a player reads that isn't an answer.</summary>
internal static class HelpTexts
{
    public const string Name = "Help";
    public const string Opening = "Hi! Ask me anything about the game, your Pokémon or this server.";
    public const string Working = "…";
    public const string Unknown = "I don't know that one yet. I've passed your question on to the server's owner.";
    public const string Busy = "Lots of trainers are asking right now. Try again in a minute.";
    public const string TooSoon = "Give me a few seconds before your next question.";
    public const string DayIsUp = "That's all your questions for today. Come back tomorrow!";
    public const string Refused = "I can't help with that one.";
    public const string Unavailable = "Help isn't available right now.";

    public static string TooLong(int most) => $"That's a long question. Try it in under {most} characters.";
}
