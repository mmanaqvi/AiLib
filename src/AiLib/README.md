# AiLib

Lightweight multi-provider AI library for .NET with RAG, agents, structured output, memory, and observability.

## Quick Start

```csharp
// Minimal: just call an LLM
var ai = new AiServiceBuilder()
    .WithConfig(new AiProviderConfig())
    .Build();

var answer = await ai.Client("gemini").AskAsync("What is 2+2?");
```

## ASP.NET Core Integration

```csharp
// Program.cs — from appsettings.json
builder.Services.AddAiLib(builder.Configuration.GetSection("AI"), "./ai_data");

// Or with full DI integration (auto-resolves IHttpClientFactory + ILoggerFactory):
builder.Services.AddAiLib(config, "./ai_data", b =>
{
    b.RequireProviders("gemini");
    b.WithGuardrails(g => g.AddPiiRule());
});

// Or manual builder:
builder.Services.AddAiLib(b =>
{
    b.WithConfig(config);
    b.WithMemoryDir("./ai_data");
    b.WithHttpClientFactory(sp.GetRequiredService<IHttpClientFactory>());
    b.WithLogger(loggerFactory.CreateLogger("AiLib"));
    b.WithGuardrails(g => g.AddRule("no-code", (_, r) => !r.Contains("```"), "No code blocks"));
    b.RequireProviders("gemini", "groq");
});

// Inject anywhere
public class MyService(AiService ai)
{
    public async Task<string> Explain(string error)
        => await ai.Client("gemini").AskAsync($"Explain: {error}") ?? "Could not generate explanation";
}
```

## Configuration (appsettings.json)

```json
{
  "AI": {
    "Ollama": { "Provider": "ollama", "BaseUrl": "http://localhost:11434/api/generate", "Model": "llama3.1:8b" },
    "Gemini": { "Provider": "gemini", "BaseUrl": "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-latest:generateContent", "ApiKey": "...", "Model": "gemini-flash-latest" },
    "Groq": { "Provider": "groq", "BaseUrl": "https://api.groq.com/openai/v1/chat/completions", "ApiKey": "...", "Model": "llama-3.1-8b-instant" },
    "Embedding": { "Provider": "ollama", "BaseUrl": "http://localhost:11434/api/embed", "Model": "nomic-embed-text" },
    "Chunking": { "Strategy": "Recursive", "ChunkSize": 256, "Overlap": 50 },
    "HydeProvider": "ollama"
  }
}
```

## Features

### Simple Ask
```csharp
var answer = await ai.Client("gemini").AskAsync("Translate 'hello' to French");
```

### Structured Output
```csharp
var schema = JsonResponseSchema.FromProperties("result", new() { ["answer"] = "string", ["confidence"] = "number" });
var result = await ai.Client("gemini").AskStructuredAsync<MyType>("...", schema);
if (result.ParsedSuccessfully) Console.WriteLine(result.Data);
```

### Chain-of-Thought Reasoning
```csharp
var result = await ai.Client("gemini").AskWithReasoningAsync("Why did the build fail?");
Console.WriteLine($"Reasoning: {result.Reasoning}");
Console.WriteLine($"Answer: {result.Answer}");
```

### Streaming
```csharp
await foreach (var token in ai.Client("ollama").AskStreamAsync("Write a poem"))
    Console.Write(token);
```

### Disable RAG for a Specific Call
```csharp
var raw = await ai.Client("gemini").WithoutRag().AskAsync("Raw LLM call, no memory retrieval");
```

### Custom Provider
```csharp
var config = new AiProviderConfig();
config.AddProvider("vllm", new AiConfig
{
    Provider = "vllm",
    BaseUrl = "http://gpu-server:8000/v1/chat/completions",
    Model = "llama3"
});
```

### Retry Policy
```csharp
config.Gemini.Retry = new RetryPolicy { MaxRetries = 3, InitialDelay = TimeSpan.FromSeconds(2) };
// Or disable retries:
config.Ollama.Retry = RetryPolicy.None;
// Aggressive (4 retries, 500ms start):
config.Groq.Retry = RetryPolicy.Aggressive;
```

### Configuration Validation
```csharp
// Fail fast at startup if API keys are missing:
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .RequireProviders("gemini", "groq")
    .Build(); // throws AiConfigException if invalid

// Or validate manually:
var errors = ConfigValidator.Validate(config, "gemini");
if (errors.Count > 0) Console.WriteLine(string.Join("\n", errors));
```

### Agents (ReAct)
```csharp
var tools = new ToolRegistry();
tools.Register("lookup", "Look up a profile", async args => await db.GetProfile(args["id"]));

var agent = ai.CreateAgent(tools, maxSteps: 5, provider: "gemini");
var result = await agent.RunAsync("Find profile 12345 and explain its errors");
```

### Guardrails
```csharp
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithGuardrails(g =>
    {
        g.AddRule("no-code", (_, r) => !r.Contains("```"), "Don't include code blocks");
        g.AddRule("max-sentences", (_, r) => r.Split('.').Length <= 5, "Keep it under 5 sentences");
        g.AddPiiRule();       // Block any PII in responses
        g.AddPiiLeakRule();   // Block only hallucinated PII
    })
    .Build();
