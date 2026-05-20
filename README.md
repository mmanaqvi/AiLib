# AiLib

Lightweight multi-provider AI library for .NET with RAG, agents, structured output, memory, and observability.

[![.NET](https://img.shields.io/badge/.NET-10.0-blue)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

## Features

| # | Feature | Description |
|---|---------|-------------|
| 1 | Multi-Provider LLM Support | Ollama, Gemini, Groq, OpenAI, Azure, Cerebras, OpenRouter + custom |
| 2 | Simple Ask | One-line prompt → response |
| 3 | Structured Output | JSON schema-constrained responses with typed parsing |
| 4 | Chain-of-Thought Reasoning | Separate reasoning trace from final answer |
| 5 | Streaming | Token-by-token real-time output via IAsyncEnumerable |
| 6 | RAG | Hybrid search (BM25 + vector + HyDE + RRF fusion) |
| 7 | Agents (ReAct) | Multi-step tool-calling with reasoning loops |
| 8 | Guardrails | Output validation rules with retry on failure |
| 9 | PII Detection & Redaction | Detect, check, and redact SSN/email/phone/credit card |
| 10 | Document Ingestion | Load files/URLs, chunk, embed, and store for RAG |
| 11 | Pluggable Memory Storage | Swap backends (JSON, SQLite, Redis) via MemoryStoreBase |
| 12 | Pluggable Vector Store | Swap vector DBs (Qdrant, pgvector, Pinecone) via IVectorStore |
| 13 | Retry Policy | Exponential backoff with jitter for transient failures |
| 14 | Automatic Provider Fallback | Try alternative providers on failure |
| 15 | Configuration Validation | Fail-fast startup checks for missing keys/URLs |
| 16 | OpenTelemetry Tracing | Automatic spans for all AI operations |
| 17 | ILogger Integration | Bridge to Microsoft.Extensions.Logging |
| 18 | Cost Tracking | Per-provider token usage and USD estimates |
| 19 | Conversation Management | Multi-turn session memory with trimming |
| 20 | JSON Serializer Choice | Switch between Newtonsoft and System.Text.Json |
| 21 | ASP.NET Core DI Integration | AddAiLib() service registration |
| 22 | RAG Toggle | Disable retrieval per-call with WithoutRag() |

## Quick Start

```csharp
var ai = new AiServiceBuilder()
    .WithConfig(new AiProviderConfig())
    .Build();

var answer = await ai.Client("gemini").AskAsync("What is 2+2?");
```

## ASP.NET Core Integration

```csharp
// Program.cs
builder.Services.AddAiLib(builder.Configuration.GetSection("AI"), "./ai_data");

// Inject anywhere
public class MyService(AiService ai)
{
    public async Task<string> Explain(string error)
        => await ai.Client("gemini").AskAsync($"Explain: {error}") ?? "No explanation";
}
```

## Configuration (appsettings.json)

```json
{
  "AI": {
    "Ollama": { "Provider": "ollama", "BaseUrl": "http://localhost:11434/api/generate", "Model": "llama3.1:8b" },
    "Gemini": { "Provider": "gemini", "BaseUrl": "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-latest:generateContent", "ApiKey": "YOUR_KEY", "Model": "gemini-flash-latest" },
    "Groq": { "Provider": "groq", "BaseUrl": "https://api.groq.com/openai/v1/chat/completions", "ApiKey": "YOUR_KEY", "Model": "llama-3.1-8b-instant" }
  }
}
```

## Repository Structure

```
src/
  AiLib/                — The library (all 22 features)
tests/
  AiLib.Tests/          — 22 feature test files + chunking tests
docs/
  AiLib_22_Features_Tutorial.md    — Full tutorial (22 chapters)
  AiLib_22_Features_Tutorial.docx  — Word version
```

## Running Tests

```bash
dotnet test tests/AiLib.Tests/AiLib.Tests.csproj
```

## Test Coverage

Each of the 22 features has a dedicated test file (`Feature01_MultiProviderTests.cs` through `Feature22_RagToggleTests.cs`) that can be run independently:

```bash
dotnet test --filter "FullyQualifiedName~Feature01"
dotnet test --filter "FullyQualifiedName~Feature09"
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
| Custom | Any | Register with AddProvider() |

## Prerequisites

- .NET 10.0 SDK (or compatible)
- For local models: [Ollama](https://ollama.ai/) running locally
- For cloud providers: respective API keys

## License

MIT — see [LICENSE](LICENSE)
