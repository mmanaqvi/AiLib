using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature18_CostTrackingTests
{
    [Fact]
    public void RecordUsage_AccumulatesTokens()
    {
        var tracker = new CostTracker();
        tracker.RecordUsage("openai", 100, 50);
        tracker.RecordUsage("openai", 200, 100);

        var cost = tracker.GetCost("openai");

        Assert.NotNull(cost);
        Assert.Equal(300, cost!.InputTokens);
        Assert.Equal(150, cost.OutputTokens);
        Assert.Equal(2, cost.Calls);
    }

    [Fact]
    public void RecordUsage_TracksCallCount()
    {
        var tracker = new CostTracker();
        tracker.RecordUsage("gemini", 50, 25);
        tracker.RecordUsage("gemini", 50, 25);
        tracker.RecordUsage("gemini", 50, 25);

        Assert.Equal(3, tracker.GetCost("gemini")!.Calls);
    }

    // --- Free tier providers ---

    [Theory]
    [InlineData("ollama")]
    [InlineData("groq")]
    [InlineData("cerebras")]
    [InlineData("gemini")]
    public void FreeTier_ZeroCost(string provider)
    {
        var tracker = new CostTracker();
        tracker.RecordUsage(provider, 1_000_000, 1_000_000);

        var cost = tracker.GetCost(provider);

        Assert.NotNull(cost);
        Assert.Equal(0, cost!.EstimatedCostUsd);
    }

    // --- Paid tier providers ---

    [Theory]
    [InlineData("openai")]
    [InlineData("azure")]
    [InlineData("openrouter")]
    public void PaidTier_CalculatesCost(string provider)
    {
        var tracker = new CostTracker();
        tracker.RecordUsage(provider, 1_000_000, 1_000_000);

        var cost = tracker.GetCost(provider);

        Assert.NotNull(cost);
        Assert.True(cost!.EstimatedCostUsd > 0);
    }

    [Fact]
    public void OpenAI_CostCalculation_Correct()
    {
        var tracker = new CostTracker();
        // OpenAI: $0.15/1M input, $0.60/1M output
        tracker.RecordUsage("openai", 1_000_000, 1_000_000);

        var cost = tracker.GetCost("openai")!;

        Assert.Equal(0.75, cost.EstimatedCostUsd, precision: 2); // 0.15 + 0.60
    }

    // --- TotalCostUsd ---

    [Fact]
    public void TotalCostUsd_SumsAllProviders()
    {
        var tracker = new CostTracker();
        tracker.RecordUsage("openai", 1_000_000, 1_000_000);
        tracker.RecordUsage("openrouter", 1_000_000, 1_000_000);

        Assert.True(tracker.TotalCostUsd > 0);
        Assert.Equal(
            tracker.GetCost("openai")!.EstimatedCostUsd + tracker.GetCost("openrouter")!.EstimatedCostUsd,
            tracker.TotalCostUsd);
    }

    [Fact]
    public void TotalCostUsd_ZeroWhenEmpty()
    {
        var tracker = new CostTracker();
        Assert.Equal(0, tracker.TotalCostUsd);
    }

    // --- GetCosts ---

    [Fact]
    public void GetCosts_ReturnsAllProviders()
    {
        var tracker = new CostTracker();
        tracker.RecordUsage("openai", 100, 50);
        tracker.RecordUsage("gemini", 200, 100);
        tracker.RecordUsage("ollama", 300, 150);

        var costs = tracker.GetCosts();

        Assert.Equal(3, costs.Count);
    }

    [Fact]
    public void GetCost_UnknownProvider_ReturnsNull()
    {
        var tracker = new CostTracker();
        Assert.Null(tracker.GetCost("nonexistent"));
    }

    // --- Reset ---

    [Fact]
    public void Reset_ClearsAll()
    {
        var tracker = new CostTracker();
        tracker.RecordUsage("openai", 100, 50);
        tracker.RecordUsage("gemini", 200, 100);

        tracker.Reset();

        Assert.Empty(tracker.GetCosts());
        Assert.Equal(0, tracker.TotalCostUsd);
        Assert.Null(tracker.GetCost("openai"));
    }

    // --- Custom Pricing ---

    [Fact]
    public void SetPricing_OverridesDefault()
    {
        var tracker = new CostTracker();
        tracker.SetPricing("ollama", 0.10, 0.20); // make ollama "paid"
        tracker.RecordUsage("ollama", 1_000_000, 1_000_000);

        var cost = tracker.GetCost("ollama")!;

        Assert.Equal(0.30, cost.EstimatedCostUsd, precision: 2); // 0.10 + 0.20
    }

    [Fact]
    public void SetPricing_CustomProvider()
    {
        var tracker = new CostTracker();
        tracker.SetPricing("vllm", 0.05, 0.10);
        tracker.RecordUsage("vllm", 2_000_000, 1_000_000);

        var cost = tracker.GetCost("vllm")!;

        Assert.Equal(0.20, cost.EstimatedCostUsd, precision: 2); // 2M*0.05/1M + 1M*0.10/1M
    }

    // --- Builder Integration ---

    [Fact]
    public void AiService_ExposesCostTracker()
    {
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .Build();

        Assert.NotNull(ai.Costs);
        Assert.Equal(0, ai.Costs.TotalCostUsd);
    }

    // --- ProviderCost structure ---

    [Fact]
    public void ProviderCost_HasAllFields()
    {
        var tracker = new CostTracker();
        tracker.RecordUsage("openai", 500, 250);

        var cost = tracker.GetCost("openai")!;

        Assert.Equal("openai", cost.Provider);
        Assert.Equal(500, cost.InputTokens);
        Assert.Equal(250, cost.OutputTokens);
        Assert.Equal(1, cost.Calls);
        Assert.True(cost.EstimatedCostUsd >= 0);
    }
}
