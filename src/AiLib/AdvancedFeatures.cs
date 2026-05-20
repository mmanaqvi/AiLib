using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.Concurrent;
using System.Text;

namespace AiLib;

// ═══════════════════════════════════════════════════════════════════
// 11. MULTI-MODAL SUPPORT
// ═══════════════════════════════════════════════════════════════════

/// <summary>An image attachment for multi-modal LLM calls.</summary>
public class ImageInput
{
    /// <summary>Base64-encoded image data.</summary>
    public string Base64Data { get; set; } = "";
    /// <summary>MIME type (e.g., "image/png", "image/jpeg").</summary>
    public string MimeType { get; set; } = "image/png";
}

/// <summary>
/// Multi-modal generation: send images alongside text to vision-capable models.
/// Supports Gemini and OpenAI-compatible (GPT-4o) providers.
/// </summary>
public class MultiModalClient
{
    private readonly HttpClient _http;
    private readonly AiConfig _config;
    private readonly Action<string>? _onLog;

    public MultiModalClient(AiConfig config, HttpClient? http = null, Action<string>? onLog = null)
    {
        _config = config;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds) };
        _onLog = onLog;
    }

    /// <summary>Generate a response from text + image(s).</summary>
    public async Task<string?> GenerateWithImageAsync(string prompt, List<ImageInput> images, CancellationToken ct = default)
    {
        return _config.Provider.ToLowerInvariant() switch
        {
            "gemini" => await CallGeminiVision(prompt, images, ct),
            _ => await CallOpenAiVision(prompt, images, ct)
        };
    }

    async Task<string?> CallGeminiVision(string prompt, List<ImageInput> images, CancellationToken ct)
    {
        var parts = new List<object>();
        parts.Add(new { text = prompt });
        foreach (var img in images)
            parts.Add(new { inline_data = new { mime_type = img.MimeType, data = img.Base64Data } });

        var req = new { contents = new[] { new { role = "user", parts } } };
        var json = JsonConvert.SerializeObject(req);
        var url = _config.BaseUrl + (_config.BaseUrl.Contains("?") ? "&" : "?") + "key=" + _config.ApiKey;
        var response = await _http.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) { _onLog?.Invoke($"Gemini vision error: {body}"); return null; }
        return JObject.Parse(body)["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.ToString()?.Trim();
    }

    async Task<string?> CallOpenAiVision(string prompt, List<ImageInput> images, CancellationToken ct)
    {
        var content = new List<object>();
        content.Add(new { type = "text", text = prompt });
        foreach (var img in images)
            content.Add(new { type = "image_url", image_url = new { url = $"data:{img.MimeType};base64,{img.Base64Data}" } });

        var messages = new[] { new { role = "user", content } };
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model,
            ["messages"] = messages,
            ["max_tokens"] = _config.MaxTokens
        };
        var json = JsonConvert.SerializeObject(req);
        var httpReq = new HttpRequestMessage(HttpMethod.Post, _config.BaseUrl)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrEmpty(_config.ApiKey))
            httpReq.Headers.Add("Authorization", $"Bearer {_config.ApiKey}");

        var response = await _http.SendAsync(httpReq, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) { _onLog?.Invoke($"OpenAI vision error: {body}"); return null; }
        return JObject.Parse(body)["choices"]?[0]?["message"]?["content"]?.ToString()?.Trim();
    }
}

// ═══════════════════════════════════════════════════════════════════
// 12. RETRIEVAL EVALUATION METRICS
// ═══════════════════════════════════════════════════════════════════

/// <summary>Tracks which retrieved entries were actually useful in the final response.</summary>
public class RetrievalMetric
{
    public string QueryType { get; set; } = "";
    public string QuerySummary { get; set; } = "";
    public List<string> RetrievedIds { get; set; } = [];
    public List<string> UsedIds { get; set; } = [];
    public double Precision { get; set; } // used / retrieved
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Tracks retrieval quality: which retrieved entries actually influenced the response.
/// Use this to tune similarity thresholds and RRF weights.
/// </summary>
public class RetrievalEvaluator
{
    private readonly List<RetrievalMetric> _metrics = [];
    private readonly object _lock = new();
    private const int MaxHistory = 200;

