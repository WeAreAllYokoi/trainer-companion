namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>Everything a player reads that isn't an answer.</summary>
internal static class HelpTexts
{
    public const string Name = "Help";
    // Only a guide's general page says how rare shinies are
    public static string Opening(bool hasGeneralPage) =>
        $"Hi! Ask me about this game: where to find a Pokémon, what a move does{(hasGeneralPage ? ", how rare shinies are," : "")} or anything else. I can't see your team or bag.";
    public const string WhatItKnows =
        "I can tell you where a Pokémon is found, when it evolves, what a move or an item does, who a Gym Leader uses and how to get around.";
    public const string Working = "…";
    public const string Unknown = "I don't know that one yet. I've passed your question on to the server's owner.";
    public const string Busy = "Lots of trainers are asking right now. Try again in a minute.";
    public const string TooSoon = "Give me a few seconds before your next question.";
    public const string DayIsUp = "That's all your questions for today. Come back tomorrow!";
    public const string Refused = "I can't help with that one.";
    public const string Unavailable = "Help isn't available right now.";

    public static string TooLong(int most) => $"That's a long question. Try it in under {most} characters.";
}
