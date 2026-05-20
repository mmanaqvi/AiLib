namespace AiLib;

/// <summary>Result of evaluating a single prompt against a new version.</summary>
public class EvalResult
{
    public string EntryId { get; set; } = "";
    public string Type { get; set; } = "";
    public string PromptSummary { get; set; } = "";
    public string OriginalVersion { get; set; } = "";
    public string NewVersion { get; set; } = "";
    public int OriginalScore { get; set; }
    public int NewScore { get; set; }
    public string NewResponse { get; set; } = "";
    public string Critique { get; set; } = "";
    public bool Improved { get; set; }
}

/// <summary>
/// Automated evaluation pipeline: replays past prompts against new prompt versions
/// and auto-scores with the self-reflector for quantitative A/B results.
/// </summary>
public class EvalPipeline
{
    private readonly IAiClient _client;
    private readonly IAiMemoryStore _memory;
    private readonly Action<string>? _onLog;

    public EvalPipeline(IAiClient client, IAiMemoryStore memory, Action<string>? onLog = null)
    {
        _client = client;
        _memory = memory;
        _onLog = onLog;
    }

    public async Task<List<EvalResult>> RunAsync(string type, string newPromptTemplate, int maxEntries = 10, CancellationToken ct = default)
    {
        var entries = _memory.GetGoodEntries(50)
            .Where(e => e.Type == type && !string.IsNullOrEmpty(e.Prompt))
            .Take(maxEntries)
            .ToList();

        var results = new List<EvalResult>();

        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            var newResponse = await _client.GenerateAsync(
                newPromptTemplate.Contains("{{") ? newPromptTemplate : entry.Prompt,
                type, entry.PromptSummary, entry.Tags, ct: ct);

            if (!newResponse.Ok) continue;

            var origScore = await ScoreAsync(entry.Prompt, entry.Response, ct);
            var newScore = await ScoreAsync(entry.Prompt, newResponse.Explanation, ct);

            results.Add(new EvalResult
            {
                EntryId = entry.Id,
                Type = entry.Type,
                PromptSummary = entry.PromptSummary,
                OriginalVersion = entry.PromptVersion,
                NewVersion = "eval",
                OriginalScore = origScore.score,
                NewScore = newScore.score,
                NewResponse = newResponse.Explanation,
                Critique = newScore.critique,
                Improved = newScore.score > origScore.score
            });

            _onLog?.Invoke($"[Eval] {entry.PromptSummary}: {origScore.score}→{newScore.score} ({(newScore.score > origScore.score ? "↑" : newScore.score < origScore.score ? "↓" : "=")})");
        }

        return results;
    }

    async Task<(int score, string critique)> ScoreAsync(string prompt, string answer, CancellationToken ct)
    {
        var scorePrompt = $"Rate 1-10 for accuracy and completeness.\nTASK: {(prompt.Length > 300 ? prompt[..300] : prompt)}\nANSWER: {(answer.Length > 500 ? answer[..500] : answer)}\nRespond: {{\"score\": N, \"critique\": \"...\"}}";
        var result = await _client.GenerateAsync(scorePrompt, "eval-score", "Score", ["eval"], ct: ct);
        if (!result.Ok) return (5, "Could not score");
        try
        {
            var text = result.Explanation.Trim();
            if (text.StartsWith("```")) text = text[(text.IndexOf('\n') + 1)..text.LastIndexOf("```")].Trim();
            var obj = Newtonsoft.Json.Linq.JObject.Parse(text);
            return (obj["score"]?.ToObject<int>() ?? 5, obj["critique"]?.ToString() ?? "");
        }
        catch { return (5, result.Explanation); }
    }
}
