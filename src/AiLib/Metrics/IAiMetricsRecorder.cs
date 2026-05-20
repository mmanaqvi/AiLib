using System.Net.Http.Headers;

namespace AiLib.Metrics;

/// <summary>Optional hook from <see cref="AiClient"/> after each non-streaming LLM HTTP call.</summary>
public interface IAiMetricsRecorder
{
    Task RecordGroqChatAsync(string responseBody, HttpResponseHeaders headers, string model, TimeSpan latency, CancellationToken ct = default);
    void RecordOpenRouterChat(string responseBody, string model, TimeSpan latency);
    void RecordGeminiGenerate(string responseBody, string model, TimeSpan latency);
    void RecordOpenAiCompatibleChat(string responseBody, string model, TimeSpan latency, string providerKey);
}
