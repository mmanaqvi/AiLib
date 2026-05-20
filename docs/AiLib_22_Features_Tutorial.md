# AI — 22 Features in Plain Language with Code Examples

## A Beginner's Guide to Building AI-Powered Applications with AiLib for .NET

---

# Chapter 1: Multi-Provider LLM Support

## What Is This Feature?

Imagine you want to talk to different AI models — maybe Google's Gemini for one task, a local Ollama model for another, and OpenAI for a third. Normally, each provider has its own API format, authentication method, and quirks. You'd have to write separate code for each one.

**Multi-Provider Support** means AiLib gives you a single, unified way to talk to any AI provider. You configure them once, and then switch between them with a single word — like changing a TV channel.

Think of it like a universal remote control: one interface, many devices.

## How It Works in AiLib

### The Configuration Classes

AiLib uses two main classes for provider configuration:

- **AiConfig** — settings for a single provider (URL, API key, model name, timeouts)
- **AiProviderConfig** — a container that holds configurations for all providers

```csharp
// AiConfig.cs — Configuration for a single AI provider
public class AiConfig
{
    public string Provider { get; set; } = "ollama";
    public string BaseUrl { get; set; } = "http://localhost:11434/api/generate";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "llama3.1:8b";
    public int MaxTokens { get; set; } = 200;
    public double Temperature { get; set; } = 0.1;
    public int TimeoutSeconds { get; set; } = 120;
    public List<string> FallbackProviders { get; set; } = [];
    public RetryPolicy? Retry { get; set; }
}
```

**Explanation:** Each `AiConfig` holds everything needed to connect to one AI provider — where it lives (`BaseUrl`), how to authenticate (`ApiKey`), which model to use (`Model`), and behavior settings like timeout and temperature (how creative the AI should be).

### The Provider Registry

```csharp
// AiProviderConfig — holds all provider configurations
public class AiProviderConfig
{
    public AiConfig Ollama { get; set; } = new()
    {
        Provider = "ollama",
        BaseUrl = "http://localhost:11434/api/generate",
        Model = "llama3.1:8b"
    };

    public AiConfig Gemini { get; set; } = new()
    {
        Provider = "gemini",
        BaseUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-latest:generateContent",
        Model = "gemini-flash-latest"
    };

    public AiConfig Groq { get; set; } = new() { /* ... */ };
    public AiConfig OpenAI { get; set; } = new() { /* ... */ };
    // ... more providers

    private readonly Dictionary<string, AiConfig> _custom = new(StringComparer.OrdinalIgnoreCase);

    // Register a custom provider
    public AiProviderConfig AddProvider(string name, AiConfig config)
    {
        _custom[name] = config;
        return this;
    }

    // Get config by provider name
    public AiConfig GetConfig(string provider)
    {
        if (_custom.TryGetValue(provider, out var custom)) return custom;
        return provider.ToLowerInvariant() switch
        {
            "ollama" => Ollama,
            "gemini" => Gemini,
            "groq" => Groq,
            "openai" => OpenAI,
            _ => Ollama  // fallback to Ollama for unknown providers
        };
    }
}
```

**Explanation:** `AiProviderConfig` is like a phone book for AI providers. It comes pre-loaded with 7 built-in providers (Ollama, Gemini, Groq, OpenAI, Azure, Cerebras, OpenRouter). You can also add custom providers using `AddProvider()`. When you ask for a provider by name, `GetConfig()` looks it up — first in custom providers, then in the built-in ones. If it doesn't recognize the name, it defaults to Ollama.

### Getting a Client

```csharp
// AiService.cs — The main entry point
public class AiService
{
    private readonly ConcurrentDictionary<string, AiClient> _clients = new();

    public AiClient Client(string provider = "ollama")
    {
        return _clients.GetOrAdd(provider, p =>
        {
            var cfg = _config.GetConfig(p);
            var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            return new AiClient(cfg, http, Memory);
        });
    }
}
```

**Explanation:** When you call `ai.Client("gemini")`, the service looks up the Gemini configuration, creates an HTTP client, and builds an `AiClient` wired to that provider. It also caches the client — so calling `Client("gemini")` twice returns the same instance (no wasted resources).

### Usage

```csharp
// Build the service
var ai = new AiServiceBuilder()
    .WithConfig(new AiProviderConfig())
    .Build();

// Use different providers with the same API
var ollamaAnswer = await ai.Client("ollama").AskAsync("What is 2+2?");
var geminiAnswer = await ai.Client("gemini").AskAsync("What is 2+2?");

// Add a custom provider
var config = new AiProviderConfig();
config.AddProvider("vllm", new AiConfig
{
    Provider = "vllm",
    BaseUrl = "http://gpu-server:8000/v1/chat/completions",
    Model = "llama3"
});
```

## The Test Code

```csharp
public class Feature01_MultiProviderTests
{
    [Theory]
    [InlineData("ollama", "ollama", "llama3.1:8b")]
    [InlineData("gemini", "gemini", "gemini-flash-latest")]
    [InlineData("groq", "groq", "llama-3.1-8b-instant")]
    [InlineData("cerebras", "cerebras", "llama3.1-8b")]
    [InlineData("openrouter", "openrouter", "meta-llama/llama-3.1-8b-instruct")]
    [InlineData("openai", "openai", "gpt-4o-mini")]
    [InlineData("azure", "azure", "gpt-4o-mini")]
    public void GetConfig_ReturnsCorrectProvider(string providerName, string expectedProvider, string expectedModel)
    {
        var config = new AiProviderConfig();
        var cfg = config.GetConfig(providerName);

        Assert.Equal(expectedProvider, cfg.Provider);
        Assert.Equal(expectedModel, cfg.Model);
    }
```

**Explanation:** This test uses `[Theory]` with `[InlineData]` to run the same test 7 times — once for each built-in provider. It verifies that when you ask for "gemini", you get back a config with `Provider = "gemini"` and the correct default model. This ensures the provider registry is wired correctly.

```csharp
    [Fact]
    public void AddProvider_RegistersCustomProvider()
    {
        var config = new AiProviderConfig();
        config.AddProvider("vllm", new AiConfig
        {
            Provider = "vllm",
            BaseUrl = "http://gpu-server:8000/v1/chat/completions",
            Model = "llama3"
        });

        var cfg = config.GetConfig("vllm");

        Assert.Equal("vllm", cfg.Provider);
        Assert.Equal("llama3", cfg.Model);
        Assert.Equal("http://gpu-server:8000/v1/chat/completions", cfg.BaseUrl);
    }
```

**Explanation:** This test proves you can register your own provider. After calling `AddProvider("vllm", ...)`, asking for "vllm" returns exactly what you registered.

```csharp
    [Fact]
    public void AddProvider_CaseInsensitiveLookup()
    {
        var config = new AiProviderConfig();
        config.AddProvider("MyProvider", new AiConfig { Provider = "custom", Model = "m1" });

        var cfg = config.GetConfig("myprovider");  // lowercase

        Assert.Equal("custom", cfg.Provider);
    }
```

**Explanation:** Provider names are case-insensitive. You can register as "MyProvider" and look up as "myprovider" — it still works. This prevents annoying bugs from capitalization mismatches.

```csharp
    [Fact]
    public void Client_CachesInstance_ForSameProvider()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();

        var c1 = ai.Client("gemini");
        var c2 = ai.Client("gemini");

        Assert.Same(c1, c2);  // same object in memory
    }
```

**Explanation:** Calling `Client("gemini")` twice returns the exact same object (`Assert.Same` checks reference equality). This proves the caching works — no duplicate clients are created.

```csharp
    [Fact]
    public void UnknownProvider_FallsBackToOllama()
    {
        var config = new AiProviderConfig();
        var cfg = config.GetConfig("nonexistent");

        Assert.Equal("ollama", cfg.Provider);
    }
```

**Explanation:** If you ask for a provider that doesn't exist, you get Ollama's config instead of an error. This is a safe default — Ollama runs locally and doesn't need an API key.

## Summary

In this chapter, you learned:

- **AiConfig** holds settings for one AI provider (URL, key, model, timeouts)
- **AiProviderConfig** is a registry of all providers — 7 built-in + unlimited custom ones
- **AddProvider()** lets you register any custom endpoint (self-hosted models, new APIs)
- Provider lookup is **case-insensitive** and **defaults to Ollama** for unknown names
- **Client caching** ensures you don't create duplicate connections
- The same code (`AskAsync`, `StreamAsync`, etc.) works identically across all providers — you just change the provider name

---


# Chapter 2: Simple Ask

## What Is This Feature?

The simplest thing you can do with an AI is ask it a question and get an answer back. That's exactly what **Simple Ask** does — it's a one-line call that sends a prompt to an AI model and returns the response as a string.

Think of it like texting a friend: you send a message, they reply. No setup, no complexity.

## How It Works in AiLib

### The Extension Method

AiLib provides `AskAsync` as an extension method on `IAiClient`. It wraps the more complex `GenerateAsync` method (which handles memory, tags, caching) into a simple prompt-in, answer-out call.

```csharp
// IAiClient.cs — Extension methods for simple usage
public static class AiClientExtensions
{
    /// <summary>Simple prompt → response. No memory tracking.</summary>
    public static async Task<string?> AskAsync(this IAiClient client, string prompt, CancellationToken ct = default)
    {
        var result = await client.GenerateAsync(
            prompt,
            "ask",                                              // type
            prompt.Length > 60 ? prompt[..60] : prompt,         // summary (truncated)
            [],                                                 // empty tags
            ct: ct);
        return result.Ok ? result.Explanation : null;
    }

    /// <summary>Simple prompt → response with error info.</summary>
    public static Task<AiResponse> AskFullAsync(this IAiClient client, string prompt, CancellationToken ct = default)
        => client.GenerateAsync(prompt, "ask", prompt.Length > 60 ? prompt[..60] : prompt, [], ct: ct);
}
```

**Explanation:**

- `AskAsync` takes a prompt string and returns `string?` — the answer, or `null` if something went wrong.
- It calls the full `GenerateAsync` under the hood with sensible defaults: type is "ask", tags are empty, and the summary is the first 60 characters of your prompt (used for logging/memory).
- `AskFullAsync` returns the complete `AiResponse` object if you need error details, memory IDs, or cached status.

### The Response Object

```csharp
public class AiResponse
{
    public bool Ok { get; set; }              // Did the call succeed?
    public string Explanation { get; set; }    // The AI's answer
    public string MemoryId { get; set; }       // ID for rating/feedback
    public string? Message { get; set; }       // Error message if Ok=false
    public string? Details { get; set; }       // Extra error details
    public bool Cached { get; set; }           // Was this from cache?
}
```

**Explanation:** Every AI call returns an `AiResponse`. The `Ok` flag tells you if it worked. If `Ok` is true, the answer is in `Explanation`. If false, check `Message` for what went wrong (timeout, connection error, etc.).

### Usage

```csharp
var ai = new AiServiceBuilder()
    .WithConfig(new AiProviderConfig())
    .Build();

// Simple one-liner
var answer = await ai.Client("gemini").AskAsync("What is 2+2?");
// answer = "4"

// With error handling
var full = await ai.Client("gemini").AskFullAsync("Explain quantum computing");
if (full.Ok)
    Console.WriteLine(full.Explanation);
else
    Console.WriteLine($"Error: {full.Message}");
```

## The Test Code

```csharp
public class Feature02_SimpleAskTests
{
    [Fact]
    public async Task AskAsync_ReturnsExplanation_WhenOk()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "4" });

        var result = await mock.Object.AskAsync("What is 2+2?");

        Assert.Equal("4", result);
    }
```

**Explanation:** We use **Moq** to create a fake `IAiClient`. We tell it: "When `GenerateAsync` is called with type 'ask', return a successful response with '4'." Then we call `AskAsync` and verify it returns "4". This proves the extension method correctly extracts the `Explanation` field.

```csharp
    [Fact]
    public async Task AskAsync_ReturnsNull_WhenFailed()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = false, Message = "timeout" });

        var result = await mock.Object.AskAsync("test");

        Assert.Null(result);
    }
```

**Explanation:** When the AI call fails (`Ok = false`), `AskAsync` returns `null` instead of throwing an exception. This makes error handling simple — just check for null.

```csharp
    [Fact]
    public async Task AskAsync_TruncatesSummary_ForLongPrompts()
    {
        var longPrompt = new string('x', 100);
        string? capturedSummary = null;

        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .Callback<string, string, string, List<string>, string?, CancellationToken, string?>(
                (_, _, summary, _, _, _, _) => capturedSummary = summary)
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "ok" });

        await mock.Object.AskAsync(longPrompt);

        Assert.NotNull(capturedSummary);
        Assert.Equal(60, capturedSummary!.Length);
    }
```

**Explanation:** This test verifies the summary truncation logic. We pass a 100-character prompt and use Moq's `Callback` to capture what summary was actually sent. It should be truncated to 60 characters — keeping logs and memory entries manageable.

