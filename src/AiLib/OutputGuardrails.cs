namespace AiLib;

/// <summary>Result of guardrail validation.</summary>
public class GuardrailResult
{
    public bool Passed { get; set; }
    public List<string> Violations { get; set; } = [];
}

/// <summary>A single validation rule.</summary>
public class GuardrailRule
{
    public string Name { get; set; } = "";
    public Func<string, string, bool> Validate { get; set; } = (_, _) => true;
    public string FailureMessage { get; set; } = "";
}

/// <summary>
/// Domain-specific output validation. Checks LLM responses against rules
/// and can trigger retries if validation fails.
/// </summary>
public class OutputGuardrails
{
    private readonly List<GuardrailRule> _rules = [];

    public void AddRule(string name, Func<string, string, bool> validate, string failureMessage)
    {
        _rules.Add(new GuardrailRule { Name = name, Validate = validate, FailureMessage = failureMessage });
    }

    /// <summary>Validate an LLM response against all rules.</summary>
    public GuardrailResult Validate(string prompt, string response)
    {
        var violations = new List<string>();
        foreach (var rule in _rules)
        {
            if (!rule.Validate(prompt, response))
                violations.Add($"[{rule.Name}] {rule.FailureMessage}");
        }
        return new GuardrailResult { Passed = violations.Count == 0, Violations = violations };
    }

    /// <summary>Generate with guardrails: validate output, retry with violation feedback if failed.</summary>
    public async Task<(AiResponse response, GuardrailResult validation)> GenerateWithGuardrailsAsync(
        IAiClient client, string prompt, string type, string summary, List<string> tags,
        int maxRetries = 2, CancellationToken ct = default)
    {
        for (int attempt = 0; attempt <= maxRetries; attempt++)
        {
            var currentPrompt = prompt;
            if (attempt > 0)
            {
                var prevResult = await client.GenerateAsync(prompt, type, summary, tags, ct: ct);
                var prevValidation = Validate(prompt, prevResult.Explanation);
                currentPrompt += $"\n\nIMPORTANT: Your previous response had issues:\n{string.Join("\n", prevValidation.Violations)}\nFix these issues in your response.";
            }

            var response = await client.GenerateAsync(currentPrompt, type, summary, tags, ct: ct);
            if (!response.Ok)
                return (response, new GuardrailResult { Passed = false, Violations = ["LLM call failed"] });

            var validation = Validate(prompt, response.Explanation);
            if (validation.Passed || attempt == maxRetries)
                return (response, validation);
        }

        var fallback = await client.GenerateAsync(prompt, type, summary, tags, ct: ct);
        return (fallback, Validate(prompt, fallback.Explanation));
    }

    /// <summary>Create sensible generic guardrails (no domain-specific rules).</summary>
    public static OutputGuardrails CreateDefaults()
    {
        var g = new OutputGuardrails();

        g.AddRule("no-empty", (_, response) => !string.IsNullOrWhiteSpace(response) && response.Length > 10,
            "Response is empty or too short.");

        g.AddRule("no-apology-filler", (_, response) =>
        {
            var lower = response.ToLowerInvariant();
            return !lower.StartsWith("i apologize") && !lower.StartsWith("i'm sorry") &&
                   !lower.Contains("as an ai") && !lower.Contains("i cannot");
        }, "Response contains filler/apology text instead of a direct answer.");

        g.AddRule("reasonable-length", (_, response) => response.Length < 3000,
            "Response is excessively long (>3000 chars).");

        return g;
    }

    /// <summary>Create default MCDS guardrails (includes domain-specific ID hallucination check).</summary>
    [Obsolete("Use CreateDefaults() and add domain-specific rules in your app. This will be removed in a future version.")]
    public static OutputGuardrails CreateMcdsDefaults()
    {
        var g = CreateDefaults();

        g.AddRule("no-hallucinated-ids", (prompt, response) =>
        {
            var idMatch = System.Text.RegularExpressions.Regex.Match(prompt, @"\b\d{8,12}\b");
            if (!idMatch.Success) return true;
            var promptId = idMatch.Value;
            var responseIds = System.Text.RegularExpressions.Regex.Matches(response, @"\b\d{8,12}\b");
            return responseIds.Count == 0 || responseIds.Cast<System.Text.RegularExpressions.Match>().Any(m => m.Value == promptId);
        }, "Response contains profile IDs not present in the original data.");

        return g;
    }
}
