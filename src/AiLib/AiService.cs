using System.Collections.Concurrent;
using AiLib.Agents;

namespace AiLib;

/// <summary>
/// The main entry point for consuming AiLib.
/// Provides access to all AI capabilities through a single configured instance.
/// 
/// Usage:
///   var ai = new AiServiceBuilder()
///       .WithConfig(config)
///       .WithMemoryDir("./ai_data")
///       .WithPromptsFile("./prompts.json")
///       .Build();
///   
///   var result = await ai.Client("gemini").GenerateAsync(...);
///   var agent = ai.CreateAgent(tools);
/// </summary>
public class AiServiceBuilder
{
    private AiProviderConfig _config = new();
    private string? _memoryDir;
    private IAiMemoryStore? _customMemoryStore;
    private string? _promptsFile;
    private Action<string>? _onLog;
    private Action<string>? _onError;
    private Action<OutputGuardrails>? _configureGuardrails;
    private IHttpClientFactory? _httpClientFactory;
    private IVectorStore? _customVectorStore;
    private string[] _requiredProviders = [];

    public AiServiceBuilder WithConfig(AiProviderConfig config) { _config = config; return this; }
    public AiServiceBuilder WithMemoryDir(string dir) { _memoryDir = dir; return this; }
    /// <summary>Use a custom memory store implementation (SQLite, Redis, etc.). Overrides WithMemoryDir.</summary>
    public AiServiceBuilder WithMemoryStore(IAiMemoryStore store) { _customMemoryStore = store; return this; }
    public AiServiceBuilder WithPromptsFile(string path) { _promptsFile = path; return this; }
    public AiServiceBuilder WithLogging(Action<string> onLog) { _onLog = onLog; return this; }
    public AiServiceBuilder WithErrorHandler(Action<string> onError) { _onError = onError; return this; }
    /// <summary>Add custom guardrail rules on top of the defaults.</summary>
    public AiServiceBuilder WithGuardrails(Action<OutputGuardrails> configure) { _configureGuardrails = configure; return this; }
    /// <summary>Use IHttpClientFactory for proper socket management in long-running apps.</summary>
    public AiServiceBuilder WithHttpClientFactory(IHttpClientFactory factory) { _httpClientFactory = factory; return this; }
    /// <summary>Use a custom vector store (Qdrant, pgvector, Pinecone, etc.). Overrides the default file-based store.</summary>
    public AiServiceBuilder WithVectorStore(IVectorStore store) { _customVectorStore = store; return this; }
    /// <summary>Validate that these providers have valid config (API keys, URLs) at Build time. Throws AiConfigException if invalid.</summary>
    public AiServiceBuilder RequireProviders(params string[] providers) { _requiredProviders = providers; return this; }

    public AiService Build()
    {
        if (_requiredProviders.Length > 0)
            ConfigValidator.ValidateOrThrow(_config, _requiredProviders);

        var embedder = _config.Embedding != null ? new EmbeddingProvider(_config.Embedding, null, _onError) : null;
        IHydeGenerator? hyde = !string.IsNullOrEmpty(_config.HydeProvider)
            ? new HydeGenerator(_config.GetConfig(_config.HydeProvider), null, _onError) : null;

        IAiMemoryStore memory;
        if (_customMemoryStore != null)
            memory = _customMemoryStore;
        else if (string.IsNullOrEmpty(_memoryDir))
            memory = new NullMemoryStore();
        else
            memory = new AiMemoryStore(_memoryDir, _onError, embedder, _config.Chunking, hyde);

        PromptTemplateStore? prompts = !string.IsNullOrEmpty(_promptsFile)
            ? new PromptTemplateStore(_promptsFile, _onError) : null;

        var costTracker = new CostTracker();
        var guardrails = OutputGuardrails.CreateDefaults();
        _configureGuardrails?.Invoke(guardrails);
        var conversations = new ConversationStore();
        var retrievalEval = new RetrievalEvaluator();

        return new AiService(_config, memory, prompts, embedder, costTracker, guardrails, conversations, retrievalEval, _httpClientFactory, _onLog, _onError);
    }
}

/// <summary>
/// Central AI service providing access to all capabilities.
/// Thread-safe, designed to be a singleton in your application.
/// </summary>
public class AiService
{
    private readonly ConcurrentDictionary<string, AiClient> _clients = new();
    private readonly AiProviderConfig _config;
    private readonly IHttpClientFactory? _httpClientFactory;
    private readonly Action<string>? _onLog;
    private readonly Action<string>? _onError;