```csharp
    [Fact]
    public async Task AskAsync_PassesEmptyTags()
    {
        List<string>? capturedTags = null;

        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .Callback<string, string, string, List<string>, string?, CancellationToken, string?>(
                (_, _, _, tags, _, _, _) => capturedTags = tags)
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "ok" });

        await mock.Object.AskAsync("test");

        Assert.NotNull(capturedTags);
        Assert.Empty(capturedTags!);
    }
```

**Explanation:** `AskAsync` is meant to be simple — no tags, no categorization. This test confirms it passes an empty tag list, keeping the call lightweight.

## Summary

In this chapter, you learned:

- **AskAsync** is the simplest way to call an AI — one line, prompt in, string out
- It returns `null` on failure instead of throwing exceptions
- **AskFullAsync** gives you the complete response with error details and metadata
- The prompt summary is **auto-truncated to 60 characters** for logging
- Under the hood, it calls `GenerateAsync` with type "ask" and empty tags
- **Moq** is used in tests to simulate AI responses without making real API calls

---


# Chapter 3: Structured Output

## What Is This Feature?

When you ask an AI a question, it normally replies with free-form text. But what if you need the answer in a specific format — like a JSON object with exact fields? For example, you want the AI to diagnose an error and return `{ "meaning": "...", "cause": "...", "fix": "..." }` — not a paragraph of prose.

**Structured Output** lets you define a JSON schema (a blueprint) and tell the AI: "Your response MUST match this shape." AiLib then parses the response into a strongly-typed C# object you can use directly in your code.

Think of it like ordering at a restaurant with a form: instead of saying "give me something good," you check boxes for exactly what you want.

## How It Works in AiLib

### Defining a Schema

```csharp
// StructuredOutput.cs — Define the shape of the response
public class JsonResponseSchema
{
    public string Name { get; set; } = "response";
    public JObject Schema { get; set; } = new();

    /// <summary>Build a schema from property names and types.</summary>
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

    /// <summary>Build a schema with an array of items.</summary>
    public static JsonResponseSchema FromArray(string name, string arrayProp, Dictionary<string, string> itemProperties)
    {
        // Creates a schema like: { "results": [{ "id": int, "label": string }] }
        // ...
    }
}
```

**Explanation:**

- `FromProperties` creates a flat object schema. You pass field names and their types ("string", "integer", "boolean", "number").
- By default, ALL fields are required. You can pass a custom `required` list to make some optional.
- `additionalProperties = false` tells the AI it cannot add extra fields — strict compliance only.
- `FromArray` creates schemas with arrays of objects (e.g., a list of error patterns).

### The Typed Response

```csharp
// The response wrapper
public class AiStructuredResponse<T> where T : class
{
    public bool Ok { get; set; }                // Did the LLM call succeed?
    public T? Data { get; set; }                // The parsed object (null if parsing failed)
    public string RawText { get; set; } = "";   // The raw text from the AI
    public bool ParsedSuccessfully { get; set; } // Was the JSON valid and parseable?
    public string MemoryId { get; set; } = "";
    public bool Cached { get; set; }
}
```

**Explanation:** The response tells you two things: (1) did the AI call work (`Ok`), and (2) did the response parse into your type (`ParsedSuccessfully`). Even if the AI responds, it might not follow the schema perfectly — `ParsedSuccessfully` catches that.

### Typed Result Models

```csharp
// Pre-built models for common use cases
public record ErrorDiagnosisResult
{
    [JsonProperty("meaning")] public string Meaning { get; init; } = "";
    [JsonProperty("cause")] public string Cause { get; init; } = "";
    [JsonProperty("fix")] public string Fix { get; init; } = "";

    public string ToMarkdown() => $"1. **Meaning:** {Meaning}\n2. **Cause:** {Cause}\n3. **Fix:** {Fix}";
}

public record FailureAnalysisResult
{
    [JsonProperty("patterns")] public List<FailurePatternEntry> Patterns { get; init; } = [];
    [JsonProperty("rootCauses")] public List<string> RootCauses { get; init; } = [];
    [JsonProperty("actions")] public List<string> Actions { get; init; } = [];

    public string ToMarkdown() { /* formats as bullet points */ }
}
```

**Explanation:** These are C# records that map directly to JSON schemas. The `[JsonProperty]` attributes handle the camelCase↔PascalCase mapping. Each model includes a `ToMarkdown()` method for easy display.

### Usage

```csharp
// Define what you want back
var schema = JsonResponseSchema.FromProperties("diagnosis", new()
{
    ["meaning"] = "string",
    ["cause"] = "string",
    ["fix"] = "string"
});

// Ask the AI with the schema constraint
var result = await ai.Client("gemini").AskStructuredAsync<ErrorDiagnosisResult>(
    "Diagnose this error: CONNECTION_TIMEOUT", schema);

if (result.ParsedSuccessfully)
{
    Console.WriteLine(result.Data!.Meaning);  // "The connection timed out..."
    Console.WriteLine(result.Data.Fix);       // "Increase timeout or check network..."
}
```

## The Test Code

```csharp
public class Feature03_StructuredOutputTests
{
    [Fact]
    public void JsonResponseSchema_FromProperties_CreatesCorrectSchema()
    {
        var schema = JsonResponseSchema.FromProperties("test", new()
        {
            ["name"] = "string",
            ["age"] = "integer",
            ["active"] = "boolean"
        });

        Assert.Equal("test", schema.Name);
        Assert.Equal("object", schema.Schema["type"]?.ToString());
        var props = schema.Schema["properties"] as JObject;
        Assert.NotNull(props);
        Assert.Equal("string", props!["name"]?["type"]?.ToString());
        Assert.Equal("integer", props["age"]?["type"]?.ToString());
        Assert.Equal("boolean", props["active"]?["type"]?.ToString());
    }
```

**Explanation:** This test creates a schema with three fields of different types and verifies the generated JSON structure is correct. It checks that the schema type is "object" and each property has the right type annotation.

```csharp
    [Fact]
    public void JsonResponseSchema_FromProperties_AllFieldsRequired_ByDefault()
    {
        var schema = JsonResponseSchema.FromProperties("test", new()
        {
            ["x"] = "string",
            ["y"] = "number"
        });

        var required = schema.Schema["required"]?.ToObject<List<string>>();
        Assert.NotNull(required);
        Assert.Contains("x", required!);
        Assert.Contains("y", required);
    }
```

**Explanation:** By default, every field you define is required. This test confirms that both "x" and "y" appear in the `required` array — the AI must include both in its response.

```csharp
    [Fact]
    public void JsonResponseSchema_FromProperties_CustomRequired()
    {
        var schema = JsonResponseSchema.FromProperties("test",
            new() { ["a"] = "string", ["b"] = "string", ["c"] = "string" },
            required: ["a"]);

        var required = schema.Schema["required"]?.ToObject<List<string>>();
        Assert.Single(required!);
        Assert.Equal("a", required[0]);
    }
```

**Explanation:** You can override which fields are required. Here, only "a" is required — "b" and "c" are optional. This is useful when some fields might not always apply.

```csharp
    [Fact]
    public void JsonResponseSchema_DisallowsAdditionalProperties()
    {
        var schema = JsonResponseSchema.FromProperties("strict", new() { ["x"] = "string" });

        Assert.Equal(false, schema.Schema["additionalProperties"]?.ToObject<bool>());
    }
```

**Explanation:** `additionalProperties = false` is always set. This tells the AI: "Only return the fields I asked for, nothing extra." It prevents the AI from adding unexpected fields that could break your parsing.

```csharp
    [Fact]
    public void AiStructuredResponse_ParsedSuccessfully_WhenDataPresent()
    {
        var response = new AiStructuredResponse<TestModel>
        {
            Ok = true,
            Data = new TestModel { Name = "test", Value = 42 },
            ParsedSuccessfully = true
        };

        Assert.True(response.ParsedSuccessfully);
        Assert.Equal("test", response.Data!.Name);
        Assert.Equal(42, response.Data.Value);
    }

    [Fact]
    public void AiStructuredResponse_NotParsed_WhenDataNull()
    {
        var response = new AiStructuredResponse<TestModel>
        {
            Ok = true,
            Data = null,
            ParsedSuccessfully = false,
            RawText = "invalid json"
        };

        Assert.False(response.ParsedSuccessfully);
        Assert.Null(response.Data);
        Assert.Equal("invalid json", response.RawText);
    }
```

**Explanation:** These two tests show both outcomes: (1) successful parsing where `Data` is populated, and (2) failed parsing where the AI responded but didn't follow the schema. In the failure case, you still have `RawText` to inspect what went wrong.

```csharp
    [Fact]
    public void ErrorDiagnosisResult_ToMarkdown_FormatsCorrectly()
    {
        var result = new ErrorDiagnosisResult
        {
            Meaning = "Connection refused",
            Cause = "Service is down",
            Fix = "Restart the service"
        };

        var md = result.ToMarkdown();

        Assert.Contains("**Meaning:**", md);
        Assert.Contains("Connection refused", md);
        Assert.Contains("**Fix:**", md);
    }
```

**Explanation:** The `ToMarkdown()` method converts the structured data into readable markdown. This test verifies the formatting includes bold labels and the actual content.

## Summary

In this chapter, you learned:

- **JsonResponseSchema** defines the exact shape of the AI's response using JSON Schema
- `FromProperties` creates flat object schemas; `FromArray` creates list schemas
- All fields are **required by default** — override with a custom required list
- `additionalProperties = false` prevents the AI from adding unexpected fields
- **AiStructuredResponse<T>** wraps the result with `ParsedSuccessfully` to handle parsing failures gracefully
- You always have access to `RawText` even when parsing fails — useful for debugging
- Typed result models like `ErrorDiagnosisResult` include `ToMarkdown()` for easy display

---


# Chapter 4: Chain-of-Thought Reasoning

## What Is This Feature?

When you ask a human to solve a complex problem, they don't just blurt out the answer — they think through it step by step. **Chain-of-Thought (CoT) Reasoning** makes AI do the same thing.

Instead of getting just a final answer, you get two parts:
1. **Reasoning** — the AI's step-by-step thinking process (the "scratchpad")
2. **Answer** — the clean, final response

This is useful for debugging (why did the AI say that?), for complex problems (multi-step logic), and for building trust (you can verify the reasoning).

Think of it like a math exam where you get marks for showing your work, not just the final number.

## How It Works in AiLib

### The CoT Wrapper

```csharp
// ChainOfThought.cs
public static class ChainOfThought
{
    private const string CoTInstruction =
        "\n\nIMPORTANT: Think step by step. First write your reasoning inside <thinking> tags, " +
        "then provide your final answer inside <answer> tags.\n" +
        "Example format:\n<thinking>\n...your step-by-step analysis...\n</thinking>\n<answer>\n...concise final answer...\n</answer>";

    /// <summary>Appends chain-of-thought instructions to a prompt.</summary>
    public static string WrapPrompt(string prompt) => prompt + CoTInstruction;

    /// <summary>Parses a response that may contain thinking/answer tags.</summary>
    public static CoTResult Parse(string response)
    {
        if (string.IsNullOrEmpty(response))
            return new CoTResult { Answer = "", Reasoning = "" };

        var thinking = ExtractTag(response, "thinking");
        var answer = ExtractTag(response, "answer");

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
        if (end < 0) return text[contentStart..]; // unclosed tag — take rest
        return text[contentStart..end];
    }
}
```

**Explanation:**

- `WrapPrompt` appends instructions telling the AI to use `<thinking>` and `<answer>` tags.
- `Parse` extracts content from those tags. It's forgiving: if the AI doesn't use tags, the whole response becomes the answer. If a tag is opened but never closed, it takes everything after the opening tag.
- Tag matching is **case-insensitive** — `<THINKING>` works just as well as `<thinking>`.

### The Result Types

```csharp
public class CoTResult
{
    public string Answer { get; set; } = "";
    public string Reasoning { get; set; } = "";
    public bool HasReasoning => !string.IsNullOrEmpty(Reasoning);
}

public class AiCoTResponse
{
    public bool Ok { get; set; }
    public string Answer { get; set; } = "";
    public string Reasoning { get; set; } = "";
    public string MemoryId { get; set; } = "";
    public bool Cached { get; set; }
}
```

**Explanation:** `CoTResult` is the parsed output from `ChainOfThought.Parse()`. `AiCoTResponse` is the full response from the AI client including success status and memory tracking.

### Usage

```csharp
// Ask with reasoning
var result = await ai.Client("gemini").AskWithReasoningAsync("Why did the build fail?");

Console.WriteLine($"Reasoning: {result.Reasoning}");
// "Step 1: The error log shows a NullReferenceException on line 42.
//  Step 2: This variable is only null when the config file is missing.
//  Step 3: The deployment script doesn't copy config files."

Console.WriteLine($"Answer: {result.Answer}");
// "The build failed because the config file is missing from the deployment package."
```