    /// <summary>Record a retrieval event with the entries that were retrieved and which were referenced.</summary>
    public void Record(string queryType, string querySummary, List<AiMemoryEntry> retrieved, string response)
    {
        var retrievedIds = retrieved.Select(e => e.Id).ToList();
        var usedIds = new List<string>();

        // Heuristic: check if the response contains keywords from retrieved entries
        foreach (var entry in retrieved)
        {
            var keywords = entry.PromptSummary.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length > 3).Take(3).ToList();
            if (keywords.Count > 0 && keywords.Any(kw => response.Contains(kw, StringComparison.OrdinalIgnoreCase)))
                usedIds.Add(entry.Id);
        }

        var precision = retrievedIds.Count > 0 ? (double)usedIds.Count / retrievedIds.Count : 0;

        lock (_lock)
        {
            _metrics.Add(new RetrievalMetric
            {
                QueryType = queryType,
                QuerySummary = querySummary,
                RetrievedIds = retrievedIds,
                UsedIds = usedIds,
                Precision = precision
            });
            if (_metrics.Count > MaxHistory)
                _metrics.RemoveRange(0, _metrics.Count - MaxHistory);
        }
    }

    /// <summary>Get aggregate retrieval stats.</summary>
    public object GetStats()
    {
        lock (_lock)
        {
            if (_metrics.Count == 0) return new { totalQueries = 0, avgPrecision = 0.0 };

            var byType = _metrics.GroupBy(m => m.QueryType).Select(g => new
            {
                type = g.Key,
                queries = g.Count(),
                avgPrecision = Math.Round(g.Average(m => m.Precision), 3),
                avgRetrieved = Math.Round(g.Average(m => m.RetrievedIds.Count), 1),
                avgUsed = Math.Round(g.Average(m => m.UsedIds.Count), 1)
            }).ToList();

            return new
            {
                totalQueries = _metrics.Count,
                avgPrecision = Math.Round(_metrics.Average(m => m.Precision), 3),
                byType
            };
        }
    }
}

// ═══════════════════════════════════════════════════════════════════
// 14. PROMPT COMPRESSION
// ═══════════════════════════════════════════════════════════════════

/// <summary>
/// Compresses long prompts by summarizing context before sending to the LLM.
/// Useful when context exceeds token limits — cheaper than truncating blindly.
/// </summary>
public class PromptCompressor
{
    private readonly IAiClient _client;
    private readonly int _compressionThreshold;
    private readonly Action<string>? _onLog;

    /// <param name="compressionThreshold">Char count above which compression kicks in.</param>
    public PromptCompressor(IAiClient client, int compressionThreshold = 4000, Action<string>? onLog = null)
    {
        _client = client;
        _compressionThreshold = compressionThreshold;
        _onLog = onLog;
    }

    /// <summary>Compress a prompt if it exceeds the threshold. Returns the (possibly compressed) prompt.</summary>
    public async Task<string> CompressIfNeededAsync(string prompt, int targetMaxChars = 2000, CancellationToken ct = default)
    {
        if (prompt.Length <= _compressionThreshold)
            return prompt;

        _onLog?.Invoke($"[Compress] Prompt is {prompt.Length} chars, compressing to ~{targetMaxChars}...");

        // Split into: instruction part (keep) + context part (compress)
        var (instruction, context) = SplitPrompt(prompt);

        if (string.IsNullOrEmpty(context) || context.Length < _compressionThreshold / 2)
            return prompt; // Not enough context to compress

        var compressionPrompt = $"Summarize this context into a concise version (max {targetMaxChars / 2} chars). " +
                                $"Keep all key facts, data values, and field names. Remove redundancy.\n\n{context}";

        var result = await _client.GenerateAsync(compressionPrompt, "compress", "Prompt compression", ["compress", "meta"], ct: ct);

        if (result.Ok && !string.IsNullOrEmpty(result.Explanation))
        {
            var compressed = instruction + "\n\nCOMPRESSED CONTEXT:\n" + result.Explanation;
            _onLog?.Invoke($"[Compress] {prompt.Length} → {compressed.Length} chars ({100 - compressed.Length * 100 / prompt.Length}% reduction)");
            return compressed;
        }

        // Fallback: hard truncate
        return prompt.Length > targetMaxChars ? prompt[..targetMaxChars] + "\n...(truncated)" : prompt;
    }

