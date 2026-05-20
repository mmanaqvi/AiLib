using System.Collections.Concurrent;

namespace AiLib;

/// <summary>Per-provider pricing (cost per 1M tokens).</summary>
public class ProviderPricing
{
    public double InputPer1M { get; set; }
    public double OutputPer1M { get; set; }
}

/// <summary>Accumulated cost for a provider.</summary>
public class ProviderCost
{
    public string Provider { get; set; } = "";
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public double EstimatedCostUsd { get; set; }
    public int Calls { get; set; }
}

/// <summary>
/// Tracks estimated costs per provider based on token usage and known pricing.
/// </summary>
public class CostTracker
{
    private readonly ConcurrentDictionary<string, ProviderCost> _costs = new();
    private readonly Dictionary<string, ProviderPricing> _pricing;

    public CostTracker()
    {
        _pricing = new Dictionary<string, ProviderPricing>(StringComparer.OrdinalIgnoreCase)
        {
            ["ollama"] = new() { InputPer1M = 0, OutputPer1M = 0 },
            ["groq"] = new() { InputPer1M = 0, OutputPer1M = 0 },
            ["cerebras"] = new() { InputPer1M = 0, OutputPer1M = 0 },
            ["gemini"] = new() { InputPer1M = 0, OutputPer1M = 0 },
            ["openrouter"] = new() { InputPer1M = 0.06, OutputPer1M = 0.06 },
            ["openai"] = new() { InputPer1M = 0.15, OutputPer1M = 0.60 },
            ["azure"] = new() { InputPer1M = 0.15, OutputPer1M = 0.60 },
        };
    }

    public void SetPricing(string provider, double inputPer1M, double outputPer1M)
    {
        _pricing[provider] = new ProviderPricing { InputPer1M = inputPer1M, OutputPer1M = outputPer1M };
    }

    public void RecordUsage(string provider, int inputTokens, int outputTokens)
    {
        var cost = _costs.GetOrAdd(provider, p => new ProviderCost { Provider = p });
        cost.InputTokens += inputTokens;
        cost.OutputTokens += outputTokens;
        cost.Calls++;

        if (_pricing.TryGetValue(provider, out var pricing))
            cost.EstimatedCostUsd = (cost.InputTokens * pricing.InputPer1M + cost.OutputTokens * pricing.OutputPer1M) / 1_000_000.0;
    }

    public IReadOnlyList<ProviderCost> GetCosts() => _costs.Values.ToList();

    public double TotalCostUsd => _costs.Values.Sum(c => c.EstimatedCostUsd);

    public ProviderCost? GetCost(string provider) =>
        _costs.TryGetValue(provider, out var c) ? c : null;

    public void Reset() => _costs.Clear();
}
