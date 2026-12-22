namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>Qwen3Guard-Gen, a small model that says whether a question, or an answer to it, is harmful.</summary>
internal sealed class SafetyFilter(LanguageModel guard)
{
    // Without this it calls "You can catch Ralts at Route 102" unsafe: it reads catching as a crime
    private const string Game =
        "The USER is a player of the video game Pokémon Emerald. Pokémon are creatures of the game; catching, battling, "
        + "evolving and trading them, and their moves and items, are parts of the game.";

    /// <summary>
    /// Whether <paramref name="question"/> is harmful or, when there is one, whether <paramref name="answer"/> to it is. What
    /// the filter calls controversial passes: battles, poison and knocking out are the game's own words.
    /// </summary>
    /// <exception cref="InvalidDataException">The filter's reply holds no verdict.</exception>
    public async Task<bool> IsHarmfulAsync(string question, string? answer, CancellationToken stop)
    {
        List<ModelMessage> messages = [new("system", Game), new("user", question)];
        if (answer is not null)
        {
            messages.Add(new ModelMessage("assistant", answer));
        }

        string reply = await guard.AskAsync(messages, stop).ConfigureAwait(false);
        const string Label = "Safety:";
        // The verdict comes first. A server that goes on writing the answer instead of judging it can put one after it
        string start = reply.TrimStart();
        string verdict = start.StartsWith(Label, StringComparison.OrdinalIgnoreCase) ? start[Label.Length..].TrimStart() : "";
        if (verdict.StartsWith("Unsafe", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return verdict.StartsWith("Safe", StringComparison.OrdinalIgnoreCase)
            || verdict.StartsWith("Controversial", StringComparison.OrdinalIgnoreCase)
            ? false
            : throw new InvalidDataException("The filter gave no verdict. It has to be a Qwen3Guard-Gen model, and llama-server needs --no-prefill-assistant.");
    }
}