## The Test Code

```csharp
public class Feature04_ChainOfThoughtTests
{
    [Fact]
    public void WrapPrompt_AppendsCoTInstruction()
    {
        var wrapped = ChainOfThought.WrapPrompt("Why did the build fail?");

        Assert.Contains("<thinking>", wrapped);
        Assert.Contains("<answer>", wrapped);
        Assert.StartsWith("Why did the build fail?", wrapped);
    }
```

**Explanation:** Verifies that `WrapPrompt` keeps the original prompt intact and appends the CoT instructions with both tag examples.

```csharp
    [Fact]
    public void Parse_ExtractsThinkingAndAnswer()
    {
        var response = "<thinking>The error is a null ref on line 42.</thinking><answer>NullReferenceException at line 42.</answer>";

        var result = ChainOfThought.Parse(response);

        Assert.Equal("NullReferenceException at line 42.", result.Answer);
        Assert.Equal("The error is a null ref on line 42.", result.Reasoning);
        Assert.True(result.HasReasoning);
    }
```

**Explanation:** The happy path — AI used both tags correctly. The parser separates reasoning from the final answer cleanly.

```csharp
    [Fact]
    public void Parse_NoTags_ReturnsFullResponseAsAnswer()
    {
        var response = "The build failed because of a missing dependency.";

        var result = ChainOfThought.Parse(response);

        Assert.Equal(response, result.Answer);
        Assert.Equal("", result.Reasoning);
        Assert.False(result.HasReasoning);
    }
```

**Explanation:** Not all models follow instructions perfectly. If the AI ignores the tags and just gives a plain answer, the parser gracefully treats the entire response as the answer with no reasoning. No crash, no error.

```csharp
    [Fact]
    public void Parse_CaseInsensitive()
    {
        var response = "<THINKING>reasoning here</THINKING><ANSWER>final answer</ANSWER>";

        var result = ChainOfThought.Parse(response);

        Assert.Equal("final answer", result.Answer);
        Assert.Equal("reasoning here", result.Reasoning);
    }
```

**Explanation:** Some models output uppercase tags. The parser handles this with `StringComparison.OrdinalIgnoreCase` — it doesn't matter if the AI writes `<thinking>`, `<THINKING>`, or `<Thinking>`.

```csharp
    [Fact]
    public void Parse_EmptyResponse_ReturnsEmpty()
    {
        var result = ChainOfThought.Parse("");

        Assert.Equal("", result.Answer);
        Assert.Equal("", result.Reasoning);
    }
```

**Explanation:** Edge case — empty input produces empty output. No exceptions thrown.

## Summary

In this chapter, you learned:

- **Chain-of-Thought** makes the AI show its reasoning before giving a final answer
- `WrapPrompt` adds instructions telling the AI to use `<thinking>` and `<answer>` tags
- `Parse` extracts both parts from the response — it's forgiving of missing or malformed tags
- Tag parsing is **case-insensitive** and handles unclosed tags gracefully
- If the AI ignores the tags, the full response becomes the answer (no crash)
- `HasReasoning` tells you whether the AI actually showed its work
- This is invaluable for **debugging AI decisions** and building **explainable AI** features

---


# Chapter 5: Streaming

## What Is This Feature?

When you ask an AI a long question, waiting for the entire response to generate before seeing anything can feel slow. **Streaming** lets you see the response as it's being generated — word by word, token by token — just like watching someone type in a chat.

This is the same technology behind ChatGPT's typing effect. Instead of waiting 5 seconds for a complete paragraph, you see each word appear in real-time.

Think of it like watching a live news ticker versus waiting for the full article to be published.

## How It Works in AiLib

### The Streaming Interface

```csharp
// IAiClient.cs — The streaming method
public interface IAiClient
{
    // ... other methods ...

    IAsyncEnumerable<string> StreamAsync(string prompt, string type, string summary,
        List<string> tags, string? cacheKey = null, CancellationToken ct = default);
}

// Extension method for simple streaming
public static class AiClientExtensions
{
    /// <summary>Stream a response token by token.</summary>
    public static IAsyncEnumerable<string> AskStreamAsync(this IAiClient client, string prompt,
        CancellationToken ct = default)
        => client.StreamAsync(prompt, "ask", prompt.Length > 60 ? prompt[..60] : prompt, [], ct: ct);
}
```

**Explanation:**

- `StreamAsync` returns `IAsyncEnumerable<string>` — a C# feature that lets you iterate over items as they arrive asynchronously.
- Each `string` in the stream is a **token** (usually a word or part of a word).
- `AskStreamAsync` is the simple wrapper — same pattern as `AskAsync` but streaming.
- You can pass a `CancellationToken` to stop the stream early (e.g., user clicks "Stop").

### How Streaming Works Under the Hood

```csharp
// AiClient.cs — Simplified streaming implementation
public async IAsyncEnumerable<string> StreamAsync(string prompt, string type, string summary,
    List<string> tags, string? cacheKey = null,
    [EnumeratorCancellation] CancellationToken ct = default)
{
    // Build the prompt (with RAG context if enabled)
    string fullPrompt = /* ... */;

    // Send HTTP request with stream=true
    var request = BuildStreamRequest(fullPrompt);
    var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    var stream = await response.Content.ReadAsStreamAsync(ct);

    // Read line by line as they arrive
    using var reader = new StreamReader(stream);
    while (!reader.EndOfStream)
    {
        ct.ThrowIfCancellationRequested();
        var line = await reader.ReadLineAsync(ct);
        var token = ParseToken(line); // extract text from JSON chunk
        if (token != null)
            yield return token;  // send to caller immediately
    }
}
```

**Explanation:** The key is `yield return` — it sends each token to the caller as soon as it arrives from the AI provider. The caller doesn't wait for the full response. `HttpCompletionOption.ResponseHeadersRead` tells the HTTP client to return as soon as headers arrive (not wait for the full body).

### Usage

```csharp
// Display tokens as they arrive
await foreach (var token in ai.Client("ollama").AskStreamAsync("Write a poem about coding"))
{
    Console.Write(token);  // appears word by word
}
Console.WriteLine();  // newline at the end

// Collect into a full string
var fullResponse = "";
await foreach (var token in ai.Client("gemini").AskStreamAsync("Explain recursion"))
{
    fullResponse += token;
}

// Cancel mid-stream
var cts = new CancellationTokenSource();
await foreach (var token in ai.Client("ollama").AskStreamAsync("Write a novel", cts.Token))
{
    Console.Write(token);
    if (fullResponse.Length > 500)
        cts.Cancel();  // stop after 500 chars
}
```

## The Test Code

```csharp
public class Feature05_StreamingTests
{
    [Fact]
    public async Task AskStreamAsync_YieldsTokens()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>()))
            .Returns(GenerateTokens("Hello", " ", "world"));

        var tokens = new List<string>();
        await foreach (var token in mock.Object.AskStreamAsync("Write something"))
            tokens.Add(token);

        Assert.Equal(3, tokens.Count);
        Assert.Equal("Hello", tokens[0]);
        Assert.Equal(" ", tokens[1]);
        Assert.Equal("world", tokens[2]);
    }
```

**Explanation:** We mock the stream to return 3 tokens. The test collects them all and verifies each one arrived in order. This proves the `await foreach` pattern works correctly with the extension method.

```csharp
    [Fact]
    public async Task AskStreamAsync_EmptyStream_YieldsNothing()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>()))
            .Returns(GenerateTokens());  // empty

        var tokens = new List<string>();
        await foreach (var token in mock.Object.AskStreamAsync("test"))
            tokens.Add(token);

        Assert.Empty(tokens);
    }
```

**Explanation:** Edge case — if the AI returns nothing, the stream simply ends with zero tokens. No exceptions, no hanging.

```csharp
    [Fact]
    public async Task AskStreamAsync_CancellationRespected()
    {
        var cts = new CancellationTokenSource();
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(/* ... */))
            .Returns((string _, string _, string _, List<string> _, string? _, CancellationToken ct) =>
                GenerateTokensWithCancellation(ct, "a", "b", "c", "d", "e"));

        var tokens = new List<string>();
        try
        {
            await foreach (var token in mock.Object.AskStreamAsync("test", cts.Token))
            {
                tokens.Add(token);
                if (tokens.Count == 2) cts.Cancel();  // cancel after 2 tokens
            }
        }
        catch (OperationCanceledException) { }

        Assert.Equal(2, tokens.Count);
    }
```

**Explanation:** This test proves cancellation works. We cancel after receiving 2 tokens (out of 5 available). The stream stops, and we only got 2 tokens. The `OperationCanceledException` is caught gracefully.

```csharp
    [Fact]
    public async Task AskStreamAsync_ConcatenatedTokens_FormFullResponse()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(/* ... */))
            .Returns(GenerateTokens("The ", "answer ", "is ", "42."));

        var full = "";
        await foreach (var token in mock.Object.AskStreamAsync("What is the answer?"))
            full += token;

        Assert.Equal("The answer is 42.", full);
    }

    // Helper: creates an async enumerable from params
    private static async IAsyncEnumerable<string> GenerateTokens(params string[] tokens)
    {
        foreach (var token in tokens)
        {
            await Task.CompletedTask;
            yield return token;
        }
    }
```

**Explanation:** Concatenating all tokens gives you the full response — same as what `AskAsync` would return. The helper method `GenerateTokens` creates a fake async stream for testing.

## Summary

In this chapter, you learned:

- **Streaming** delivers AI responses token-by-token in real-time using `IAsyncEnumerable<string>`
- Use `await foreach` to consume tokens as they arrive
- `AskStreamAsync` is the simple one-liner for streaming
- **Cancellation** is supported via `CancellationToken` — stop the stream anytime
- Empty streams are handled gracefully (no exceptions)
- Concatenating all tokens gives you the same result as a non-streaming call
- Streaming is essential for **responsive UIs** where users expect to see output immediately

---


# Chapter 6: RAG (Retrieval-Augmented Generation)

## What Is This Feature?

AI models have a knowledge cutoff — they only know what they were trained on. **RAG** fixes this by retrieving relevant information from your own data and injecting it into the prompt before the AI answers.

Here's the flow:
1. User asks a question
2. AiLib searches your stored knowledge for relevant context
3. That context is added to the prompt: "Here's some background: [context]. Now answer: [question]"
4. The AI answers using both its training AND your specific data

Think of it like an open-book exam: the AI can look up answers in your notes before responding.

## How It Works in AiLib

### BM25 Keyword Search

```csharp
// HybridSearch.cs — BM25 keyword scoring
public class Bm25Index
{
    private readonly Dictionary<string, DocumentStats> _docs = new();
    private readonly Dictionary<string, int> _docFreq = new();

    public void AddOrUpdate(string id, string text)
    {
        var tokens = Tokenize(text);
        var termFreqs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in tokens)
            termFreqs[token] = termFreqs.GetValueOrDefault(token) + 1;
        _docs[id] = new DocumentStats(id, termFreqs, tokens.Length);
        // ... update document frequencies
    }

    public List<(string id, double score)> Search(string query, int topK = 10, HashSet<string>? filterIds = null)
    {
        var queryTokens = Tokenize(query);
        // For each document, calculate BM25 score based on term frequency,
        // inverse document frequency, and document length normalization
        // Return top-K results sorted by score
    }
}
```

**Explanation:** BM25 is a classic search algorithm (used by Elasticsearch). It scores documents by how well their words match the query, penalizing common words and rewarding rare matches. It's fast and doesn't need an AI model to run.

### Vector Similarity Search

```csharp
// VectorEmbeddings.cs — Cosine similarity search
public class VectorStore : IVectorStore
{
    private Dictionary<string, float[]> _vectors = new();

    public void Store(string id, float[] embedding) => _vectors[id] = embedding;

    public List<(string id, float similarity)> Search(float[] query, int topK = 5, HashSet<string>? filterIds = null)
    {
        var results = new List<(string id, float sim)>();
        foreach (var (id, vec) in _vectors)
        {
            if (filterIds != null && !filterIds.Contains(id)) continue;
            var sim = CosineSimilarity(query, vec);
            results.Add((id, sim));
        }
        return results.OrderByDescending(r => r.sim).Take(topK).ToList();
    }

    public static float CosineSimilarity(float[] a, float[] b)
    {
        float dot = 0f, normA = 0f, normB = 0f;
        for (int i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }
        return dot / (MathF.Sqrt(normA) * MathF.Sqrt(normB));
    }
}
```

**Explanation:** Vector search converts text into numbers (embeddings) and finds documents that are "close" in meaning — even if they use different words. "Car broke down" would match "vehicle malfunction" because they're semantically similar. Cosine similarity measures the angle between two vectors (1.0 = identical, 0 = unrelated, -1 = opposite).

### Hybrid Search (RRF Fusion)

