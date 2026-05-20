using System.Net.Http.Headers;
using AiLib.Metrics.Providers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AiLib.Metrics;

public static class LlmMetricsServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="LlmMetricsStore"/>, provider parsers, and <see cref="IAiMetricsRecorder"/>.
    /// Registers named HttpClient <c>OpenRouter</c> for OpenRouter quota calls (configure <c>Ai:OpenRouter:ApiKey</c>).
    /// </summary>
    public static IServiceCollection AddLlmMetrics(
        this IServiceCollection services,
        IConfiguration configuration,
        int maxHistorySize = 1000,
        int? geminiDailyTokenLimit = null)
    {
        services.AddSingleton(_ => new LlmMetricsStore(maxHistorySize));
        services.AddSingleton(sp =>
            new GeminiMetricsParser(sp.GetRequiredService<LlmMetricsStore>(), geminiDailyTokenLimit));
        services.AddSingleton(sp =>
            new GroqMetricsParser(sp.GetRequiredService<LlmMetricsStore>()));
        services.AddSingleton(sp =>
            new OpenAiCompatibleChatMetricsParser(sp.GetRequiredService<LlmMetricsStore>()));

        services.AddHttpClient("OpenRouter", (sp, client) =>
        {
            var section = configuration.GetSection("Ai:OpenRouter");
            client.BaseAddress = new Uri("https://openrouter.ai/");
            client.Timeout = TimeSpan.FromSeconds(60);
            var key = section["ApiKey"];
            if (!string.IsNullOrWhiteSpace(key))
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        });

        services.AddSingleton(sp =>
            new OpenRouterMetricsParser(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient("OpenRouter"),
                sp.GetRequiredService<LlmMetricsStore>()));

        services.AddSingleton<IAiMetricsRecorder, AiLlmMetricsRecorder>();
        return services;
    }
}
