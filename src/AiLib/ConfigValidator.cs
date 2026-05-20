namespace AiLib;

/// <summary>
/// Validates AiProviderConfig at startup. Throws AiConfigException if critical settings are missing.
/// 
/// Usage:
///   var config = new AiProviderConfig { ... };
///   ConfigValidator.Validate(config, "gemini", "openai"); // throws if gemini/openai keys missing
///   
///   // Or via builder (auto-validates on Build):
///   builder.WithConfig(config).RequireProviders("gemini").Build();
/// </summary>
public static class ConfigValidator
{
    /// <summary>Validate that specified providers have required settings configured.</summary>
    public static List<string> Validate(AiProviderConfig config, params string[] requiredProviders)
    {
        var errors = new List<string>();

        foreach (var provider in requiredProviders)
        {
            var cfg = config.GetConfig(provider);
            ValidateProvider(provider, cfg, errors);
        }

        if (config.Embedding != null)
            ValidateEmbedding(config.Embedding, errors);

        return errors;
    }

    /// <summary>Validate and throw if any errors found.</summary>
    public static void ValidateOrThrow(AiProviderConfig config, params string[] requiredProviders)
    {
        var errors = Validate(config, requiredProviders);
        if (errors.Count > 0)
            throw new AiConfigException(errors);
    }

    static void ValidateProvider(string name, AiConfig cfg, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(cfg.BaseUrl))
            errors.Add($"[{name}] BaseUrl is required.");

        if (string.IsNullOrWhiteSpace(cfg.Model))
            errors.Add($"[{name}] Model is required.");

        // Cloud providers require API keys
        var needsKey = cfg.Provider.ToLowerInvariant() is "openai" or "azure" or "gemini" or "groq" or "cerebras" or "openrouter";
        if (needsKey && string.IsNullOrWhiteSpace(cfg.ApiKey))
            errors.Add($"[{name}] ApiKey is required for provider '{cfg.Provider}'.");

        if (cfg.TimeoutSeconds <= 0)
            errors.Add($"[{name}] TimeoutSeconds must be > 0.");

        if (cfg.MaxTokens <= 0)
            errors.Add($"[{name}] MaxTokens must be > 0.");
    }

    static void ValidateEmbedding(EmbeddingConfig cfg, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(cfg.BaseUrl))
            errors.Add("[Embedding] BaseUrl is required.");

        if (string.IsNullOrWhiteSpace(cfg.Model))
            errors.Add("[Embedding] Model is required.");

        if (cfg.Dimensions <= 0)
            errors.Add("[Embedding] Dimensions must be > 0.");

        var needsKey = cfg.Provider.ToLowerInvariant() is not "ollama";
        if (needsKey && string.IsNullOrWhiteSpace(cfg.ApiKey))
            errors.Add($"[Embedding] ApiKey is required for provider '{cfg.Provider}'.");
    }
}

/// <summary>Thrown when AiLib configuration is invalid.</summary>
public class AiConfigException : Exception
{
    public List<string> Errors { get; }

    public AiConfigException(List<string> errors)
        : base($"AiLib configuration invalid:\n  • {string.Join("\n  • ", errors)}")
    {
        Errors = errors;
    }
}