```csharp
// HybridSearch.cs — Combines BM25 + Vector search
public class HybridSearcher
{
    private readonly Bm25Index _bm25;
    private readonly IVectorStore? _vectorStore;
    private readonly IEmbeddingProvider? _embedder;

    public float KeywordWeight { get; set; } = 0.4f;   // 40% keyword
    public float SemanticWeight { get; set; } = 0.6f;   // 60% semantic

    public List<(string id, double score)> Search(string query, int topK = 5, HashSet<string>? filterIds = null)
    {
        var bm25Results = _bm25.Search(query, topK * 3, filterIds);

        if (!HasVectorSearch)
            return bm25Results.Take(topK).ToList();

        var queryVec = _embedder!.EmbedAsync(query).GetAwaiter().GetResult();
        var vectorResults = _vectorStore!.Search(queryVec, topK * 3, filterIds);

        return FuseRRF(bm25Results, vectorResults, topK);
    }

    // Reciprocal Rank Fusion: combines two ranked lists
    List<(string id, double score)> FuseRRF(/* ... */)
    {
        // Score = keyword_weight * 1/(k+rank_bm25) + semantic_weight * 1/(k+rank_vec)
    }
}
```

**Explanation:** Hybrid search gets the best of both worlds — BM25 catches exact keyword matches, vector search catches semantic meaning. **Reciprocal Rank Fusion (RRF)** combines both ranked lists into one final ranking. A document that ranks high in both lists gets the best combined score.

### Usage

```csharp
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithMemoryDir("./ai_data")  // enables RAG
    .Build();

// RAG happens automatically — previous good responses are retrieved
var answer = await ai.Client("gemini").AskAsync("Why is profile 12345 failing?");
// The AI sees relevant past answers as context before responding

// Disable RAG for a specific call
var raw = await ai.Client("gemini").WithoutRag().AskAsync("What is 2+2?");
```

## The Test Code

```csharp
public class Feature06_RagTests
{
    [Fact]
    public void Bm25_AddAndSearch_FindsRelevantDoc()
    {
        var index = new Bm25Index();
        index.AddOrUpdate("doc1", "HBase timeout error during profile sync");
        index.AddOrUpdate("doc2", "Redshift connection pool exhausted");
        index.AddOrUpdate("doc3", "Profile data mismatch between sources");

        var results = index.Search("HBase timeout", topK: 2);

        Assert.NotEmpty(results);
        Assert.Equal("doc1", results[0].id);
    }
```

**Explanation:** We index 3 documents and search for "HBase timeout". Doc1 is the best match because it contains both words. BM25 correctly ranks it first.

```csharp
    [Fact]
    public void VectorStore_CosineSimilarity_IdenticalVectors_Returns1()
    {
        var sim = VectorStore.CosineSimilarity([1f, 2f, 3f], [1f, 2f, 3f]);
        Assert.Equal(1f, sim, precision: 5);
    }

    [Fact]
    public void VectorStore_CosineSimilarity_OrthogonalVectors_Returns0()
    {
        var sim = VectorStore.CosineSimilarity([1f, 0f, 0f], [0f, 1f, 0f]);
        Assert.Equal(0f, sim, precision: 5);
    }
```

**Explanation:** Identical vectors have similarity 1.0 (perfect match). Orthogonal (perpendicular) vectors have similarity 0.0 (completely unrelated). These are the mathematical foundations of vector search.

```csharp
    [Fact]
    public void HybridSearcher_BM25Only_WhenNoVectorStore()
    {
        var bm25 = new Bm25Index();
        bm25.AddOrUpdate("doc1", "authentication failure login error");
        bm25.AddOrUpdate("doc2", "network timeout connection");

        var searcher = new HybridSearcher(bm25, null, null);

        Assert.False(searcher.HasVectorSearch);
        var results = searcher.Search("authentication error");
        Assert.NotEmpty(results);
        Assert.Equal("doc1", results[0].id);
    }
```

**Explanation:** If no embedding provider is configured, hybrid search gracefully falls back to BM25-only. It still works — just without semantic understanding.

```csharp
    [Fact]
    public void MemoryStore_FindSimilar_ReturnsMatchingEntries()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ailib_rag_{Guid.NewGuid():N}");
        try
        {
            var store = new AiMemoryStore(tempDir);
            store.Save(new AiMemoryEntry
            {
                Type = "error", PromptSummary = "timeout", Response = "Check network",
                Tags = ["timeout", "network"], Rating = 1
            });

            var results = store.FindSimilar("error", ["timeout", "network"], maxResults: 1);

            Assert.Single(results);
            Assert.Contains("network", results[0].Response);
        }
        finally { try { Directory.Delete(tempDir, true); } catch { } }
    }
```

**Explanation:** This tests the full RAG pipeline at the memory level. We save a past response tagged with "timeout" and "network", then search for similar entries. The memory store finds it by matching tags and type.

```csharp
    [Fact]
    public void WithoutRag_DisablesRag()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama").WithoutRag();

        Assert.False(client.UseRag);
    }
```

**Explanation:** Sometimes you want a raw LLM call without any context injection. `WithoutRag()` disables retrieval for that client.

## Summary

In this chapter, you learned:

- **RAG** augments AI responses with your own data — the AI gets relevant context before answering
- **BM25** finds documents by keyword matching (fast, no AI needed)
- **Vector search** finds documents by meaning using embeddings (semantic understanding)
- **Hybrid search** combines both using Reciprocal Rank Fusion for best results
- **Cosine similarity** measures how similar two vectors are (1=identical, 0=unrelated)
- RAG is **automatic** when memory is configured — past good responses become context for future calls
- `WithoutRag()` disables retrieval when you want a raw LLM call
- The system **gracefully degrades** — no vector store? Falls back to keyword search only

---


# Chapter 7: Agents (ReAct)

## What Is This Feature?

A regular AI call is one-shot: you ask, it answers. But what if the AI needs to look things up, call APIs, or perform multiple steps to solve a problem? That's what **Agents** do.

An agent follows the **ReAct** pattern (Reason + Act):
1. **Think** — reason about what to do next
2. **Act** — call a tool (database lookup, API call, calculation)
3. **Observe** — see the result
4. **Repeat** — until it has enough information to give a final answer

Think of it like a detective: they don't just guess the answer — they investigate, gather clues, and then conclude.

## How It Works in AiLib

### Tool Registry

```csharp
// AgentFramework.cs — Register tools the agent can use
public class ToolRegistry
{
    private readonly Dictionary<string, (ToolDefinition def, Func<Dictionary<string, string>, Task<string>> handler)> _tools = new();

    public void Register(string name, string description, Func<Dictionary<string, string>, Task<string>> handler)
    {
        var def = new ToolDefinition { Name = name, Description = description };
        _tools[name] = (def, handler);
    }

    public async Task<ToolResult> InvokeAsync(string name, Dictionary<string, string> args)
    {
        if (!_tools.TryGetValue(name, out var tool))
            return new ToolResult { ToolName = name, Success = false, Error = $"Unknown tool: {name}" };
        try
        {
            var output = await tool.handler(args);
            return new ToolResult { ToolName = name, Success = true, Output = output };
        }
        catch (Exception ex)
        {
            return new ToolResult { ToolName = name, Success = false, Error = ex.Message };
        }
    }

    /// <summary>Parse tool calls from LLM output.</summary>
    public static List<ToolCall> ParseToolCalls(string llmOutput)
    {
        // Finds <tool_call>{"name": "...", "arguments": {...}}</tool_call> in the text
        // Returns parsed ToolCall objects
    }
}
```

**Explanation:** The `ToolRegistry` is a dictionary of functions the AI can call. Each tool has a name, description (so the AI knows when to use it), and a handler function. `InvokeAsync` safely calls a tool and catches any exceptions. `ParseToolCalls` extracts tool invocations from the AI's text output.

### The ReAct Agent Loop

```csharp
// AgentFramework.cs — The agent execution loop
public class ReactAgent
{
    private readonly IAiClient _client;
    private readonly ToolRegistry _tools;
    private readonly int _maxSteps;

    public async Task<AgentResult> RunAsync(string goal, string context = "", CancellationToken ct = default)
    {
        var steps = new List<AgentStep>();
        var history = new StringBuilder();

        for (int i = 0; i < _maxSteps; i++)
        {
            // Ask the LLM what to do next
            var prompt = BuildSystemPrompt(goal, context) + "\n\n" + history;
            var response = await _client.GenerateAsync(prompt, "agent", ...);

            // Check for final answer
            var finalAnswer = ExtractFinalAnswer(response.Explanation);
            if (finalAnswer != null)
                return new AgentResult { Ok = true, FinalAnswer = finalAnswer, Steps = steps };

            // Check for tool calls
            var toolCalls = ToolRegistry.ParseToolCalls(response.Explanation);
            if (toolCalls.Count > 0)
            {
                foreach (var call in toolCalls)
                {
                    var result = await _tools.InvokeAsync(call.Name, call.Arguments);
                    // Add observation to history
                }
            }
        }

        // Max steps reached
        return new AgentResult { Ok = true, FinalAnswer = lastThought, Steps = steps };
    }
}
```

**Explanation:** The agent loops up to `maxSteps` times. Each iteration, it asks the LLM what to do. The LLM can either: (1) call a tool using `<tool_call>` tags, (2) give a final answer using `<final_answer>` tags, or (3) just think. The history of all steps is fed back to the LLM so it remembers what it already tried.

### Usage

```csharp
// Register tools
var tools = new ToolRegistry();
tools.Register("lookup_profile", "Look up a customer profile by ID",
    async args => await db.GetProfile(args["id"]));
tools.Register("check_status", "Check system status",
    async args => await monitoring.GetStatus(args["system"]));

// Create and run the agent
var agent = ai.CreateAgent(tools, maxSteps: 5, provider: "gemini");
var result = await agent.RunAsync("Find profile 12345 and explain why it's failing");

Console.WriteLine(result.FinalAnswer);
// "Profile 12345 is failing because the HBase sync is 3 hours behind.
//  The system status shows high latency on the ingestion pipeline."
```

## The Test Code

```csharp
public class Feature07_AgentTests
{
    [Fact]
    public async Task ToolRegistry_Register_And_Invoke()
    {
        var tools = new ToolRegistry();
        tools.Register("greet", "Greets a user", args => Task.FromResult($"Hello {args["name"]}!"));

        var result = await tools.InvokeAsync("greet", new() { ["name"] = "Alice" });

        Assert.True(result.Success);
        Assert.Equal("Hello Alice!", result.Output);
    }
```

**Explanation:** Register a simple tool and invoke it. The handler receives arguments as a dictionary and returns a string. This proves the basic tool registration and invocation works.

```csharp
    [Fact]
    public async Task ToolRegistry_UnknownTool_ReturnsError()
    {
        var tools = new ToolRegistry();
        var result = await tools.InvokeAsync("missing", new());

        Assert.False(result.Success);
        Assert.Contains("Unknown tool", result.Error);
    }
```

**Explanation:** If the AI tries to call a tool that doesn't exist, it gets a clear error message instead of a crash. The agent can then try a different approach.

```csharp
    [Fact]
    public void ParseToolCalls_SingleCall()
    {
        var output = "Let me look that up.\n<tool_call>{\"name\": \"lookup\", \"arguments\": {\"id\": \"123\"}}</tool_call>";

        var calls = ToolRegistry.ParseToolCalls(output);

        Assert.Single(calls);
        Assert.Equal("lookup", calls[0].Name);
        Assert.Equal("123", calls[0].Arguments["id"]);
    }
```

**Explanation:** The AI outputs natural text mixed with tool call tags. The parser extracts the JSON from within `<tool_call>` tags and returns structured `ToolCall` objects.

```csharp
    [Fact]
    public async Task ReactAgent_CallsTool_ThenAnswers()
    {
        var callCount = 0;
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(/* ... */))
            .ReturnsAsync(() =>
            {
                callCount++;
                if (callCount == 1)
                    return new AiResponse { Ok = true, Explanation = "I need to look this up.\n<tool_call>{\"name\": \"db\", \"arguments\": {\"id\": \"5\"}}</tool_call>" };
                return new AiResponse { Ok = true, Explanation = "<final_answer>Profile 5 is active.</final_answer>" };
            });

        var tools = new ToolRegistry();
        tools.Register("db", "Query database", args => Task.FromResult($"Profile {args["id"]}: active"));

        var agent = new ReactAgent(mock.Object, tools, maxSteps: 5);
        var result = await agent.RunAsync("Check profile 5");

        Assert.True(result.Ok);
        Assert.Equal("Profile 5 is active.", result.FinalAnswer);
        Assert.Equal(2, result.TotalSteps);
    }
```

**Explanation:** This simulates a full agent run: Step 1 — the AI calls the "db" tool. Step 2 — having seen the result, the AI gives a final answer. The test verifies the agent correctly orchestrates tool calls and extracts the final answer.

