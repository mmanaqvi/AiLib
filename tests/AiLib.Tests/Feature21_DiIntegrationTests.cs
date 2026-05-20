using AiLib;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AiLib.Tests;

public class Feature21_DiIntegrationTests
{
    [Fact]
    public void AddAiLib_WithAction_RegistersSingleton()
    {
        var services = new ServiceCollection();

        services.AddAiLib(b =>
        {
            b.WithConfig(new AiProviderConfig());
        });

        var provider = services.BuildServiceProvider();
        var ai = provider.GetService<AiService>();

        Assert.NotNull(ai);
    }

    [Fact]
    public void AddAiLib_RegistersMemory()
    {
        var services = new ServiceCollection();
        services.AddAiLib(b => b.WithConfig(new AiProviderConfig()));

        var provider = services.BuildServiceProvider();
        var memory = provider.GetService<IAiMemoryStore>();

        Assert.NotNull(memory);
    }

    [Fact]
    public void AddAiLib_RegistersCostTracker()
    {
        var services = new ServiceCollection();
        services.AddAiLib(b => b.WithConfig(new AiProviderConfig()));

        var provider = services.BuildServiceProvider();
        var costs = provider.GetService<CostTracker>();

        Assert.NotNull(costs);
    }

    [Fact]
    public void AddAiLib_RegistersGuardrails()
    {
        var services = new ServiceCollection();
        services.AddAiLib(b => b.WithConfig(new AiProviderConfig()));

        var provider = services.BuildServiceProvider();
        var guardrails = provider.GetService<OutputGuardrails>();

        Assert.NotNull(guardrails);
    }

    [Fact]
    public void AddAiLib_RegistersConversationStore()
    {
        var services = new ServiceCollection();
        services.AddAiLib(b => b.WithConfig(new AiProviderConfig()));

        var provider = services.BuildServiceProvider();
        var conversations = provider.GetService<ConversationStore>();

        Assert.NotNull(conversations);
    }

    [Fact]
    public void AddAiLib_WithConfig_MinimalSetup()
    {
        var services = new ServiceCollection();
        var config = new AiProviderConfig();

        services.AddAiLib(config);

        var provider = services.BuildServiceProvider();
        var ai = provider.GetService<AiService>();

        Assert.NotNull(ai);
    }

    [Fact]
    public void AddAiLib_WithConfigAndMemoryDir()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ailib_di_{Guid.NewGuid():N}");
        try
        {
            var services = new ServiceCollection();
            services.AddAiLib(new AiProviderConfig(), tempDir);

            var provider = services.BuildServiceProvider();
            var ai = provider.GetService<AiService>();

            Assert.NotNull(ai);
            Assert.IsType<AiMemoryStore>(ai!.Memory);
        }
        finally { try { Directory.Delete(tempDir, true); } catch { } }
    }

    [Fact]
    public void AddAiLib_FromConfiguration()
    {
        var configData = new Dictionary<string, string?>
        {
            ["AI:Ollama:Provider"] = "ollama",
            ["AI:Ollama:BaseUrl"] = "http://localhost:11434/api/generate",
            ["AI:Ollama:Model"] = "llama3.1:8b",
            ["AI:Gemini:Provider"] = "gemini",
            ["AI:Gemini:BaseUrl"] = "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash:generateContent",
            ["AI:Gemini:ApiKey"] = "test-key",
            ["AI:Gemini:Model"] = "gemini-flash"
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();

        var services = new ServiceCollection();
        services.AddAiLib(configuration.GetSection("AI"));

        var provider = services.BuildServiceProvider();
        var ai = provider.GetService<AiService>();

        Assert.NotNull(ai);
    }

    [Fact]
    public void AddAiLib_FromConfiguration_BindsModel()
    {
        var configData = new Dictionary<string, string?>
        {
            ["AI:Ollama:Model"] = "custom-model"
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();

        var services = new ServiceCollection();
        services.AddAiLib(configuration.GetSection("AI"));

        var provider = services.BuildServiceProvider();
        var ai = provider.GetService<AiService>();

        Assert.Equal("custom-model", ai!.Config.Ollama.Model);
    }

    [Fact]
    public void AddAiLib_WithGuardrails_InBuilder()
    {
        var services = new ServiceCollection();
        services.AddAiLib(b =>
        {
            b.WithConfig(new AiProviderConfig());
            b.WithGuardrails(g => g.AddRule("test", (_, r) => r.Length > 0, "Cannot be empty"));
        });

        var provider = services.BuildServiceProvider();
        var guardrails = provider.GetRequiredService<OutputGuardrails>();

        Assert.False(guardrails.Validate("", "").Passed);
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
    public void AddAiLib_WithHttpClientFactory()
    {
        var services = new ServiceCollection();
        services.AddHttpClient();
        services.AddAiLib(new AiProviderConfig(), null, b =>
        {
            b.WithGuardrails(g => g.AddPiiRule());
        });

        var provider = services.BuildServiceProvider();
        var ai = provider.GetService<AiService>();

        Assert.NotNull(ai);
    }
}
