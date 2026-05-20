namespace AiLib;

/// <summary>
/// Chain-of-thought support. Wraps prompts to elicit reasoning traces,
/// then parses the response to separate the scratchpad from the final answer.
/// </summary>
public static class ChainOfThought
{
    private const string CoTInstruction =
        "\n\nIMPORTANT: Think step by step. First write your reasoning inside <thinking> tags, " +
        "then provide your final answer inside <answer> tags.\n" +
        "Example format:\n<thinking>\n...your step-by-step analysis...\n</thinking>\n<answer>\n...concise final answer...\n</answer>";

    /// <summary>Appends chain-of-thought instructions to a prompt.</summary>
    public static string WrapPrompt(string prompt) => prompt + CoTInstruction;

    /// <summary>
    /// Parses a response that may contain thinking/answer tags.
    /// Returns the answer portion (clean) and the reasoning trace separately.
    /// If tags aren't present, treats the entire response as the answer.
    /// </summary>
    public static CoTResult Parse(string response)
    {
        if (string.IsNullOrEmpty(response))
            return new CoTResult { Answer = "", Reasoning = "" };

        var thinking = ExtractTag(response, "thinking");
        var answer = ExtractTag(response, "answer");

        // If the model used the tags properly
        if (!string.IsNullOrEmpty(answer))
            return new CoTResult { Answer = answer.Trim(), Reasoning = thinking?.Trim() ?? "" };

        // Fallback: no tags found, return full response as answer
        return new CoTResult { Answer = response.Trim(), Reasoning = "" };
    }

    static string? ExtractTag(string text, string tag)
    {
        var openTag = $"<{tag}>";
        var closeTag = $"</{tag}>";

        var start = text.IndexOf(openTag, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;

        var contentStart = start + openTag.Length;
        var end = text.IndexOf(closeTag, contentStart, StringComparison.OrdinalIgnoreCase);
        if (end < 0)
            // Tag opened but never closed — take everything after the open tag
            return text[contentStart..];

        return text[contentStart..end];
    }
}

/// <summary>Result of parsing a chain-of-thought response.</summary>
public class CoTResult
{
    /// <summary>The final answer to show the user.</summary>
    public string Answer { get; set; } = "";
    /// <summary>The reasoning trace (scratchpad). Empty if model didn't use tags.</summary>
    public string Reasoning { get; set; } = "";
    public bool HasReasoning => !string.IsNullOrEmpty(Reasoning);
}

/// <summary>Response from a chain-of-thought generation call.</summary>
public class AiCoTResponse
{
    public bool Ok { get; set; }
    public string Answer { get; set; } = "";
    public string Reasoning { get; set; } = "";
    public string MemoryId { get; set; } = "";
    public string? Message { get; set; }
    public string? Details { get; set; }
    public bool Cached { get; set; }
}

/// <summary>Structured response with chain-of-thought reasoning.</summary>
public class AiCoTStructuredResponse<T> where T : class
{
    public bool Ok { get; set; }
    public T? Data { get; set; }
    public string Answer { get; set; } = "";
    public string Reasoning { get; set; } = "";
    public string MemoryId { get; set; } = "";
    public string? Message { get; set; }
    public bool Cached { get; set; }
    public bool ParsedSuccessfully { get; set; }
}
