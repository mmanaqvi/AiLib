using System.Collections.Concurrent;

namespace AiLib;

/// <summary>
/// Static factory for backward compatibility. New consumers should use AiServiceBuilder instead.
/// 
/// Migration:
///   Old: AiClientFactory.Initialize(config, memoryDir); var client = AiClientFactory.GetClient("gemini");
///   New: var ai = new AiServiceBuilder().WithConfig(config).WithMemoryDir(memoryDir).Build(); var client = ai.Client("gemini");
/// </summary>
public static class AiClientFactory
{
    private static AiService? _service;

    public static void Initialize(AiProviderConfig config, string? memoryDir = null, Action<string>? onError = null)
    {
        _service = new AiServiceBuilder()
            .WithConfig(config)
            .WithMemoryDir(memoryDir ?? "")
            .WithErrorHandler(onError ?? (_ => { }))
            .Build();
    }

    public static void Initialize(AiProviderConfig config, HttpClient httpClient, string? memoryDir = null, Action<string>? onError = null)
    {
        // HttpClient param kept for backward compat but AiService manages its own clients
        Initialize(config, memoryDir, onError);
    }

    public static AiClient GetClient(string provider)
    {
        if (_service == null)
            throw new InvalidOperationException("AiClientFactory not initialized. Call Initialize() first.");
        return _service.Client(provider);
    }

    public static IAiMemoryStore GetMemory()
    {
        if (_service == null)
            throw new InvalidOperationException("AiClientFactory not initialized.");
        return _service.Memory;
    }

    /// <summary>Get the underlying AiService instance (for new code that needs full access).</summary>
    public static AiService GetService()
    {
        if (_service == null)
            throw new InvalidOperationException("AiClientFactory not initialized.");
        return _service;
    }

    public static async Task WarmUpAsync(string provider = "ollama", CancellationToken ct = default)
    {
        if (_service == null) return;
        await _service.WarmUpAsync(provider, ct);
    }

    public static void Reset()
    {
        _service = null;
    }
}
