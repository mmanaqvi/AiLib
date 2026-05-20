namespace AiLib;

public class AiResponse
{
    public bool Ok { get; set; }
    public string Explanation { get; set; } = "";
    public string MemoryId { get; set; } = "";
    public string? Message { get; set; }
    public string? Details { get; set; }
    public bool Cached { get; set; }
}

public interface IAiClient
{
    Task<AiResponse> GenerateAsync(string prompt, string type, string summary, List<string> tags, string? cacheKey = null, CancellationToken ct = default, string? promptVersion = null);
    Task<AiCoTResponse> GenerateWithReasoningAsync(string prompt, string type, string summary, List<string> tags, string? cacheKey = null, CancellationToken ct = default, string? promptVersion = null);
    Task<AiStructuredResponse<T>> GenerateStructuredAsync<T>(string prompt, string type, string summary, List<string> tags, JsonResponseSchema schema, string? cacheKey = null, CancellationToken ct = default, string? promptVersion = null) where T : class;
    Task<AiCoTStructuredResponse<T>> GenerateStructuredWithReasoningAsync<T>(string prompt, string type, string summary, List<string> tags, JsonResponseSchema schema, string? cacheKey = null, CancellationToken ct = default, string? promptVersion = null) where T : class;
    IAsyncEnumerable<string> StreamAsync(string prompt, string type, string summary, List<string> tags, string? cacheKey = null, CancellationToken ct = default);
    Task WarmUpAsync(CancellationToken ct = default);
    void RateResponse(string memoryId, int rating);
}

/// <summary>
/// Simplified extension methods for common use cases where you don't need
/// full memory/tagging semantics. Just ask a question, get an answer.
/// </summary>
public static class AiClientExtensions
{
    /// <summary>Simple prompt → response. No memory tracking.</summary>
    public static async Task<string?> AskAsync(this IAiClient client, string prompt, CancellationToken ct = default)
    {
        var result = await client.GenerateAsync(prompt, "ask", prompt.Length > 60 ? prompt[..60] : prompt, [], ct: ct);
        return result.Ok ? result.Explanation : null;
    }

    /// <summary>Simple prompt → response with error info.</summary>
    public static Task<AiResponse> AskFullAsync(this IAiClient client, string prompt, CancellationToken ct = default)
        => client.GenerateAsync(prompt, "ask", prompt.Length > 60 ? prompt[..60] : prompt, [], ct: ct);

    /// <summary>Ask with chain-of-thought reasoning.</summary>
    public static Task<AiCoTResponse> AskWithReasoningAsync(this IAiClient client, string prompt, CancellationToken ct = default)
        => client.GenerateWithReasoningAsync(prompt, "ask", prompt.Length > 60 ? prompt[..60] : prompt, [], ct: ct);

    /// <summary>Ask and parse response into a typed object.</summary>
    public static Task<AiStructuredResponse<T>> AskStructuredAsync<T>(this IAiClient client, string prompt, JsonResponseSchema schema, CancellationToken ct = default) where T : class
        => client.GenerateStructuredAsync<T>(prompt, "ask", prompt.Length > 60 ? prompt[..60] : prompt, [], schema, ct: ct);

    /// <summary>Stream a response token by token.</summary>
    public static IAsyncEnumerable<string> AskStreamAsync(this IAiClient client, string prompt, CancellationToken ct = default)
        => client.StreamAsync(prompt, "ask", prompt.Length > 60 ? prompt[..60] : prompt, [], ct: ct);

    /// <summary>Get a client with RAG disabled (raw LLM calls only, no memory retrieval).</summary>
    public static AiClient WithoutRag(this AiClient client)
    {
        client.UseRag = false;
        return client;
    }
}
