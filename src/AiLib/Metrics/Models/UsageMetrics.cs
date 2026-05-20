namespace AiLib.Metrics.Models;

public enum LlmProvider
{
    OpenRouter,
    Gemini,
    Groq,
    /// <summary>OpenAI, Cerebras, Azure, and other chat-completions APIs that return a standard <c>usage</c> object.</summary>
    OpenAiCompatible
}

/// <summary>
/// Token-level usage captured from a single API response.
/// </summary>
public record ResponseUsage(
    int PromptTokens,
    int CompletionTokens,
    int TotalTokens,
    DateTimeOffset Timestamp
);

/// <summary>
/// Rate-limit / quota state snapshotted after each call.
/// Null values mean the provider didn't return that field.
/// </summary>
public record QuotaSnapshot
{
    public LlmProvider Provider { get; init; }
    public DateTimeOffset SnapshotAt { get; init; }

    // ── OpenRouter ────────────────────────────────────────────────
    /// <summary>Credits consumed (OpenRouter free-tier dollars × 1000).</summary>
    public double? CreditsUsed { get; init; }
    /// <summary>Total credit limit on the key.</summary>
    public double? CreditsLimit { get; init; }
    /// <summary>Credits still available (CreditsLimit - CreditsUsed).</summary>
    public double? CreditsRemaining { get; init; }

    // ── Groq (response headers) ───────────────────────────────────
    public int? RateLimitRemainingRequests { get; init; }
    public int? RateLimitRemainingTokens { get; init; }
    public int? RateLimitLimitRequests { get; init; }
    public int? RateLimitLimitTokens { get; init; }
    /// <summary>When the token bucket resets (parsed from Groq header, e.g. "1m30s").</summary>
    public DateTimeOffset? TokensResetAt { get; init; }
    public DateTimeOffset? RequestsResetAt { get; init; }

    // ── Gemini (derived from accumulated response usage) ──────────
    /// <summary>Tokens used today across all Gemini calls (tracked in-process).</summary>
    public long? DailyTokensUsed { get; init; }
    /// <summary>Known daily free-tier limit. Null if not configured.</summary>
    public int? DailyTokensLimit { get; init; }
}

/// <summary>
/// Everything collected from one provider call — usage + quota snapshot.
/// </summary>
public record ProviderCallMetrics
{
    public required LlmProvider Provider { get; init; }
    public required string Model { get; init; }
    public required ResponseUsage Usage { get; init; }
    /// <summary>Quota state as of this call. May be null if provider gave nothing.</summary>
    public QuotaSnapshot? Quota { get; init; }
    /// <summary>Wall-clock time the HTTP call took.</summary>
    public TimeSpan Latency { get; init; }
}

/// <summary>
/// Rolled-up view per provider — what you expose to a dashboard.
/// </summary>
public record ProviderSummary
{
    public required LlmProvider Provider { get; init; }
    public int TotalCalls { get; init; }
    public long TotalPromptTokens { get; init; }
    public long TotalCompletionTokens { get; init; }
    public long TotalTokens { get; init; }
    public TimeSpan AverageLatency { get; init; }
    public DateTimeOffset? LastCallAt { get; init; }
    /// <summary>Most recent quota snapshot for this provider.</summary>
    public QuotaSnapshot? LatestQuota { get; init; }
}
