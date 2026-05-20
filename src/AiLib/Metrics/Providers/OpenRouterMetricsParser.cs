using System.Net.Http.Json;
using System.Text.Json.Nodes;
using AiLib.Metrics.Models;

namespace AiLib.Metrics.Providers;

/// <summary>
/// Uses an <see cref="HttpClient"/> configured for OpenRouter (BaseAddress https://openrouter.ai/ + auth).
/// Call <see cref="ParseResponse"/> after each chat completion; optionally call <see cref="FetchQuotaAsync"/> for credit balance.
/// </summary>
public sealed class OpenRouterMetricsParser
{
    private readonly HttpClient _http;
    private readonly LlmMetricsStore _store;

    public OpenRouterMetricsParser(HttpClient openRouterHttpClient, LlmMetricsStore store)
    {
        _http = openRouterHttpClient;
        _store = store;
    }

    /// <summary>Parse a chat-completion JSON body and record metrics.</summary>
    public void ParseResponse(string responseJson, string model, TimeSpan latency,
        QuotaSnapshot? currentQuota = null)
    {
        var doc = JsonNode.Parse(responseJson)
            ?? throw new ArgumentException("Invalid JSON", nameof(responseJson));

        var usage = doc["usage"];
        if (usage is null) return;

        _store.Record(new ProviderCallMetrics
        {
            Provider = LlmProvider.OpenRouter,
            Model = model,
            Usage = new ResponseUsage(
                PromptTokens: usage["prompt_tokens"]?.GetValue<int>() ?? 0,
                CompletionTokens: usage["completion_tokens"]?.GetValue<int>() ?? 0,
                TotalTokens: usage["total_tokens"]?.GetValue<int>() ?? 0,
                Timestamp: DateTimeOffset.UtcNow
            ),
            Quota = currentQuota,
            Latency = latency
        });
    }

    /// <summary>GET /api/v1/auth/key — stores snapshot via <see cref="LlmMetricsStore.SetLatestQuota"/>.</summary>
    public async Task<QuotaSnapshot?> FetchQuotaAsync(CancellationToken ct = default)
    {
        try
        {
            var json = await _http.GetFromJsonAsync<JsonNode>("/api/v1/auth/key", ct);
            var data = json?["data"];
            if (data is null) return null;

            var snapshot = new QuotaSnapshot
            {
                Provider = LlmProvider.OpenRouter,
                SnapshotAt = DateTimeOffset.UtcNow,
                CreditsUsed = data["usage"]?.GetValue<double>(),
                CreditsLimit = data["limit"]?.GetValue<double>(),
                CreditsRemaining = data["limit_remaining"]?.GetValue<double>()
            };

            _store.SetLatestQuota(LlmProvider.OpenRouter, snapshot);
            return snapshot;
        }
        catch
        {
            return null;
        }
    }
}
