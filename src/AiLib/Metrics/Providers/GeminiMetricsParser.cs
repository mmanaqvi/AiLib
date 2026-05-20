using System.Text.Json.Nodes;
using AiLib.Metrics.Models;

namespace AiLib.Metrics.Providers;

/// <summary>
/// Gemini free tier has no quota-check endpoint; we track tokens in-process and reset at UTC midnight.
/// </summary>
public sealed class GeminiMetricsParser
{
    private readonly LlmMetricsStore _store;
    private readonly int? _dailyTokenLimit;

    private long _dailyTokensUsed;
    private DateOnly _currentDay = DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly object _lock = new();

    public GeminiMetricsParser(LlmMetricsStore store, int? dailyTokenLimit = null)
    {
        _store = store;
        _dailyTokenLimit = dailyTokenLimit;
    }

    /// <summary>Current accumulated tokens today (UTC).</summary>
    public long DailyTokensUsed
    {
        get
        {
            EnsureDayRolled();
            return Interlocked.Read(ref _dailyTokensUsed);
        }
    }

    /// <summary>Parse a Gemini generateContent response body and record metrics.</summary>
    public void ParseResponse(string responseJson, string model, TimeSpan latency)
    {
        var doc = JsonNode.Parse(responseJson);
        var meta = doc?["usageMetadata"];

        var promptTokens = meta?["promptTokenCount"]?.GetValue<int>() ?? 0;
        var completionTokens = meta?["candidatesTokenCount"]?.GetValue<int>() ?? 0;
        var totalTokens = meta?["totalTokenCount"]?.GetValue<int>() ?? 0;

        EnsureDayRolled();
        Interlocked.Add(ref _dailyTokensUsed, totalTokens);

        var quota = new QuotaSnapshot
        {
            Provider = LlmProvider.Gemini,
            SnapshotAt = DateTimeOffset.UtcNow,
            DailyTokensUsed = Interlocked.Read(ref _dailyTokensUsed),
            DailyTokensLimit = _dailyTokenLimit
        };

        _store.Record(new ProviderCallMetrics
        {
            Provider = LlmProvider.Gemini,
            Model = model,
            Usage = new ResponseUsage(
                PromptTokens: promptTokens,
                CompletionTokens: completionTokens,
                TotalTokens: totalTokens,
                Timestamp: DateTimeOffset.UtcNow
            ),
            Quota = quota,
            Latency = latency
        });
    }

    private void EnsureDayRolled()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (today == _currentDay) return;

        lock (_lock)
        {
            if (today == _currentDay) return;
            _currentDay = today;
            Interlocked.Exchange(ref _dailyTokensUsed, 0);
        }
    }
}
