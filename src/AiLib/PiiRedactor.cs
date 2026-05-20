using System.Text.RegularExpressions;

namespace AiLib;

/// <summary>
/// PII (Personally Identifiable Information) detection and redaction.
/// Use as a guardrail rule or standalone utility.
/// 
/// Usage as guardrail:
///   builder.WithGuardrails(g => g.AddPiiRule());
///   
/// Usage standalone:
///   var clean = PiiRedactor.Redact("Call me at 555-123-4567");
///   // "Call me at [PHONE]"
/// </summary>
public static class PiiRedactor
{
    private static readonly (string name, Regex pattern, string replacement)[] Patterns =
    [
        ("SSN", new Regex(@"\b\d{3}-\d{2}-\d{4}\b", RegexOptions.Compiled), "[SSN]"),
        ("Email", new Regex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Z|a-z]{2,}\b", RegexOptions.Compiled), "[EMAIL]"),
        ("Phone", new Regex(@"\b(?:\+?1[-.\s]?)?\(?\d{3}\)?[-.\s]?\d{3}[-.\s]?\d{4}\b", RegexOptions.Compiled), "[PHONE]"),
        ("CreditCard", new Regex(@"\b(?:\d{4}[-\s]?){3}\d{4}\b", RegexOptions.Compiled), "[CREDIT_CARD]"),
        ("IPAddress", new Regex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", RegexOptions.Compiled), "[IP]"),
        ("DateOfBirth", new Regex(@"\b(?:0[1-9]|1[0-2])[/\-](?:0[1-9]|[12]\d|3[01])[/\-](?:19|20)\d{2}\b", RegexOptions.Compiled), "[DOB]"),
    ];

    /// <summary>Detect PII patterns in text. Returns list of (type, match) found.</summary>
    public static List<(string type, string match)> Detect(string text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var found = new List<(string, string)>();
        foreach (var (name, pattern, _) in Patterns)
        {
            foreach (Match m in pattern.Matches(text))
                found.Add((name, m.Value));
        }
        return found;
    }

    /// <summary>Returns true if text contains any PII patterns.</summary>
    public static bool ContainsPii(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (var (_, pattern, _) in Patterns)
        {
            if (pattern.IsMatch(text)) return true;
        }
        return false;
    }

    /// <summary>Redact all detected PII from text, replacing with type placeholders.</summary>
    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var result = text;
        foreach (var (_, pattern, replacement) in Patterns)
            result = pattern.Replace(result, replacement);
        return result;
    }
}

/// <summary>
/// Extension methods to add PII guardrail rules to OutputGuardrails.
/// </summary>
public static class PiiGuardrailExtensions
{
    /// <summary>Add a rule that fails if the LLM response contains PII patterns.</summary>
    public static OutputGuardrails AddPiiRule(this OutputGuardrails guardrails)
    {
        guardrails.AddRule("no-pii", (_, response) => !PiiRedactor.ContainsPii(response),
            "Response contains personally identifiable information (PII).");
        return guardrails;
    }

    /// <summary>Add a rule that fails if the LLM response contains PII not present in the prompt.</summary>
    public static OutputGuardrails AddPiiLeakRule(this OutputGuardrails guardrails)
    {
        guardrails.AddRule("no-pii-leak", (prompt, response) =>
        {
            var responsePii = PiiRedactor.Detect(response);
            if (responsePii.Count == 0) return true;
            // Allow PII that was already in the prompt (echo is ok, hallucination is not)
            var promptPii = PiiRedactor.Detect(prompt).Select(p => p.match).ToHashSet();
            return responsePii.All(r => promptPii.Contains(r.match));
        }, "Response contains PII not present in the original prompt (possible hallucination).");
        return guardrails;
    }
}