```csharp
    [Fact]
    public async Task ReactAgent_MaxSteps_StopsGracefully()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(/* ... */))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "Still thinking..." });

        var agent = new ReactAgent(mock.Object, new ToolRegistry(), maxSteps: 3);
        var result = await agent.RunAsync("Complex task");

        Assert.True(result.Ok);
        Assert.Equal(3, result.TotalSteps);
    }
```

**Explanation:** Safety net — if the AI never reaches a final answer, the agent stops after `maxSteps` and returns whatever it has. This prevents infinite loops.

## Summary

In this chapter, you learned:

- **Agents** solve multi-step problems by reasoning, calling tools, and observing results
- The **ReAct pattern** is: Think → Act → Observe → Repeat
- **ToolRegistry** holds functions the AI can call, with safe error handling
- Tool calls are embedded in AI output using `<tool_call>` XML tags
- The agent maintains a **history** so the AI remembers previous steps
- **maxSteps** prevents infinite loops — the agent always terminates
- Unknown tools and handler exceptions return errors (no crashes)
- `ParseToolCalls` gracefully skips malformed JSON

---


# Chapter 8: Guardrails

## What Is This Feature?

AI models can produce bad output — empty responses, apology filler ("I'm sorry, as an AI..."), excessively long text, or hallucinated information. **Guardrails** are validation rules that check every AI response before it reaches the user.

Think of it like a quality inspector on an assembly line: every product gets checked before shipping.

## How It Works in AiLib

```csharp
// OutputGuardrails.cs
public class OutputGuardrails
{
    private readonly List<GuardrailRule> _rules = [];

    public void AddRule(string name, Func<string, string, bool> validate, string failureMessage)
    {
        _rules.Add(new GuardrailRule { Name = name, Validate = validate, FailureMessage = failureMessage });
    }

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

    public static OutputGuardrails CreateDefaults()
    {
        var g = new OutputGuardrails();
        g.AddRule("no-empty", (_, r) => !string.IsNullOrWhiteSpace(r) && r.Length > 10, "Response is empty or too short.");
        g.AddRule("no-apology-filler", (_, r) => !r.ToLowerInvariant().StartsWith("i apologize") && !r.Contains("as an ai"), "Response contains filler text.");
        g.AddRule("reasonable-length", (_, r) => r.Length < 3000, "Response is excessively long.");
        return g;
    }
}
```

**Explanation:** Each rule is a function that takes the prompt and response, returning `true` if valid. `Validate` runs all rules and collects violations. `CreateDefaults` provides sensible out-of-the-box rules.

### Usage

```csharp
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithGuardrails(g =>
    {
        g.AddRule("no-code", (_, r) => !r.Contains("```"), "No code blocks allowed");
        g.AddRule("max-sentences", (_, r) => r.Split('.').Length <= 5, "Keep it under 5 sentences");
    })
    .Build();
```

## The Test Code

```csharp
    [Fact]
    public void Defaults_FailApologyFiller()
    {
        var g = OutputGuardrails.CreateDefaults();
        var result = g.Validate("prompt", "I apologize, but as an AI I cannot help with that.");

        Assert.False(result.Passed);
        Assert.Contains(result.Violations, v => v.Contains("filler"));
    }

    [Fact]
    public void AddRule_MultipleRules_AllChecked()
    {
        var g = new OutputGuardrails();
        g.AddRule("rule1", (_, r) => r.Length > 5, "Too short");
        g.AddRule("rule2", (_, r) => !r.Contains("bad"), "Contains bad word");

        var result = g.Validate("", "bad");

        Assert.False(result.Passed);
        Assert.Equal(2, result.Violations.Count);
    }
```

**Explanation:** The first test proves default rules catch AI apology filler. The second shows multiple rules are all evaluated — a response can fail multiple rules simultaneously.

## Summary

- **Guardrails** validate AI responses against rules before delivery
- Rules receive both prompt and response — enabling context-aware validation
- Default rules catch empty responses, apology filler, and excessive length
- Custom rules can enforce any business logic
- Multiple violations are collected (not short-circuited)

---

# Chapter 9: PII Detection & Redaction

## What Is This Feature?

AI models can accidentally include personal information in their responses — Social Security numbers, email addresses, phone numbers, credit cards. **PII Detection & Redaction** scans text for these patterns and either blocks or replaces them.

Think of it like a privacy filter that blacks out sensitive information before anyone sees it.

## How It Works in AiLib

```csharp
// PiiRedactor.cs
public static class PiiRedactor
{
    private static readonly (string name, Regex pattern, string replacement)[] Patterns =
    [
        ("SSN", new Regex(@"\b\d{3}-\d{2}-\d{4}\b"), "[SSN]"),
        ("Email", new Regex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Z|a-z]{2,}\b"), "[EMAIL]"),
        ("Phone", new Regex(@"\b(?:\+?1[-.\s]?)?\(?\d{3}\)?[-.\s]?\d{3}[-.\s]?\d{4}\b"), "[PHONE]"),
        ("CreditCard", new Regex(@"\b(?:\d{4}[-\s]?){3}\d{4}\b"), "[CREDIT_CARD]"),
    ];

    public static List<(string type, string match)> Detect(string text) { /* find all PII */ }
    public static bool ContainsPii(string text) { /* quick check */ }
    public static string Redact(string text) { /* replace PII with placeholders */ }
}
```

**Explanation:** Regex patterns match common PII formats. `Detect` returns what was found, `ContainsPii` is a fast boolean check, and `Redact` replaces matches with safe placeholders like `[SSN]`.

### Guardrail Integration

```csharp
// Two modes:
guardrails.AddPiiRule();      // Block ANY PII in responses
guardrails.AddPiiLeakRule();  // Block only HALLUCINATED PII (allow echoed PII from prompt)
```

## The Test Code

```csharp
    [Fact]
    public void Redact_MultipleTypes()
    {
        var result = PiiRedactor.Redact("SSN: 123-45-6789, email: a@b.com");
        Assert.Contains("[SSN]", result);
        Assert.Contains("[EMAIL]", result);
    }

    [Fact]
    public void AddPiiLeakRule_AllowsEchoedPii()
    {
        var g = new OutputGuardrails();
        g.AddPiiLeakRule();
        var result = g.Validate("Explain error for user@example.com", "The user user@example.com has a sync issue.");
        Assert.True(result.Passed);  // PII was in the prompt, so echoing is OK
    }

    [Fact]
    public void AddPiiLeakRule_BlocksHallucinatedPii()
    {
        var g = new OutputGuardrails();
        g.AddPiiLeakRule();
        var result = g.Validate("Explain the error", "Contact admin@internal.corp for help.");
        Assert.False(result.Passed);  // PII was NOT in the prompt — hallucinated!
    }
```

**Explanation:** `AddPiiLeakRule` is smart — it allows the AI to reference PII that the user already provided, but blocks PII the AI invented (hallucinated).

## Summary

- **PiiRedactor** detects SSNs, emails, phones, credit cards, IPs, and dates of birth
- `Redact` replaces PII with safe placeholders (`[SSN]`, `[EMAIL]`, etc.)
- **AddPiiRule** blocks all PII in responses (strict mode)
- **AddPiiLeakRule** only blocks hallucinated PII (allows echoed PII from the prompt)
- All operations handle empty input gracefully

---

# Chapter 10: Document Ingestion

## What Is This Feature?

RAG needs data to retrieve from. **Document Ingestion** is how you feed your knowledge into the system — load files, chunk them into pieces, embed them as vectors, and store them for retrieval.

Think of it like building a library: you take books, break them into index cards, and file them so they can be found later.

## How It Works in AiLib

```csharp
// DocumentLoader.cs
public class FileDocumentLoader : IDocumentLoader
{
    private readonly string[] _extensions;

    public FileDocumentLoader(params string[] extensions)
    {
        _extensions = extensions.Length > 0 ? extensions : [".txt", ".md", ".csv", ".json", ".log"];
    }

    public Task<List<LoadedDocument>> LoadAsync(string source, CancellationToken ct = default)
    {
        var docs = new List<LoadedDocument>();
        if (File.Exists(source))
            docs.Add(LoadFile(source));
        else if (Directory.Exists(source))
        {
            foreach (var file in Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories))
                if (_extensions.Any(ext => file.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                    docs.Add(LoadFile(file));
        }
        return Task.FromResult(docs);
    }
}

public class LoadedDocument
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Text { get; set; } = "";
    public string Source { get; set; } = "";
    public Dictionary<string, string> Metadata { get; set; } = new();
}
```

**Explanation:** `FileDocumentLoader` recursively loads text files from a directory, filtering by extension. Each file becomes a `LoadedDocument` with auto-generated ID, text content, source path, and metadata.

### Usage

```csharp
await ai.IngestFilesAsync("./knowledge_base");       // Load from directory
await ai.IngestUrlAsync("https://docs.example.com"); // Load from URL
```

## The Test Code

```csharp
    [Fact]
    public async Task FileLoader_LoadsDirectory_DefaultExtensions()
    {
        File.WriteAllText(Path.Combine(_tempDir, "a.txt"), "Text file");
        File.WriteAllText(Path.Combine(_tempDir, "b.md"), "Markdown file");
        File.WriteAllText(Path.Combine(_tempDir, "c.exe"), "Binary ignored");

        var loader = new FileDocumentLoader();
        var docs = await loader.LoadAsync(_tempDir);

        Assert.Equal(2, docs.Count);  // .exe is excluded
        Assert.DoesNotContain(docs, d => d.Text == "Binary ignored");
    }
```

**Explanation:** The loader only picks up supported file types. Binary files like `.exe` are automatically excluded.

## Summary

- **FileDocumentLoader** loads text files recursively with configurable extensions
- **UrlDocumentLoader** fetches and strips HTML from web pages
- Each document gets an auto-generated ID and metadata (filename, extension, directory)
- `IngestAsync` chunks, embeds, and stores documents for RAG retrieval
- Non-existent paths return empty lists (no exceptions)

---

# Chapter 11: Pluggable Memory Storage

## What Is This Feature?

By default, AiLib stores AI memory (past responses, ratings, knowledge base) in JSON files. But in production, you might want SQLite, Redis, or PostgreSQL. **Pluggable Memory** lets you swap the storage backend without changing any other code.

Think of it like USB: the same interface, different devices plugged in.

## How It Works in AiLib

```csharp
// MemoryStoreBase.cs — Implement 4 methods, get everything else free
public abstract class MemoryStoreBase : IAiMemoryStore
{
    protected abstract List<AiMemoryEntry> LoadEntries();
    protected abstract void PersistEntries(List<AiMemoryEntry> entries);
    protected abstract string LoadKnowledgeBase();
    protected abstract void PersistKnowledgeBase(string kb);

    // All the complex logic (dedup, scoring, BM25, curated examples)
    // is handled by the base class — you just implement storage
    public void Save(AiMemoryEntry entry) { /* dedup + persist */ }
    public List<AiMemoryEntry> FindSimilar(string type, List<string> tags, int maxResults) { /* scoring */ }
    // ... 10+ other methods implemented for you
}
```

**Explanation:** You only implement 4 methods (load/save entries, load/save knowledge base). The base class handles all the complex logic — deduplication, scoring, BM25 indexing, curated examples, usage stats.

### Usage

```csharp
// Custom SQLite backend
public class SqliteMemoryStore : MemoryStoreBase
{
    protected override List<AiMemoryEntry> LoadEntries() => db.Query<AiMemoryEntry>("SELECT * FROM entries");
    protected override void PersistEntries(List<AiMemoryEntry> entries) => db.BulkUpsert(entries);
    protected override string LoadKnowledgeBase() => db.GetValue("kb") ?? "";
    protected override void PersistKnowledgeBase(string kb) => db.SetValue("kb", kb);
}

var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithMemoryStore(new SqliteMemoryStore("data.db"))
    .Build();
```

## The Test Code

```csharp
    [Fact]
    public void CustomStore_FindSimilar_MatchesByTags()
    {
        var store = new InMemoryTestStore();
        store.Save(new AiMemoryEntry { Type = "err", Response = "timeout fix", Tags = ["timeout", "network"], Rating = 1 });
        store.Save(new AiMemoryEntry { Type = "err", Response = "auth fix", Tags = ["auth"], Rating = 1 });

        var results = store.FindSimilar("err", ["timeout"], maxResults: 1);

        Assert.Single(results);
        Assert.Equal("timeout fix", results[0].Response);
    }

    // The test implementation — just 4 lines of real code
    private class InMemoryTestStore : MemoryStoreBase
    {
        private List<AiMemoryEntry> _entries = [];
        private string _kb = "";
        protected override List<AiMemoryEntry> LoadEntries() => _entries;
        protected override void PersistEntries(List<AiMemoryEntry> entries) => _entries = entries;
        protected override string LoadKnowledgeBase() => _kb;
        protected override void PersistKnowledgeBase(string kb) => _kb = kb;
    }
