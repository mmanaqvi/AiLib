using System.Net.Http.Headers;
using AiLib.Metrics.Providers;

namespace AiLib.Metrics;

/// <summary>Bridges <see cref="AiClient"/> to provider-specific parsers.</summary>
public sealed class AiLlmMetricsRecorder : IAiMetricsRecorder
{
    private readonly GroqMetricsParser _groq;
    private readonly OpenRouterMetricsParser _openRouter;
    private readonly GeminiMetricsParser _gemini;
    private readonly OpenAiCompatibleChatMetricsParser _openAiCompatible;

    public AiLlmMetricsRecorder(
        GroqMetricsParser groq,
        OpenRouterMetricsParser openRouter,
        GeminiMetricsParser gemini,
        OpenAiCompatibleChatMetricsParser openAiCompatible)
    {
        _groq = groq;
        _openRouter = openRouter;
        _gemini = gemini;
        _openAiCompatible = openAiCompatible;
    }

    public Task RecordGroqChatAsync(string responseBody, HttpResponseHeaders headers, string model, TimeSpan latency, CancellationToken ct = default)
    {
        _groq.ParseResponse(responseBody, headers, model, latency);
        return Task.CompletedTask;
    }

    public void RecordOpenRouterChat(string responseBody, string model, TimeSpan latency) =>
        _openRouter.ParseResponse(responseBody, model, latency, null);

    public void RecordGeminiGenerate(string responseBody, string model, TimeSpan latency) =>
        _gemini.ParseResponse(responseBody, model, latency);

    public void RecordOpenAiCompatibleChat(string responseBody, string model, TimeSpan latency, string providerKey) =>
        _openAiCompatible.ParseResponse(responseBody, model, latency, providerKey);
}
