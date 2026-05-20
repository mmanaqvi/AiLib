using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AiLib;

/// <summary>
/// Extension methods for registering AiLib services in a DI container.
/// 
/// Usage:
///   // Option 1: From IConfiguration
///   builder.Services.AddAiLib(builder.Configuration.GetSection("AI"));
///   
///   // Option 2: Builder pattern
///   builder.Services.AddAiLib(config => {
///       config.WithConfig(providerConfig);
///       config.WithMemoryDir("./ai_data");
///   });
///   
///   // Then inject:
///   public class MyService(AiService ai) { ... }
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Register AiLib as a singleton with full configuration.</summary>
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

    /// <summary>Register AiLib with a pre-built AiProviderConfig (minimal setup).</summary>
    public static IServiceCollection AddAiLib(this IServiceCollection services, AiProviderConfig config, string? memoryDir = null)
    {
        return services.AddAiLib(b =>
        {
            b.WithConfig(config);
            if (!string.IsNullOrEmpty(memoryDir))
                b.WithMemoryDir(memoryDir);
        });
    }

    /// <summary>
    /// Register AiLib with full DI integration (resolves IHttpClientFactory and ILoggerFactory from the container).
    /// </summary>
    public static IServiceCollection AddAiLib(this IServiceCollection services, AiProviderConfig config, string? memoryDir, Action<AiServiceBuilder>? configure)
    {
        services.AddHttpClient();
        services.AddSingleton(sp =>
        {
            var builder = new AiServiceBuilder()
                .WithConfig(config)
                .WithHttpClientFactory(sp.GetRequiredService<IHttpClientFactory>());

            var loggerFactory = sp.GetService<ILoggerFactory>();
            if (loggerFactory != null)
                builder.WithLoggerFactory(loggerFactory);

            if (!string.IsNullOrEmpty(memoryDir))
                builder.WithMemoryDir(memoryDir);

            configure?.Invoke(builder);
            return builder.Build();
        });
        services.AddSingleton(sp => sp.GetRequiredService<AiService>().Memory);
        services.AddSingleton(sp => sp.GetRequiredService<AiService>().Costs);
        services.AddSingleton(sp => sp.GetRequiredService<AiService>().Guardrails);
        services.AddSingleton(sp => sp.GetRequiredService<AiService>().Conversations);
        return services;
    }

    /// <summary>
    /// Register AiLib from an IConfigurationSection (e.g. builder.Configuration.GetSection("AI")).
    /// Binds Ollama, OpenRouter, Gemini, etc. from config keys matching AiProviderConfig properties.
    /// </summary>
    public static IServiceCollection AddAiLib(this IServiceCollection services, IConfigurationSection section, string? memoryDir = null)
    {
        var config = new AiProviderConfig();
        BindProviderFromSection(section, "Ollama", config.Ollama);
        BindProviderFromSection(section, "OpenRouter", config.OpenRouter);
        BindProviderFromSection(section, "OpenAI", config.OpenAI);
        BindProviderFromSection(section, "Azure", config.Azure);
        BindProviderFromSection(section, "Gemini", config.Gemini);
        BindProviderFromSection(section, "Groq", config.Groq);
        BindProviderFromSection(section, "Cerebras", config.Cerebras);

        var embeddingSection = section.GetSection("Embedding");
        if (embeddingSection.Exists())
        {
            config.Embedding = new EmbeddingConfig();
            embeddingSection.Bind(config.Embedding);
        }

        var chunkingSection = section.GetSection("Chunking");
        if (chunkingSection.Exists())
        {
            config.Chunking = new ChunkConfig();
            chunkingSection.Bind(config.Chunking);
        }

        config.HydeProvider = section["HydeProvider"];

        return services.AddAiLib(config, memoryDir);
    }

    static void BindProviderFromSection(IConfigurationSection parent, string key, AiConfig target)
    {
        var section = parent.GetSection(key);
        if (!section.Exists()) return;
        if (section["Provider"] != null) target.Provider = section["Provider"]!;
        if (section["BaseUrl"] != null) target.BaseUrl = section["BaseUrl"]!;
        if (section["ApiKey"] != null) target.ApiKey = section["ApiKey"]!;
        if (section["Model"] != null) target.Model = section["Model"]!;
        if (section["MaxTokens"] != null) target.MaxTokens = int.Parse(section["MaxTokens"]!);
        if (section["Temperature"] != null) target.Temperature = double.Parse(section["Temperature"]!);
        if (section["TimeoutSeconds"] != null) target.TimeoutSeconds = int.Parse(section["TimeoutSeconds"]!);
        if (section["KeepAlive"] != null) target.KeepAlive = section["KeepAlive"]!;
    }
}