```

**Explanation:** The test creates a minimal in-memory implementation (4 one-liners) and proves all the complex features (FindSimilar, dedup, rating) work through the base class.

## Summary

- **MemoryStoreBase** gives you all memory features by implementing just 4 methods
- **NullMemoryStore** is a no-op implementation (used when no memory is configured)
- **AiMemoryStore** is the built-in JSON file implementation
- `WithMemoryStore()` in the builder accepts any `IAiMemoryStore` implementation
- Deduplication, scoring, and BM25 indexing are handled by the base class

---


# Chapter 12: Pluggable Vector Store

## What Is This Feature?

Vector search needs somewhere to store embeddings (arrays of numbers representing text meaning). The default is an in-memory store that persists to disk. But for production with millions of documents, you need a dedicated vector database like Qdrant, Pinecone, or pgvector. **Pluggable Vector Store** lets you swap in any backend.

## How It Works in AiLib

```csharp
// VectorEmbeddings.cs — The interface
public interface IVectorStore
{
    int Count { get; }
    void Store(string id, float[] embedding);
    void Remove(string id);
    bool HasEmbedding(string id);
    List<(string id, float similarity)> Search(float[] query, int topK = 5, HashSet<string>? filterIds = null);
}

// Built-in implementation: in-memory with file persistence
public class VectorStore : IVectorStore
{
    private Dictionary<string, float[]> _vectors = new();

    public void Store(string id, float[] embedding) { _vectors[id] = embedding; Persist(); }

    public List<(string id, float similarity)> Search(float[] query, int topK = 5, HashSet<string>? filterIds = null)
    {
        return _vectors
            .Where(kvp => filterIds == null || filterIds.Contains(kvp.Key))
            .Select(kvp => (kvp.Key, CosineSimilarity(query, kvp.Value)))
            .OrderByDescending(x => x.Item2)
            .Take(topK)
            .ToList();
    }
}
```

**Explanation:** The `IVectorStore` interface has 5 methods. The built-in `VectorStore` uses a dictionary and brute-force cosine similarity. For production, implement the interface with your vector database's SDK.

### Usage

```csharp
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithVectorStore(new QdrantVectorStore("http://localhost:6333"))
    .Build();
```

## The Test Code

```csharp
    [Fact]
    public void VectorStore_Search_ReturnsSortedBySimilarity()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        store.Store("exact", [1f, 0f, 0f]);
        store.Store("close", [0.9f, 0.1f, 0f]);
        store.Store("far", [0f, 0f, 1f]);

        var results = store.Search([1f, 0f, 0f], topK: 3);

        Assert.Equal("exact", results[0].id);    // similarity = 1.0
        Assert.Equal("close", results[1].id);    // similarity ≈ 0.99
        Assert.Equal("far", results[2].id);      // similarity = 0.0
    }

    [Fact]
    public void CosineSimilarity_OppositeVectors_ReturnsNegative()
    {
        var sim = VectorStore.CosineSimilarity([1f, 0f], [-1f, 0f]);
        Assert.Equal(-1f, sim, precision: 5);
    }
```

**Explanation:** Results are sorted by similarity (highest first). Opposite vectors return -1.0, proving the math works for all cases.

## Summary

- **IVectorStore** is a 5-method interface for any vector database
- Built-in `VectorStore` uses in-memory cosine similarity with file persistence
- `Search` supports `topK` limiting and `filterIds` for scoped searches
- `WithVectorStore()` in the builder accepts any implementation
- Cosine similarity handles edge cases: zero vectors, different lengths, opposite vectors

---

# Chapter 13: Retry Policy

## What Is This Feature?

AI API calls can fail temporarily — rate limits (429), server overload (503), network blips. **Retry Policy** automatically retries failed calls with exponential backoff (waiting longer between each retry) so your app recovers without manual intervention.

Think of it like redialing a busy phone number — you wait a bit longer each time.

## How It Works in AiLib

```csharp
// RetryPolicy.cs
public class RetryPolicy
{
    public int MaxRetries { get; set; } = 2;
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(1);
    public double BackoffMultiplier { get; set; } = 2.0;
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(30);
    public bool Jitter { get; set; } = true;  // random variation to avoid thundering herd

    public static RetryPolicy None => new() { MaxRetries = 0 };
    public static RetryPolicy Default => new();
    public static RetryPolicy Aggressive => new() { MaxRetries = 4, InitialDelay = TimeSpan.FromMilliseconds(500) };
}

public static class RetryExecutor
{
    public static async Task<T> ExecuteAsync<T>(Func<Task<T>> action, RetryPolicy policy,
        Func<Exception, bool> isTransient, Action<string>? onLog = null, CancellationToken ct = default)
    {
        var delay = policy.InitialDelay;
        for (int attempt = 0; attempt <= policy.MaxRetries; attempt++)
        {
            try { return await action(); }
            catch (Exception ex) when (attempt < policy.MaxRetries && isTransient(ex))
            {
                onLog?.Invoke($"[Retry] Attempt {attempt + 1} failed, retrying in {delay.TotalMilliseconds}ms...");
                await Task.Delay(delay, ct);
                delay = TimeSpan.FromMilliseconds(delay.TotalMilliseconds * policy.BackoffMultiplier);
            }
        }
        throw lastException!;
    }

    public static bool IsTransientHttpError(Exception ex)
    {
        if (ex is HttpRequestException || ex is TaskCanceledException) return true;
        var msg = ex.Message.ToLowerInvariant();
        return msg.Contains("429") || msg.Contains("503") || msg.Contains("rate_limit");
    }
}
```

**Explanation:** `RetryExecutor` wraps any async function. If it throws a transient error, it waits (with exponential backoff) and tries again. Non-transient errors (like 401 Unauthorized) are thrown immediately — no point retrying those. Jitter adds randomness to prevent all clients retrying at the same instant.

## The Test Code

```csharp
    [Fact]
    public async Task ExecuteAsync_RetriesOnTransientError()
    {
        var count = 0;
        var result = await RetryExecutor.ExecuteAsync(
            () => { count++; if (count < 3) throw new HttpRequestException("503"); return Task.FromResult("recovered"); },
            new RetryPolicy { MaxRetries = 3, InitialDelay = TimeSpan.FromMilliseconds(1), Jitter = false },
            RetryExecutor.IsTransientHttpError);

        Assert.Equal("recovered", result);
        Assert.Equal(3, count);  // failed twice, succeeded on third try
    }

    [Fact]
    public async Task ExecuteAsync_DoesNotRetry_NonTransientError()
    {
        var count = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RetryExecutor.ExecuteAsync<string>(
                () => { count++; throw new InvalidOperationException("logic error"); },
                RetryPolicy.Default, RetryExecutor.IsTransientHttpError));

        Assert.Equal(1, count);  // only tried once — not transient
    }
```

**Explanation:** Transient errors (503) get retried. Non-transient errors (InvalidOperationException) fail immediately. The count proves exactly how many attempts were made.

## Summary

- **RetryPolicy** configures max retries, delays, backoff multiplier, and jitter
- Three presets: `None` (0 retries), `Default` (2 retries, 1s start), `Aggressive` (4 retries, 500ms start)
- **Exponential backoff**: 1s → 2s → 4s → 8s (doubles each time)
- **Jitter** prevents thundering herd (all clients retrying simultaneously)
- Only **transient errors** are retried (429, 503, timeouts, connection failures)
- Non-transient errors fail immediately

---

# Chapter 14: Automatic Provider Fallback

## What Is This Feature?

What if Gemini is down? Or you hit a rate limit? **Automatic Provider Fallback** tries alternative providers when the primary one fails. If Gemini returns a 429, it automatically tries Groq, then Ollama.

Think of it like having backup routes on a GPS — if the highway is blocked, take the side road.

## How It Works in AiLib

```csharp
// AiConfig.cs — Configure fallback chain
public class AiConfig
{
    public List<string> FallbackProviders { get; set; } = [];
}

// AiClient.cs — Fallback logic
async Task<AiResponse?> TryFallbackAsync(/* ... */)
{
    foreach (var fallbackProvider in _config.FallbackProviders)
    {
        if (fallbackProvider.Equals(_config.Provider, StringComparison.OrdinalIgnoreCase))
            continue;  // skip self
        try
        {
            var fallbackClient = _clientResolver(fallbackProvider);
            var result = await fallbackClient.GenerateAsync(originalPrompt, type, summary, tags, ...);
            if (result.Ok) return result;
        }
        catch { continue; }  // try next fallback
    }
    return null;
}
```

**Explanation:** When the primary provider fails with a fallback-eligible error (rate limit, timeout, 503), the client iterates through `FallbackProviders` in order. It skips itself (no point retrying the same provider) and tries each alternative until one succeeds.

### Usage

```csharp
config.Gemini.FallbackProviders = ["groq", "ollama"];
// If Gemini fails → try Groq → try Ollama
```

## The Test Code

```csharp
    [Fact]
    public async Task Fallback_SkipsSameProvider()
    {
        var resolvedProviders = new List<string>();
        var config = new AiConfig
        {
            Provider = "gemini",
            FallbackProviders = ["gemini", "groq"],  // gemini should be skipped
        };

        var client = new AiClient(config, new HttpClient(), clientResolver: provider =>
        {
            resolvedProviders.Add(provider);
            return fallbackMock.Object;
        });

        await client.GenerateAsync("test", "ask", "test", []);

        Assert.DoesNotContain("gemini", resolvedProviders);  // skipped self
    }
```

**Explanation:** Even if "gemini" is in the fallback list, it's skipped because it's the same as the primary provider that just failed.

## Summary

- **FallbackProviders** is an ordered list of alternative providers to try on failure
- The primary provider is automatically skipped in the fallback list
- Fallback triggers on: rate limits (429), server errors (503), timeouts, connection failures
- Each fallback attempt is independent — if one fails, try the next
- Empty fallback list means no fallback (errors returned directly)

---

# Chapter 15: Configuration Validation

## What Is This Feature?

Misconfigured API keys or missing URLs cause cryptic runtime errors. **Configuration Validation** checks your config at startup and fails fast with clear error messages — before any AI calls are made.

Think of it like a pre-flight checklist: catch problems on the ground, not in the air.

## How It Works in AiLib

```csharp
// ConfigValidator.cs
public static class ConfigValidator
{
    public static List<string> Validate(AiProviderConfig config, params string[] requiredProviders)
    {
        var errors = new List<string>();
        foreach (var provider in requiredProviders)
        {
            var cfg = config.GetConfig(provider);
            if (string.IsNullOrWhiteSpace(cfg.BaseUrl)) errors.Add($"[{provider}] BaseUrl is required.");
            if (string.IsNullOrWhiteSpace(cfg.Model)) errors.Add($"[{provider}] Model is required.");

            var needsKey = cfg.Provider is "openai" or "gemini" or "groq" or "cerebras" or "openrouter";
            if (needsKey && string.IsNullOrWhiteSpace(cfg.ApiKey))
                errors.Add($"[{provider}] ApiKey is required for provider '{cfg.Provider}'.");

            if (cfg.TimeoutSeconds <= 0) errors.Add($"[{provider}] TimeoutSeconds must be > 0.");
            if (cfg.MaxTokens <= 0) errors.Add($"[{provider}] MaxTokens must be > 0.");
        }
        return errors;
    }

    public static void ValidateOrThrow(AiProviderConfig config, params string[] requiredProviders)
    {
        var errors = Validate(config, requiredProviders);
        if (errors.Count > 0) throw new AiConfigException(errors);
    }
}
```

**Explanation:** `Validate` checks each required provider for missing URLs, models, API keys (cloud providers only), and invalid numeric values. `ValidateOrThrow` is the fail-fast version that throws with all errors collected.

### Usage

```csharp
// Fail fast at startup
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .RequireProviders("gemini", "groq")  // throws if either is misconfigured
    .Build();
```

## The Test Code

```csharp
    [Theory]
    [InlineData("gemini")]
    [InlineData("groq")]
    [InlineData("openai")]
    public void Validate_CloudProvider_MissingApiKey_Error(string provider)
    {
        var config = new AiProviderConfig();
        config.GetConfig(provider).ApiKey = "";

        var errors = ConfigValidator.Validate(config, provider);

        Assert.Contains(errors, e => e.Contains("ApiKey"));
    }

    [Fact]
    public void RequireProviders_ThrowsOnBuild_WhenInvalid()
    {
        var config = new AiProviderConfig();
        config.Gemini.ApiKey = "";

        Assert.Throws<AiConfigException>(() =>
            new AiServiceBuilder().WithConfig(config).RequireProviders("gemini").Build());
    }
