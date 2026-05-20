using System.Text.Json.Nodes;
using AiLib.Metrics.Models;

namespace AiLib.Metrics.Providers;

/// <summary>
/// Records usage from OpenAI-shaped chat completion JSON (OpenAI, Cerebras, Azure, etc.).
/// </summary>
public sealed class OpenAiCompatibleChatMetricsParser
{
    private readonly LlmMetricsStore _store;

    public OpenAiCompatibleChatMetricsParser(LlmMetricsStore store) => _store = store;

    /// <param name="providerKey">e.g. openai, cerebras, azure — prefixed into <see cref="ProviderCallMetrics.Model"/> for dashboards.</param>
    public void ParseResponse(string responseJson, string model, TimeSpan latency, string providerKey)
    {
        var doc = JsonNode.Parse(responseJson);
        var usage = doc?["usage"];
        if (usage is null) return;

        var label = string.IsNullOrWhiteSpace(providerKey) ? model : $"{providerKey.Trim().ToLowerInvariant()}:{model}";

        _store.Record(new ProviderCallMetrics
        {
            Provider = LlmProvider.OpenAiCompatible,
            Model = label,
            Usage = new ResponseUsage(
                PromptTokens: usage["prompt_tokens"]?.GetValue<int>() ?? 0,
                CompletionTokens: usage["completion_tokens"]?.GetValue<int>() ?? 0,
                TotalTokens: usage["total_tokens"]?.GetValue<int>() ?? 0,
                Timestamp: DateTimeOffset.UtcNow
            ),
            Quota = null,
            Latency = latency
        });
    }
}
