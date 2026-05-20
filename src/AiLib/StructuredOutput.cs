using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace AiLib;

/// <summary>
/// Defines a JSON schema that the LLM must conform to.
/// Used by providers that support structured/constrained output.
/// </summary>
public class JsonResponseSchema
{
    public string Name { get; set; } = "response";
    public string Description { get; set; } = "";
    /// <summary>Raw JSON Schema object (as JObject) describing the expected shape.</summary>
    public JObject Schema { get; set; } = new();

    /// <summary>Build a schema from a C# anonymous type example or a dictionary of property→type.</summary>
    public static JsonResponseSchema FromProperties(string name, Dictionary<string, string> properties, List<string>? required = null)
    {
        var props = new JObject();
        foreach (var (key, type) in properties)
            props[key] = new JObject { ["type"] = type };

        var schema = new JObject
        {
            ["type"] = "object",
            ["properties"] = props,
            ["additionalProperties"] = false
        };
        if (required != null)
            schema["required"] = new JArray(required.ToArray());
        else
            schema["required"] = new JArray(properties.Keys.ToArray());

        return new JsonResponseSchema { Name = name, Schema = schema };
    }

    /// <summary>Build a schema that has an array of items with given properties.</summary>
    public static JsonResponseSchema FromArray(string name, string arrayProp, Dictionary<string, string> itemProperties)
    {
        var itemProps = new JObject();
        foreach (var (key, type) in itemProperties)
            itemProps[key] = new JObject { ["type"] = type };

        var schema = new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                [arrayProp] = new JObject
                {
                    ["type"] = "array",
                    ["items"] = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = itemProps,
                        ["required"] = new JArray(itemProperties.Keys.ToArray()),
                        ["additionalProperties"] = false
                    }
                }
            },
            ["required"] = new JArray(arrayProp),
            ["additionalProperties"] = false
        };

        return new JsonResponseSchema { Name = name, Schema = schema };
    }
}

/// <summary>
/// Result of a structured generation call. Contains both the parsed object and raw text.
/// </summary>
public class AiStructuredResponse<T> where T : class
{
    public bool Ok { get; set; }
    public T? Data { get; set; }
    public string RawText { get; set; } = "";
    public string MemoryId { get; set; } = "";
    public string? Message { get; set; }
    public bool Cached { get; set; }
    public bool ParsedSuccessfully { get; set; }
}

/// <summary>Common structured response models for MCDS domain.</summary>
[Obsolete("Domain-specific schemas should be defined in the consuming application. This will be removed in a future version.")]
public static class AiSchemas
{
    public static JsonResponseSchema ErrorDiagnosis => JsonResponseSchema.FromProperties(
        "error_diagnosis",
        new Dictionary<string, string>
        {
            ["meaning"] = "string",
            ["cause"] = "string",
            ["fix"] = "string"
        });

    public static JsonResponseSchema FailureAnalysis
    {
        get
        {
            var schema = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["patterns"] = new JObject
                    {
                        ["type"] = "array",
                        ["items"] = new JObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JObject
                            {
                                ["errorType"] = new JObject { ["type"] = "string" },
                                ["count"] = new JObject { ["type"] = "integer" }
                            },
                            ["required"] = new JArray("errorType", "count"),
                            ["additionalProperties"] = false
                        }
                    },
                    ["rootCauses"] = new JObject
                    {
                        ["type"] = "array",
                        ["items"] = new JObject { ["type"] = "string" }
                    },
                    ["actions"] = new JObject
                    {
                        ["type"] = "array",
                        ["items"] = new JObject { ["type"] = "string" }
                    }
                },
                ["required"] = new JArray("patterns", "rootCauses", "actions"),
                ["additionalProperties"] = false
            };
            return new JsonResponseSchema { Name = "failure_analysis", Schema = schema };
        }
    }

    public static JsonResponseSchema DiffExplanation => JsonResponseSchema.FromProperties(
        "diff_explanation",
        new Dictionary<string, string>
        {
            ["summary"] = "string",
            ["isUnusual"] = "boolean",
            ["keyChanges"] = "array"
        });

    public static JsonResponseSchema MismatchExplanations => JsonResponseSchema.FromArray(
        "mismatch_explanations",
        "explanations",
        new Dictionary<string, string>
        {
            ["number"] = "integer",
            ["field"] = "string",
            ["reason"] = "string"
        });
}

// --- Typed response models for deserialization ---

public record ErrorDiagnosisResult
{
    [JsonProperty("meaning")] public string Meaning { get; init; } = "";
    [JsonProperty("cause")] public string Cause { get; init; } = "";
    [JsonProperty("fix")] public string Fix { get; init; } = "";

    public string ToMarkdown() => $"1. **Meaning:** {Meaning}\n2. **Cause:** {Cause}\n3. **Fix:** {Fix}";
}

public record FailurePatternEntry
{
    [JsonProperty("errorType")] public string ErrorType { get; init; } = "";
    [JsonProperty("count")] public int Count { get; init; }
}

public record FailureAnalysisResult
{
    [JsonProperty("patterns")] public List<FailurePatternEntry> Patterns { get; init; } = [];
    [JsonProperty("rootCauses")] public List<string> RootCauses { get; init; } = [];
    [JsonProperty("actions")] public List<string> Actions { get; init; } = [];

    public string ToMarkdown()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("**Patterns:**");
        foreach (var p in Patterns)
            sb.AppendLine($"• {p.ErrorType} — {p.Count}x");
        sb.AppendLine();
        sb.AppendLine("**Root Causes:**");
        foreach (var (rc, i) in RootCauses.Select((r, i) => (r, i)))
            sb.AppendLine($"{i + 1}. {rc}");
        sb.AppendLine();
        sb.AppendLine("**Actions:**");
        foreach (var (a, i) in Actions.Select((a, i) => (a, i)))
            sb.AppendLine($"{i + 1}. {a}");
        return sb.ToString();
    }
}

public record DiffExplanationResult
{
    [JsonProperty("summary")] public string Summary { get; init; } = "";
    [JsonProperty("isUnusual")] public bool IsUnusual { get; init; }
    [JsonProperty("keyChanges")] public List<string> KeyChanges { get; init; } = [];

    public string ToMarkdown()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(Summary);
        if (KeyChanges.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("**Key Changes:**");
            foreach (var c in KeyChanges)
                sb.AppendLine($"• {c}");
        }
        if (IsUnusual)
            sb.AppendLine("\n⚠️ This change pattern is unusual and may warrant investigation.");
        return sb.ToString();
    }
}

public record MismatchExplanationEntry
{
    [JsonProperty("number")] public int Number { get; init; }
    [JsonProperty("field")] public string Field { get; init; } = "";
    [JsonProperty("reason")] public string Reason { get; init; } = "";
}

public record MismatchExplanationsResult
{
    [JsonProperty("explanations")] public List<MismatchExplanationEntry> Explanations { get; init; } = [];

    public string ToMarkdown() =>
        string.Join("\n", Explanations.Select(e => $"{e.Number}. {e.Field}: {e.Reason}"));
}