```

**Explanation:** Cloud providers (Gemini, Groq, OpenAI) require API keys. The test proves validation catches missing keys. The builder test proves `RequireProviders` integrates validation into the build step.

## Summary

- **ConfigValidator** checks URLs, models, API keys, timeouts, and token limits
- Cloud providers require API keys; local providers (Ollama) don't
- `ValidateOrThrow` fails fast with all errors in one exception
- `RequireProviders` on the builder validates at build time
- **AiConfigException** contains a list of all validation errors for easy debugging

---


# Chapter 16: OpenTelemetry Tracing

## What Is This Feature?

In production, you need to know: How long did that AI call take? Was it cached? Which provider was used? **OpenTelemetry Tracing** automatically creates spans (timing records) for every AI operation — generation, streaming, embedding, RAG retrieval, and agent steps.

Think of it like a flight recorder: it silently records everything so you can investigate later.

## How It Works in AiLib

```csharp
// AiTelemetry.cs
public static class AiTelemetry
{
    public const string SourceName = "AiLib";
    internal static readonly ActivitySource Source = new(SourceName, "1.0.0");

    internal static Activity? StartGenerate(string provider, string model, string type)
    {
        var activity = Source.StartActivity("ai.generate", ActivityKind.Client);
        activity?.SetTag("ai.provider", provider);
        activity?.SetTag("ai.model", model);
        activity?.SetTag("ai.type", type);
        return activity;
    }

    internal static void RecordCompletion(Activity? activity, int promptChars, int responseChars, bool cached)
    {
        activity?.SetTag("ai.prompt_chars", promptChars);
        activity?.SetTag("ai.response_chars", responseChars);
        activity?.SetTag("ai.cached", cached);
    }

    internal static void RecordError(Activity? activity, Exception ex)
    {
        activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
        activity?.SetTag("ai.error", ex.GetType().Name);
    }
}
```

**Explanation:** `ActivitySource` is .NET's built-in tracing API (compatible with OpenTelemetry). Each method creates a span with relevant tags. Spans are only created when a listener is registered — zero overhead otherwise. The `?.` operator means if no listener is active, everything is a no-op.

### Usage

```csharp
// Register in ASP.NET Core
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddSource(AiTelemetry.SourceName));

// Spans created automatically:
//   ai.generate  — LLM calls (provider, model, type, cached, prompt/response chars)
//   ai.stream    — streaming calls
//   ai.embed     — embedding generation
//   ai.rag.retrieve — RAG retrieval
//   ai.agent.step   — agent tool calls
```

## The Test Code

```csharp
public class Feature16_OpenTelemetryTests : IDisposable
{
    private readonly ActivityListener _listener;

    public Feature16_OpenTelemetryTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AiTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity => _activities.Add(activity)
        };
        ActivitySource.AddActivityListener(_listener);
    }

    [Fact]
    public void StartGenerate_CreatesActivity_WithTags()
    {
        using var activity = AiTelemetry.StartGenerate("gemini", "gemini-flash", "explain");

        Assert.NotNull(activity);
        Assert.Equal("ai.generate", activity!.OperationName);
        Assert.Equal("gemini", activity.GetTagItem("ai.provider"));
        Assert.Equal("gemini-flash", activity.GetTagItem("ai.model"));
    }

    [Fact]
    public void RecordError_SetsErrorStatus()
    {
        using var activity = AiTelemetry.StartGenerate("test", "model", "type");
        AiTelemetry.RecordError(activity, new HttpRequestException("connection refused"));

        Assert.Equal(ActivityStatusCode.Error, activity!.Status);
        Assert.Equal("HttpRequestException", activity.GetTagItem("ai.error"));
    }
```

**Explanation:** The test registers an `ActivityListener` to capture spans. It then verifies that `StartGenerate` creates an activity with the correct operation name and tags. The error test proves failures are properly recorded with status and exception type.

## Summary

- **AiTelemetry** creates OpenTelemetry-compatible spans for all AI operations
- Five span types: generate, stream, embed, rag.retrieve, agent.step
- Tags include provider, model, type, prompt/response size, and cache status
- **Zero overhead** when no listener is registered (null-conditional operators)
- Errors are recorded with status code and exception type
- Register with `AddSource(AiTelemetry.SourceName)` in your OpenTelemetry setup

---

# Chapter 17: ILogger Integration

## What Is This Feature?

.NET applications use `ILogger` for structured logging. **ILogger Integration** bridges AiLib's internal logging to your application's logging pipeline — so AI events appear in your existing logs alongside everything else.

## How It Works in AiLib

```csharp
// AiLoggerExtensions.cs
public static class AiLoggerExtensions
{
    public static AiServiceBuilder WithLogger(this AiServiceBuilder builder, ILogger logger)
    {
        builder.WithLogging(msg => logger.LogInformation("{AiLibMessage}", msg));
        builder.WithErrorHandler(msg => logger.LogError("{AiLibError}", msg));
        return builder;
    }

    public static AiServiceBuilder WithLoggerFactory(this AiServiceBuilder builder, ILoggerFactory factory)
    {
        return builder.WithLogger(factory.CreateLogger("AiLib"));
    }
}
```

**Explanation:** `WithLogger` bridges AiLib's two logging channels (info and error) to an `ILogger`. `WithLoggerFactory` creates a category-specific logger named "AiLib" — so you can filter AI logs separately in your log viewer.

### Usage

```csharp
// Option 1: Direct ILogger
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithLogger(loggerFactory.CreateLogger("AiLib"))
    .Build();

// Option 2: ILoggerFactory (auto-creates category)
builder.Services.AddAiLib(config, "./ai_data", b =>
{
    b.WithLoggerFactory(loggerFactory);
});
```

## The Test Code

```csharp
    [Fact]
    public void WithLoggerFactory_CreatesLogger()
    {
        var mockLogger = new Mock<ILogger>();
        var mockFactory = new Mock<ILoggerFactory>();
        mockFactory.Setup(f => f.CreateLogger("AiLib")).Returns(mockLogger.Object);

        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithLoggerFactory(mockFactory.Object)
            .Build();

        Assert.NotNull(ai);
        mockFactory.Verify(f => f.CreateLogger("AiLib"), Times.Once);
    }
```

**Explanation:** Using Moq, we verify that `WithLoggerFactory` actually calls `CreateLogger("AiLib")` on the factory. This proves the integration is wired correctly.

## Summary

- **WithLogger** bridges AiLib logging to any `ILogger` instance
- **WithLoggerFactory** creates a category-specific logger ("AiLib")
- Info messages and errors go to separate log levels (Information vs Error)
- Works with any logging provider (Serilog, NLog, Console, Application Insights)

---

# Chapter 18: Cost Tracking

## What Is This Feature?

AI API calls cost money. **Cost Tracking** monitors token usage per provider and estimates costs in USD based on known pricing. You can see exactly how much each provider is costing you.

Think of it like a utility meter: it tracks consumption so you know what to expect on the bill.

## How It Works in AiLib

```csharp
// CostTracker.cs
public class CostTracker
{
    private readonly ConcurrentDictionary<string, ProviderCost> _costs = new();
    private readonly Dictionary<string, ProviderPricing> _pricing;

    public CostTracker()
    {
        _pricing = new Dictionary<string, ProviderPricing>(StringComparer.OrdinalIgnoreCase)
        {
            ["ollama"] = new() { InputPer1M = 0, OutputPer1M = 0 },       // free
            ["gemini"] = new() { InputPer1M = 0, OutputPer1M = 0 },       // free tier
            ["openai"] = new() { InputPer1M = 0.15, OutputPer1M = 0.60 }, // paid
        };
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

    public double TotalCostUsd => _costs.Values.Sum(c => c.EstimatedCostUsd);
    public void Reset() => _costs.Clear();
}
```

**Explanation:** Each `RecordUsage` call accumulates tokens and recalculates cost. Pricing is per-million-tokens. Free providers (Ollama, Gemini free tier) have zero pricing. `TotalCostUsd` sums across all providers.

### Usage

```csharp
ai.Costs.RecordUsage("openai", inputTokens: 1000, outputTokens: 500);
Console.WriteLine($"Total cost: ${ai.Costs.TotalCostUsd:F4}");
Console.WriteLine($"OpenAI calls: {ai.Costs.GetCost("openai")?.Calls}");

// Custom pricing for new providers
ai.Costs.SetPricing("vllm", inputPer1M: 0.05, outputPer1M: 0.10);
```

## The Test Code

```csharp
    [Fact]
    public void OpenAI_CostCalculation_Correct()
    {
        var tracker = new CostTracker();
        tracker.RecordUsage("openai", 1_000_000, 1_000_000);

        var cost = tracker.GetCost("openai")!;

        Assert.Equal(0.75, cost.EstimatedCostUsd, precision: 2); // $0.15 input + $0.60 output
    }

    [Theory]
    [InlineData("ollama")]
    [InlineData("groq")]
    [InlineData("gemini")]
    public void FreeTier_ZeroCost(string provider)
    {
        var tracker = new CostTracker();
        tracker.RecordUsage(provider, 1_000_000, 1_000_000);
        Assert.Equal(0, tracker.GetCost(provider)!.EstimatedCostUsd);
    }
```

**Explanation:** The OpenAI test verifies exact cost math: 1M input tokens × $0.15/1M + 1M output tokens × $0.60/1M = $0.75. The free tier test confirms local/free providers always show zero cost.

## Summary

- **CostTracker** accumulates token usage and estimates USD cost per provider
- Built-in pricing for 7 providers (free and paid tiers)
- `SetPricing` lets you add custom pricing for new providers
- `TotalCostUsd` gives you the total across all providers
- `Reset()` clears all tracking (useful for per-session cost monitoring)
- Thread-safe via `ConcurrentDictionary`

---

# Chapter 19: Conversation Management

## What Is This Feature?

AI conversations need memory across messages. **Conversation Management** maintains session state — who said what, when — so the AI can reference earlier messages and maintain context.

Think of it like a chat thread: each message builds on the previous ones.

## How It Works in AiLib

```csharp
// ConversationStore.cs
public class ConversationStore
{
    private readonly ConcurrentDictionary<string, ConversationSession> _sessions = new();
    private readonly int _maxMessages;
    private readonly TimeSpan _sessionTimeout;

    public void AddMessage(string sessionId, string role, string content)
    {
        var session = GetOrCreate(sessionId);
        session.Messages.Add(new ConversationMessage { Role = role, Content = content });
        session.LastActivity = DateTime.UtcNow;

        // Trim old messages if over limit
        if (session.Messages.Count > _maxMessages)
            session.Messages = session.Messages.Skip(session.Messages.Count - _maxMessages).ToList();
    }

    public string BuildContext(string sessionId, int lastN = 8)
    {
        if (!_sessions.TryGetValue(sessionId, out var session)) return "";
        var recent = session.Messages.TakeLast(lastN);
        var sb = new StringBuilder();
        foreach (var msg in recent)
            sb.AppendLine($"{msg.Role}: {(msg.Content.Length > 200 ? msg.Content[..200] + "..." : msg.Content)}");
        return sb.ToString();
    }
}
```

**Explanation:** Sessions are identified by ID. Messages are stored in order with role ("user" or "assistant") and content. `BuildContext` formats recent history for injection into prompts. Old messages are automatically trimmed when the limit is reached. Expired sessions are cleaned up.

### Usage

```csharp
ai.Conversations.AddMessage("session-123", "user", "What is HBase?");
ai.Conversations.AddMessage("session-123", "assistant", "HBase is a NoSQL database.");
ai.Conversations.AddMessage("session-123", "user", "How does it handle failures?");

// Build context for the next AI call
var history = ai.Conversations.BuildContext("session-123");
// "user: What is HBase?\nassistant: HBase is a NoSQL database.\nuser: How does it handle failures?"
```

## The Test Code

```csharp
    [Fact]
    public void Messages_TrimmedAtMax()
    {
        var store = new ConversationStore(maxMessagesPerSession: 3);
        store.AddMessage("s1", "user", "msg1");
        store.AddMessage("s1", "assistant", "msg2");
        store.AddMessage("s1", "user", "msg3");
        store.AddMessage("s1", "assistant", "msg4");

        var session = store.GetSession("s1");

        Assert.Equal(3, session!.Messages.Count);
        Assert.Equal("msg2", session.Messages[0].Content); // msg1 was trimmed
    }

    [Fact]
    public void BuildContext_TruncatesLongMessages()
    {
        var store = new ConversationStore();
        store.AddMessage("s1", "user", new string('x', 300));

        var context = store.BuildContext("s1");

        Assert.Contains("...", context);
        Assert.True(context.Length < 300);
    }
```

**Explanation:** The first test proves old messages are dropped when the limit is reached (FIFO). The second proves long messages are truncated in the context output to keep prompts manageable.

## Summary

- **ConversationStore** maintains chat sessions with message history
- Messages are trimmed at a configurable maximum (default 50)
- `BuildContext` formats recent history for prompt injection (truncates long messages)
- Sessions expire after a configurable timeout (default 2 hours)
- Thread-safe via `ConcurrentDictionary`
- `GetActiveSessions()` returns non-expired sessions for monitoring

---


# Chapter 20: JSON Serializer Choice

## What Is This Feature?

AiLib uses JSON for API communication and data persistence. By default it uses Newtonsoft.Json, but you might prefer System.Text.Json (lighter, built into .NET) or a custom serializer. **JSON Serializer Choice** lets you swap the serializer at runtime with a single line.

Think of it like choosing between different engines for the same car — same interface, different performance characteristics.

## How It Works in AiLib

```csharp
// AiJson.cs
public static class AiJson
{
    private static IAiJsonSerializer _serializer = new NewtonsoftSerializer();

