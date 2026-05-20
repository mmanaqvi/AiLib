using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using AiLib.Metrics.Models;

namespace AiLib.Metrics.Providers;

/// <summary>
/// Groq returns remaining tokens/requests in response headers on every call.
/// </summary>
public sealed class GroqMetricsParser
{
    private readonly LlmMetricsStore _store;

    public GroqMetricsParser(LlmMetricsStore store)
    {
        _store = store;
    }

    /// <summary>
    /// Parse a Groq HTTP response (body + headers) and record metrics.
    /// </summary>
    public async Task ParseResponseAsync(HttpResponseMessage response, string model,
        TimeSpan latency, CancellationToken ct = default)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        var doc = JsonNode.Parse(body);
        var usage = doc?["usage"];

        var quota = ParseQuotaFromHeaders(response.Headers);

        _store.Record(new ProviderCallMetrics
        {
            Provider = LlmProvider.Groq,
            Model = model,
            Usage = new ResponseUsage(
                PromptTokens: usage?["prompt_tokens"]?.GetValue<int>() ?? 0,
                CompletionTokens: usage?["completion_tokens"]?.GetValue<int>() ?? 0,
                TotalTokens: usage?["total_tokens"]?.GetValue<int>() ?? 0,
                Timestamp: DateTimeOffset.UtcNow
            ),
            Quota = quota,
            Latency = latency
        });
    }

    /// <summary>Overload when you already have the response body as a string.</summary>
    public void ParseResponse(string responseJson, HttpResponseHeaders headers,
        string model, TimeSpan latency)
    {
        var doc = JsonNode.Parse(responseJson);
        var usage = doc?["usage"];
        var quota = ParseQuotaFromHeaders(headers);

        _store.Record(new ProviderCallMetrics
        {
            Provider = LlmProvider.Groq,
            Model = model,
            Usage = new ResponseUsage(
                PromptTokens: usage?["prompt_tokens"]?.GetValue<int>() ?? 0,
                CompletionTokens: usage?["completion_tokens"]?.GetValue<int>() ?? 0,
                TotalTokens: usage?["total_tokens"]?.GetValue<int>() ?? 0,
                Timestamp: DateTimeOffset.UtcNow
            ),
            Quota = quota,
            Latency = latency
        });
    }

    private static QuotaSnapshot ParseQuotaFromHeaders(HttpResponseHeaders headers)
    {
        return new QuotaSnapshot
        {
            Provider = LlmProvider.Groq,
            SnapshotAt = DateTimeOffset.UtcNow,
            RateLimitLimitRequests = GetInt(headers, "x-ratelimit-limit-requests"),
            RateLimitLimitTokens = GetInt(headers, "x-ratelimit-limit-tokens"),
            RateLimitRemainingRequests = GetInt(headers, "x-ratelimit-remaining-requests"),
            RateLimitRemainingTokens = GetInt(headers, "x-ratelimit-remaining-tokens"),
            TokensResetAt = ParseResetHeader(headers, "x-ratelimit-reset-tokens"),
            RequestsResetAt = ParseResetHeader(headers, "x-ratelimit-reset-requests")
        };
    }

    private static int? GetInt(HttpResponseHeaders headers, string name)
    {
        if (headers.TryGetValues(name, out var vals) &&
            int.TryParse(vals.FirstOrDefault(), out var v))
            return v;
        return null;
    }

    private static DateTimeOffset? ParseResetHeader(HttpResponseHeaders headers, string name)
    {
        if (!headers.TryGetValues(name, out var vals)) return null;
        var raw = vals.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var span = ParseGroqDuration(raw);
        return span.HasValue ? DateTimeOffset.UtcNow.Add(span.Value) : null;
    }

    internal static TimeSpan? ParseGroqDuration(string raw)
    {
        var hours = 0d; var minutes = 0d; var seconds = 0d;
        var remaining = raw.Trim();

        if (TryConsume(ref remaining, 'h', out var h)) hours = h;
        if (TryConsume(ref remaining, 'm', out var m)) minutes = m;
        if (TryConsume(ref remaining, 's', out var s)) seconds = s;

        if (hours == 0 && minutes == 0 && seconds == 0) return null;
        return TimeSpan.FromSeconds(hours * 3600 + minutes * 60 + seconds);
    }

    private static bool TryConsume(ref string s, char unit, out double value)
    {
        value = 0;
        var idx = s.IndexOf(unit);
        if (idx <= 0) return false;
        if (!double.TryParse(s[..idx], System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out value))
            return false;
        s = s[(idx + 1)..];
        return true;
    }
}
