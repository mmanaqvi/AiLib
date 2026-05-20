using System.Collections.Concurrent;
using AiLib.Metrics.Models;

namespace AiLib.Metrics;

/// <summary>
/// Thread-safe store for all LLM call metrics.
/// Register as a singleton in DI.
/// </summary>
public sealed class LlmMetricsStore
{
    private readonly ConcurrentQueue<ProviderCallMetrics> _history = new();
    private readonly ConcurrentDictionary<LlmProvider, QuotaSnapshot> _latestQuota = new();
    private readonly int _maxHistorySize;

    public LlmMetricsStore(int maxHistorySize = 1000)
    {
        _maxHistorySize = maxHistorySize;
    }

    /// <summary>Called by each provider parser after every API response.</summary>
    public void Record(ProviderCallMetrics metrics)
    {
        _history.Enqueue(metrics);

        while (_history.Count > _maxHistorySize)
            _history.TryDequeue(out _);

        if (metrics.Quota is not null)
            _latestQuota[metrics.Provider] = metrics.Quota;
    }

    /// <summary>Updates the latest quota snapshot without requiring a full chat completion (e.g. OpenRouter /auth/key).</summary>
    public void SetLatestQuota(LlmProvider provider, QuotaSnapshot snapshot) =>
        _latestQuota[provider] = snapshot;

    /// <summary>Full call history (snapshot, newest-last).</summary>
    public IReadOnlyList<ProviderCallMetrics> History =>
        _history.ToArray();

    /// <summary>Most recent quota snapshot per provider.</summary>
    public IReadOnlyDictionary<LlmProvider, QuotaSnapshot> LatestQuotas =>
        _latestQuota;

    /// <summary>Rolled-up summary per provider — ready to serialise to JSON for a dashboard.</summary>
    public IReadOnlyList<ProviderSummary> GetSummaries()
    {
        var groups = _history
            .GroupBy(m => m.Provider)
            .Select(g =>
            {
                var calls = g.ToList();
                long sumLatencyTicks = calls.Sum(c => c.Latency.Ticks);

                return new ProviderSummary
                {
                    Provider = g.Key,
                    TotalCalls = calls.Count,
                    TotalPromptTokens = calls.Sum(c => (long)c.Usage.PromptTokens),
                    TotalCompletionTokens = calls.Sum(c => (long)c.Usage.CompletionTokens),
                    TotalTokens = calls.Sum(c => (long)c.Usage.TotalTokens),
                    AverageLatency = calls.Count > 0
                        ? TimeSpan.FromTicks(sumLatencyTicks / calls.Count)
                        : TimeSpan.Zero,
                    LastCallAt = calls.Max(c => (DateTimeOffset?)c.Usage.Timestamp),
                    LatestQuota = _latestQuota.GetValueOrDefault(g.Key)
                };
            })
            .ToList();

        return groups;
    }

    /// <summary>Summary for a single provider (null if no calls yet).</summary>
    public ProviderSummary? GetSummary(LlmProvider provider) =>
        GetSummaries().FirstOrDefault(s => s.Provider == provider);

    public void Clear()
    {
        while (_history.TryDequeue(out _)) { }
        _latestQuota.Clear();
    }
}
