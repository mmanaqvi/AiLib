namespace AiLib;

public class AiConfig
{
    public string Provider { get; set; } = "ollama";
    public string BaseUrl { get; set; } = "http://localhost:11434/api/generate";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "llama3.1:8b";
    public string SystemPrompt { get; set; } = "";
    public int MaxTokens { get; set; } = 200;
    public int NumCtx { get; set; } = 0;
    public double Temperature { get; set; } = 0.1;
    public int TimeoutSeconds { get; set; } = 120;
    public string KeepAlive { get; set; } = "30m";
    public string LogFile { get; set; } = "";
    public string MemoryDir { get; set; } = "";
    public Dictionary<string, string> CustomHeaders { get; set; } = new();
    public List<string> EnrichmentKeywords { get; set; } = [];
    public Action<string>? OnLog { get; set; }
    /// <summary>Max chars for RAG context + system prompt. Provider-specific to respect token limits.</summary>
    public int MaxContextChars { get; set; } = 4000;
    /// <summary>Fallback providers to try in order if this provider fails. E.g. ["gemini", "ollama"].</summary>
    public List<string> FallbackProviders { get; set; } = [];
    /// <summary>Retry policy for transient failures (429, 503, timeouts). Null = use default (2 retries).</summary>
    public RetryPolicy? Retry { get; set; }

    /// <summary>Create a copy with overrides applied.</summary>
    public AiConfig With(Action<AiConfig> configure)
    {
        var clone = (AiConfig)MemberwiseClone();
        configure(clone);
        return clone;
    }
}

public class AiProviderConfig
{
    public AiConfig Ollama { get; set; } = new()
    {
        Provider = "ollama",
        BaseUrl = "http://localhost:11434/api/generate",
        Model = "llama3.1:8b"
    };

    public AiConfig OpenRouter { get; set; } = new()
    {
        Provider = "openrouter",
        BaseUrl = "https://openrouter.ai/api/v1/chat/completions",
        Model = "meta-llama/llama-3.1-8b-instruct"
    };

    public AiConfig OpenAI { get; set; } = new()
    {
        Provider = "openai",
        BaseUrl = "https://api.openai.com/v1/chat/completions",
        Model = "gpt-4o-mini"
    };

    public AiConfig Azure { get; set; } = new()
    {
        Provider = "azure",
        BaseUrl = "",
        Model = "gpt-4o-mini"
    };

    public AiConfig Gemini { get; set; } = new()
    {
        Provider = "gemini",
        BaseUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-latest:generateContent",
        Model = "gemini-flash-latest"
    };

    public AiConfig Groq { get; set; } = new()
    {
        Provider = "groq",
        BaseUrl = "https://api.groq.com/openai/v1/chat/completions",
        Model = "llama-3.1-8b-instant"
    };

    public AiConfig Cerebras { get; set; } = new()
    {
        Provider = "cerebras",
        BaseUrl = "https://api.cerebras.ai/v1/chat/completions",
        Model = "llama3.1-8b"
    };

    private readonly Dictionary<string, AiConfig> _custom = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Register a custom provider config (e.g. for self-hosted endpoints).</summary>
    public AiProviderConfig AddProvider(string name, AiConfig config)
    {
        _custom[name] = config;
        return this;
    }

    public AiConfig GetConfig(string provider)
    {
        if (_custom.TryGetValue(provider, out var custom)) return custom;
        return provider.ToLowerInvariant() switch
        {
            "ollama" => Ollama,
            "openrouter" => OpenRouter,
            "openai" => OpenAI,
            "azure" => Azure,
            "gemini" => Gemini,
            "groq" => Groq,
            "cerebras" => Cerebras,
            _ => Ollama
        };
    }

    /// <summary>Embedding model config for vector search. Null = disabled.</summary>
    public EmbeddingConfig? Embedding { get; set; }

    /// <summary>Chunking strategy config for RAG. Null = use defaults (recursive, 256 chars, 50 overlap).</summary>
    public ChunkConfig? Chunking { get; set; }

    /// <summary>Enable HyDE retrieval. Uses the specified provider for hypothetical answer generation. Null = disabled.</summary>
    public string? HydeProvider { get; set; }
}