    /// <summary>Split a prompt into instruction (task description) and context (data).</summary>
    static (string instruction, string context) SplitPrompt(string prompt)
    {
        // Heuristic: look for common separators between task and data
        var separators = new[] { "\nERROR:\n", "\nCHANGES", "\nSAMPLE RECORDS", "\nNEED EXPLANATION:", "\nDATA:\n", "\n---\n" };
        foreach (var sep in separators)
        {
            var idx = prompt.IndexOf(sep, StringComparison.OrdinalIgnoreCase);
            if (idx > 0 && idx < prompt.Length / 2)
                return (prompt[..idx], prompt[idx..]);
        }

        // Fallback: first 30% is instruction, rest is context
        var splitPoint = prompt.Length * 3 / 10;
        var newlineAfter = prompt.IndexOf('\n', splitPoint);
        if (newlineAfter > 0)
            return (prompt[..newlineAfter], prompt[newlineAfter..]);

        return (prompt, "");
    }
}

// ═══════════════════════════════════════════════════════════════════
// 15. FINE-TUNING DATA EXPORT
// ═══════════════════════════════════════════════════════════════════

/// <summary>A single training example in OpenAI fine-tuning format.</summary>
public class FineTuneExample
{
    [JsonProperty("messages")]
    public List<FineTuneMessage> Messages { get; set; } = [];
}

public class FineTuneMessage
{
    [JsonProperty("role")]
    public string Role { get; set; } = "";
    [JsonProperty("content")]
    public string Content { get; set; } = "";
}

/// <summary>
/// Exports curated/rated memory entries as JSONL for fine-tuning.
/// Supports OpenAI chat format and Alpaca instruction format.
/// </summary>
public class FineTuneExporter
{
    private readonly IAiMemoryStore _memory;

    public FineTuneExporter(IAiMemoryStore memory)
    {
        _memory = memory;
    }

    /// <summary>Export as OpenAI chat fine-tuning JSONL (one JSON object per line).</summary>
    public string ExportOpenAiJsonl(string? systemPrompt = null, int minRating = 1, bool curatedOnly = false)
    {
        var entries = GetExportEntries(minRating, curatedOnly);
        var sb = new StringBuilder();

        foreach (var entry in entries)
        {
            var example = new FineTuneExample();
            if (!string.IsNullOrEmpty(systemPrompt))
                example.Messages.Add(new FineTuneMessage { Role = "system", Content = systemPrompt });
            example.Messages.Add(new FineTuneMessage { Role = "user", Content = entry.Prompt });
            example.Messages.Add(new FineTuneMessage { Role = "assistant", Content = entry.Response });

            sb.AppendLine(JsonConvert.SerializeObject(example, Formatting.None));
        }

        return sb.ToString();
    }

    /// <summary>Export as Alpaca instruction format JSONL (for local LoRA fine-tuning).</summary>
    public string ExportAlpacaJsonl(string? systemPrompt = null, int minRating = 1, bool curatedOnly = false)
    {
        var entries = GetExportEntries(minRating, curatedOnly);
        var sb = new StringBuilder();

        foreach (var entry in entries)
        {
            var example = new
            {
                instruction = !string.IsNullOrEmpty(systemPrompt) ? systemPrompt : $"You are an MCDS data assistant. Task type: {entry.Type}",
                input = entry.Prompt,
                output = entry.Response
            };
            sb.AppendLine(JsonConvert.SerializeObject(example, Formatting.None));
        }

        return sb.ToString();
    }

    /// <summary>Get export statistics.</summary>
    public object GetExportStats(int minRating = 1)
    {
        var all = GetExportEntries(minRating, false);
        var curated = GetExportEntries(minRating, true);

        var byType = all.GroupBy(e => e.Type).Select(g => new { type = g.Key, count = g.Count() }).ToList();

        return new
        {
            totalExportable = all.Count,
            curatedCount = curated.Count,
            byType,
            estimatedTokens = all.Sum(e => (e.Prompt.Length + e.Response.Length) / 4) // rough estimate
        };
    }

    List<AiMemoryEntry> GetExportEntries(int minRating, bool curatedOnly)
    {
        if (curatedOnly)
            return _memory.GetAllCurated().Where(e => e.Rating >= minRating && !string.IsNullOrEmpty(e.Prompt)).ToList();

        return _memory.GetGoodEntries(500)
            .Where(e => e.Rating >= minRating && !string.IsNullOrEmpty(e.Prompt) && !string.IsNullOrEmpty(e.Response))
            .ToList();
    }
}