```

### PII Detection & Redaction
```csharp
// Detect PII
var found = PiiRedactor.Detect("SSN: 123-45-6789, email: user@test.com");
// [("SSN", "123-45-6789"), ("Email", "user@test.com")]

// Check for PII
if (PiiRedactor.ContainsPii(userInput)) { /* handle */ }

// Redact PII
var safe = PiiRedactor.Redact("Call 555-123-4567");
// "Call [PHONE]"
```

### Document Ingestion
```csharp
// Load and ingest files into RAG
await ai.IngestFilesAsync("./knowledge_base");

// Ingest from URL
await ai.IngestUrlAsync("https://docs.example.com/faq");

// Custom loader
var loader = new FileDocumentLoader(".md", ".txt");
var docs = await loader.LoadAsync("./docs");
await ai.IngestAsync(docs, type: "documentation");
```

### Pluggable Memory Storage
```csharp
// Use custom storage backend (SQLite, Redis, etc.)
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithMemoryStore(new MyRedisMemoryStore(connectionString))
    .Build();

// Implement MemoryStoreBase for easy custom backends:
public class SqliteMemoryStore : MemoryStoreBase
{
    protected override List<AiMemoryEntry> LoadEntries() => db.Query<AiMemoryEntry>("SELECT * FROM entries");
    protected override void PersistEntries(List<AiMemoryEntry> entries) => db.BulkUpsert(entries);
    protected override string LoadKnowledgeBase() => db.GetValue("kb") ?? "";
    protected override void PersistKnowledgeBase(string kb) => db.SetValue("kb", kb);
}
```

### Pluggable Vector Store
```csharp
// Use external vector database (Qdrant, pgvector, Pinecone, etc.)
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithVectorStore(new QdrantVectorStore("http://localhost:6333"))
    .Build();

// Implement IVectorStore:
public class QdrantVectorStore : IVectorStore
{
    public int Count => /* query Qdrant */;
    public void Store(string id, float[] embedding) => /* upsert */;
    public List<(string id, float similarity)> Search(float[] query, int topK, HashSet<string>? filterIds, Dictionary<string, string>? metadataFilter) => /* search with filters */;
    // ...
}
```

### OpenTelemetry Tracing
```csharp
// Register the AiLib activity source
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddSource(AiTelemetry.SourceName));

// Spans created automatically:
//   ai.generate  — LLM calls (provider, model, type, cached, prompt/response chars)
//   ai.stream    — streaming calls
//   ai.embed     — embedding generation
//   ai.rag.retrieve — RAG retrieval
//   ai.agent.step   — agent tool calls
```

### ILogger Integration
```csharp
var ai = new AiServiceBuilder()
    .WithConfig(config)
    .WithLogger(loggerFactory.CreateLogger("AiLib"))
    .Build();

// Or with ILoggerFactory:
builder.WithLoggerFactory(loggerFactory);
```

### JSON Serializer Choice
```csharp
// Switch to System.Text.Json (lighter, no Newtonsoft dependency at runtime)
AiJson.UseSystemTextJson();

// Or back to Newtonsoft (default)
AiJson.UseNewtonsoft();

// Or fully custom:
AiJson.SetSerializer(new MyCustomSerializer());
```

## Architecture

```
AiServiceBuilder → AiService (singleton)
                      ├── Client("provider") → AiClient (per-provider, cached)
                      │     ├── RetryPolicy (exponential backoff)
                      │     ├── UseRag toggle
                      │     └── OpenTelemetry spans
                      ├── Memory → IAiMemoryStore (file/custom/MemoryStoreBase)
                      │     ├── BM25 keyword index
                      │     ├── IVectorStore (in-memory/Qdrant/pgvector)
                      │     └── HybridSearcher (RRF fusion + HyDE)
                      ├── Costs → CostTracker
                      ├── Guardrails → OutputGuardrails + PiiRedactor
                      ├── Conversations → ConversationStore
                      ├── DocumentIngestion → IDocumentLoader → Chunker → Embedder
                      └── CreateAgent/CreateReflector/CreateDecomposer
```

## Providers Supported

| Provider | Type | Notes |
|----------|------|-------|
| Ollama | Local | Free, no API key needed |
| Gemini | Cloud | Free tier available |
| Groq | Cloud | Free tier, very fast |
| Cerebras | Cloud | Free tier, fast |
| OpenRouter | Cloud | Pay-per-use, many models |
| OpenAI | Cloud | Pay-per-use |
| Azure OpenAI | Cloud | Enterprise |
| Custom | Any | Register with `AddProvider()` |

## Running Tests

```bash
dotnet test MCDSWebApp/AiLib.Tests/AiLib.Tests.csproj
```

Test files:
- `ChunkingTests.cs` — text chunking strategies
- `Bm25IndexTests.cs` — keyword search scoring
- `VectorStoreTests.cs` — cosine similarity + vector search
- `AiMemoryStoreTests.cs` — persistence, dedup, caching
- `ChainOfThoughtTests.cs` — CoT tag parsing
- `FeatureTests.cs` — guardrails, cost tracker, conversations, prompts
- `AgentTests.cs` — tool registry, tool call parsing, caching
- `AiServiceTests.cs` — builder, DI, client caching
- `NewFeatureTests.cs` — config validation, PII, retry, document loader, JSON, IVectorStore
