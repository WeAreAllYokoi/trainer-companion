using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>One message to a model: who says it (<c>system</c>, <c>user</c> or <c>assistant</c>) and what.</summary>
internal sealed record ModelMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);

/// <summary>A model behind llama-server's chat API. It is asked for its likeliest words, so one question has one answer.</summary>
internal sealed class LanguageModel(Uri address)
{
    private const int MostTokens = 200;

    // No proxy: the address is the owner's own machine. The caller's token ends a request that takes too long
    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        BaseAddress = address,
        Timeout = Timeout.InfiniteTimeSpan,
        MaxResponseContentBufferSize = 1 << 20,
    };

    /// <summary>What the model says next. A reply cut off for its length ends at its last whole item, with "…".</summary>
    /// <exception cref="HttpRequestException">The model can't be reached, or refused the request.</exception>
    /// <exception cref="InvalidDataException">The reply isn't one this API gives.</exception>
    public async Task<string> AskAsync(IReadOnlyList<ModelMessage> messages, CancellationToken stop)
    {
        using var response = await _http.PostAsJsonAsync("v1/chat/completions", new
        {
            messages,
            temperature = 0,
            max_tokens = MostTokens,
            chat_template_kwargs = new { enable_thinking = false },
        }, stop).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        try
        {
            using var reply = JsonDocument.Parse(await response.Content.ReadAsStringAsync(stop).ConfigureAwait(false));
            var choice = reply.RootElement.GetProperty("choices")[0];
            string text = choice.GetProperty("message").GetProperty("content").GetString() ?? "";
            return choice.TryGetProperty("finish_reason", out var reason) && reason.ValueEquals("length") ? CutBack(text) : text;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new InvalidDataException($"{address} didn't answer as a chat model does.", error);
        }
    }

    // The last item of a list, or the last word, may be only half there: "level 3" of "level 36"
    private static string CutBack(string text)
    {
        int end = text.LastIndexOf(", ", StringComparison.Ordinal);
        end = end > 0 ? end : text.TrimEnd().LastIndexOf(' ');
        return end > 0 ? text[..end] + "…" : "";
    }
}