    public IAiMemoryStore Memory { get; }
    public PromptTemplateStore? Prompts { get; }
    public IEmbeddingProvider? Embedder { get; }
    public CostTracker Costs { get; }
    public OutputGuardrails Guardrails { get; }
    public ConversationStore Conversations { get; }
    public RetrievalEvaluator RetrievalMetrics { get; }
    public AiProviderConfig Config => _config;

    internal AiService(
        AiProviderConfig config, IAiMemoryStore memory, PromptTemplateStore? prompts,
        IEmbeddingProvider? embedder, CostTracker costs, OutputGuardrails guardrails,
        ConversationStore conversations, RetrievalEvaluator retrievalEval,
        IHttpClientFactory? httpClientFactory,
        Action<string>? onLog, Action<string>? onError)
    {
        _config = config;
        Memory = memory;
        Prompts = prompts;
        Embedder = embedder;
        Costs = costs;
        Guardrails = guardrails;
        Conversations = conversations;
        RetrievalMetrics = retrievalEval;
        _httpClientFactory = httpClientFactory;
        _onLog = onLog;
        _onError = onError;
    }

    /// <summary>Get an LLM client for a specific provider.</summary>
    public AiClient Client(string provider = "ollama")
    {
        return _clients.GetOrAdd(provider, p =>
        {
            var cfg = _config.GetConfig(p);
            var http = _httpClientFactory?.CreateClient($"AiLib_{p}")
                ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            http.Timeout = Timeout.InfiniteTimeSpan;
            return new AiClient(cfg, http, Memory, clientResolver: p2 => Client(p2));
        });
    }

    /// <summary>Get a prompt template by name (with A/B selection).</summary>
    public (string text, string version) GetPrompt(string name) =>
        Prompts?.Get(name) ?? ("", $"{name}:v1");

    /// <summary>Create a ReAct agent with the given tools.</summary>
    public ReactAgent CreateAgent(ToolRegistry tools, int maxSteps = 8, string provider = "ollama") =>
        new(Client(provider), tools, maxSteps, _onLog);

    /// <summary>Create a task decomposer.</summary>
    public TaskDecomposer CreateDecomposer(ToolRegistry? tools = null, int maxSubTasks = 6, string provider = "ollama") =>
        new(Client(provider), tools, maxSubTasks, _onLog);

    /// <summary>Create a self-reflector.</summary>
    public SelfReflector CreateReflector(int maxAttempts = 3, int threshold = 7, string provider = "ollama") =>
        new(Client(provider), maxAttempts, threshold, _onLog);

    /// <summary>Create a multi-modal (vision) client.</summary>
    public MultiModalClient CreateVisionClient(string provider = "gemini") =>
        new(_config.GetConfig(provider), null, _onLog);

    /// <summary>Create a prompt compressor.</summary>
    public PromptCompressor CreateCompressor(int threshold = 4000, string provider = "ollama") =>
        new(Client(provider), threshold, _onLog);

    /// <summary>Create an evaluation pipeline.</summary>
    public EvalPipeline CreateEvalPipeline(string provider = "ollama") =>
        new(Client(provider), Memory, _onLog);

    /// <summary>Create a fine-tuning data exporter.</summary>
    public FineTuneExporter CreateExporter() => new(Memory);

    /// <summary>Warm up a provider (pre-load model).</summary>
    public Task WarmUpAsync(string provider = "ollama", CancellationToken ct = default) =>
        Client(provider).WarmUpAsync(ct);

    /// <summary>Run embedding warm-up for historical entries.</summary>
    public async Task<int> WarmUpEmbeddingsAsync(CancellationToken ct = default)
    {
        if (Embedder == null || Memory is not AiMemoryStore store || !store.HasVectorSearch)
            return 0;
        var vectorStore = new VectorStore(
            Path.Combine(Path.GetDirectoryName(((AiMemoryStore)Memory).StoreFilePath) ?? ".", "ai_vectors.json"), _onError);
        var warmUp = new EmbeddingWarmUp(Memory, Embedder, vectorStore, _onLog);
        return await warmUp.WarmUpAsync(ct);
    }
}