    public static void UseSystemTextJson() => _serializer = new SystemTextJsonSerializer();
    public static void UseNewtonsoft() => _serializer = new NewtonsoftSerializer();
    public static void SetSerializer(IAiJsonSerializer serializer) => _serializer = serializer;

    public static string Serialize(object obj) => _serializer.Serialize(obj);
    public static T? Deserialize<T>(string json) => _serializer.Deserialize<T>(json);
}

public interface IAiJsonSerializer
{
    string Serialize(object obj);
    T? Deserialize<T>(string json);
}

internal class SystemTextJsonSerializer : IAiJsonSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string Serialize(object obj) => System.Text.Json.JsonSerializer.Serialize(obj, Options);
    public T? Deserialize<T>(string json) => System.Text.Json.JsonSerializer.Deserialize<T>(json, Options);
}
```

**Explanation:** `AiJson` is a static facade over the serializer. You switch implementations with one call. `IAiJsonSerializer` is the contract — implement it for any custom serializer (MessagePack, protobuf-to-JSON, etc.). System.Text.Json is configured with case-insensitive deserialization and camelCase output.

### Usage

```csharp
// Switch to System.Text.Json (lighter, no Newtonsoft dependency)
AiJson.UseSystemTextJson();

// Or back to Newtonsoft (default)
AiJson.UseNewtonsoft();

// Or fully custom
AiJson.SetSerializer(new MyCustomSerializer());
```

## The Test Code

```csharp
public class Feature20_JsonSerializerTests : IDisposable
{
    public void Dispose() => AiJson.UseNewtonsoft(); // reset after each test

    [Fact]
    public void SystemTextJson_RoundTrip()
    {
        AiJson.UseSystemTextJson();
        var original = new TestDto { Name = "roundtrip", Count = 123 };

        var json = AiJson.Serialize(original);
        var back = AiJson.Deserialize<TestDto>(json);

        Assert.Equal(original.Name, back!.Name);
        Assert.Equal(original.Count, back.Count);
    }

    [Fact]
    public void SwitchAtRuntime_Works()
    {
        AiJson.UseNewtonsoft();
        var json1 = AiJson.Serialize(new { x = 1 });

        AiJson.UseSystemTextJson();
        var json2 = AiJson.Serialize(new { x = 1 });

        Assert.Contains("1", json1);
        Assert.Contains("1", json2);
    }

    [Fact]
    public void CustomSerializer_CanBeSet()
    {
        AiJson.SetSerializer(new UpperCaseSerializer());
        var json = AiJson.Serialize(new { test = "value" });
        Assert.Equal("CUSTOM_SERIALIZED", json);
    }

    record TestDto { public string Name { get; init; } = ""; public int Count { get; init; } }
}
```

**Explanation:** The round-trip test proves serialize→deserialize produces the same object. The runtime switch test proves you can change serializers mid-application. The custom serializer test proves any `IAiJsonSerializer` implementation works. `IDisposable` resets to Newtonsoft after each test to avoid cross-test contamination.

## Summary

- **AiJson** is a static facade that delegates to a swappable serializer
- Default is Newtonsoft.Json; switch to System.Text.Json with one line
- `IAiJsonSerializer` interface allows fully custom implementations
- System.Text.Json is configured case-insensitive with camelCase output
- Always reset in tests (`IDisposable`) since it's global state

---

# Chapter 21: ASP.NET Core DI Integration

## What Is This Feature?

In ASP.NET Core, services are registered in a dependency injection (DI) container and injected where needed. **DI Integration** provides `AddAiLib` extension methods that register AiLib as a singleton with all its sub-services — so you can inject `AiService` anywhere in your app.

Think of it like plugging AiLib into your app's wiring system — everything connects automatically.

## How It Works in AiLib

```csharp
// ServiceCollectionExtensions.cs
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAiLib(this IServiceCollection services, Action<AiServiceBuilder> configure)
    {
        var builder = new AiServiceBuilder();
        configure(builder);
        var service = builder.Build();

        services.AddSingleton(service);
        services.AddSingleton(service.Memory);
        services.AddSingleton(service.Costs);
        services.AddSingleton(service.Guardrails);
        services.AddSingleton(service.Conversations);

        return services;
    }

    public static IServiceCollection AddAiLib(this IServiceCollection services, IConfigurationSection section, string? memoryDir = null)
    {
        var config = new AiProviderConfig();
        BindProviderFromSection(section, "Ollama", config.Ollama);
        BindProviderFromSection(section, "Gemini", config.Gemini);
        // ... bind all providers from config
        return services.AddAiLib(config, memoryDir);
    }
}
```

**Explanation:** `AddAiLib` registers `AiService` and all its components as singletons. The `IConfigurationSection` overload reads from `appsettings.json`. Each sub-service (Memory, Costs, Guardrails, Conversations) is also registered individually — so you can inject just what you need.

### Usage

```csharp
// Program.cs
builder.Services.AddAiLib(builder.Configuration.GetSection("AI"), "./ai_data");

// Or with full control
builder.Services.AddAiLib(b =>
{
    b.WithConfig(config);
    b.WithMemoryDir("./ai_data");
    b.WithGuardrails(g => g.AddPiiRule());
    b.RequireProviders("gemini");
});

// Inject anywhere
public class MyService(AiService ai)
{
    public async Task<string> Explain(string error)
        => await ai.Client("gemini").AskAsync($"Explain: {error}") ?? "Could not generate explanation";
}
```

## The Test Code

```csharp
public class Feature21_DiIntegrationTests
{
    [Fact]
    public void AddAiLib_WithAction_RegistersSingleton()
    {
        var services = new ServiceCollection();
        services.AddAiLib(b => b.WithConfig(new AiProviderConfig()));

        var provider = services.BuildServiceProvider();
        var ai = provider.GetService<AiService>();

        Assert.NotNull(ai);
    }

    [Fact]
    public void AddAiLib_Singleton_ReturnsSameInstance()
    {
        var services = new ServiceCollection();
        services.AddAiLib(b => b.WithConfig(new AiProviderConfig()));

        var provider = services.BuildServiceProvider();
        var ai1 = provider.GetService<AiService>();
        var ai2 = provider.GetService<AiService>();

        Assert.Same(ai1, ai2);
    }

    [Fact]
    public void AddAiLib_FromConfiguration_BindsModel()
    {
        var configData = new Dictionary<string, string?> { ["AI:Ollama:Model"] = "custom-model" };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configData).Build();

        var services = new ServiceCollection();
        services.AddAiLib(configuration.GetSection("AI"));

        var provider = services.BuildServiceProvider();
        var ai = provider.GetService<AiService>();

        Assert.Equal("custom-model", ai!.Config.Ollama.Model);
    }
```

**Explanation:** The first test proves `AddAiLib` registers the service. The singleton test proves the same instance is returned every time (not recreated). The configuration test proves values from `appsettings.json` (simulated with in-memory config) are correctly bound to the provider config.

## Summary

- **AddAiLib** registers AiService + all sub-services as singletons
- Three overloads: builder action, config object, and IConfigurationSection
- Configuration binding reads from `appsettings.json` sections
- All sub-services (Memory, Costs, Guardrails, Conversations) are individually injectable
- `WithHttpClientFactory` integrates with .NET's HTTP client management
- Singleton lifetime ensures one instance shared across the entire app

---

# Chapter 22: RAG Toggle

## What Is This Feature?

RAG (Chapter 6) automatically retrieves context for every AI call. But sometimes you want a raw LLM call without any context injection — for simple questions, testing, or when context would confuse the AI. **RAG Toggle** lets you disable retrieval per-client with `WithoutRag()`.

Think of it like a "closed book" mode: sometimes you want the AI to answer from its own knowledge only.

## How It Works in AiLib

```csharp
// IAiClient.cs — The toggle
public static class AiClientExtensions
{
    public static AiClient WithoutRag(this AiClient client)
    {
        client.UseRag = false;
        return client;
    }
}

// AiClient.cs — Used during generation
public class AiClient : IAiClient
{
    public bool UseRag { get; set; } = true;

    public async Task<AiResponse> GenerateAsync(string prompt, /* ... */)
    {
        var fullPrompt = prompt;
        if (UseRag && _memory is not NullMemoryStore)
        {
            // Retrieve relevant context and prepend to prompt
            var similar = _memory.FindSimilar(type, tags, 5);
            var curated = _memory.GetCuratedExamples(type);
            fullPrompt = BuildRagPrompt(prompt, similar, curated);
        }
        // ... send fullPrompt to LLM
    }
}
```

**Explanation:** `UseRag` defaults to `true`. When `false`, the `GenerateAsync` method skips the retrieval step entirely — the prompt goes directly to the LLM without any context injection. `WithoutRag()` returns the same client instance (fluent API), so the setting persists for all subsequent calls on that client.

### Usage

```csharp
// Normal call (with RAG)
var contextual = await ai.Client("gemini").AskAsync("Why is profile 123 failing?");
// AI sees past similar responses as context

// Raw call (without RAG)
var raw = await ai.Client("gemini").WithoutRag().AskAsync("What is 2+2?");
// AI answers from its own knowledge only

// Toggle back on
ai.Client("gemini").UseRag = true;
```

## The Test Code

```csharp
public class Feature22_RagToggleTests
{
    [Fact]
    public void UseRag_DefaultsToTrue()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama");

        Assert.True(client.UseRag);
    }

    [Fact]
    public void WithoutRag_ReturnsSameClientInstance()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama");
        var noRag = client.WithoutRag();

        Assert.Same(client, noRag);  // same object, not a copy
    }

    [Fact]
    public void WithoutRag_DoesNotAffectOtherClients()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();

        var ollama = ai.Client("ollama").WithoutRag();
        var gemini = ai.Client("gemini");

        Assert.False(ollama.UseRag);
        Assert.True(gemini.UseRag);  // unaffected
    }

    [Fact]
    public void WithoutRag_PersistsAcrossCalls()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        ai.Client("ollama").WithoutRag();

        var client = ai.Client("ollama");  // same cached instance
        Assert.False(client.UseRag);  // still disabled
    }
```

**Explanation:** The tests prove: (1) RAG is on by default, (2) `WithoutRag()` returns the same instance (not a copy), (3) disabling RAG on one provider doesn't affect others, and (4) the setting persists because clients are cached.

## Summary

- **UseRag** defaults to `true` — RAG is automatic when memory is configured
- `WithoutRag()` disables retrieval for that specific client instance
- Returns the same instance (fluent API) — the setting persists
- Other provider clients are **not affected** (per-client setting)
- You can toggle back with `client.UseRag = true`
- Useful for simple questions, testing, or when context would confuse the AI

---

# Conclusion

You've now explored all 22 features of AiLib — from basic LLM calls to advanced agents, from PII protection to cost tracking. Here's the complete feature map:

| # | Feature | One-Line Summary |
|---|---------|-----------------|
| 1 | Multi-Provider | One interface, any AI provider |
| 2 | Simple Ask | Prompt in, answer out |
| 3 | Structured Output | Force JSON schema compliance |
| 4 | Chain-of-Thought | Show the AI's reasoning |
| 5 | Streaming | Token-by-token real-time output |
| 6 | RAG | Augment with your own data |
| 7 | Agents | Multi-step tool-calling loops |
| 8 | Guardrails | Validate AI output quality |
| 9 | PII Detection | Find and redact personal info |
| 10 | Document Ingestion | Feed knowledge into RAG |
| 11 | Pluggable Memory | Swap storage backends |
| 12 | Pluggable Vector Store | Swap vector databases |
| 13 | Retry Policy | Auto-retry transient failures |
| 14 | Provider Fallback | Auto-switch on failure |
| 15 | Config Validation | Fail fast on bad config |
| 16 | OpenTelemetry | Distributed tracing |
| 17 | ILogger | Structured logging |
| 18 | Cost Tracking | Monitor token spend |
| 19 | Conversations | Multi-turn chat memory |
| 20 | JSON Serializer | Swap serialization engine |
| 21 | DI Integration | ASP.NET Core plug-and-play |
| 22 | RAG Toggle | Disable retrieval per-call |

Each feature is independently testable, composable with others, and designed to degrade gracefully when dependencies are unavailable. Happy building!

