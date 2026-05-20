using AiLib;
using Xunit;

namespace AiLib.Tests;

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

    [Fact]
    public void AddProvider_CaseInsensitiveLookup()
    {
        var config = new AiProviderConfig();
        config.AddProvider("MyProvider", new AiConfig { Provider = "custom", Model = "m1" });

        var cfg = config.GetConfig("myprovider");

        Assert.Equal("custom", cfg.Provider);
    }

    [Fact]
    public void Client_ReturnsDifferentInstances_PerProvider()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();

        var ollama = ai.Client("ollama");
        var gemini = ai.Client("gemini");
        var groq = ai.Client("groq");

        Assert.NotSame(ollama, gemini);
        Assert.NotSame(gemini, groq);
    }

    [Fact]
    public void Client_CachesInstance_ForSameProvider()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();

        var c1 = ai.Client("gemini");
        var c2 = ai.Client("gemini");

        Assert.Same(c1, c2);
    }

    [Fact]
    public void Client_ExposesProviderAndModel()
    {
        var config = new AiProviderConfig();
        config.Groq.Model = "mixtral-8x7b";
        var ai = new AiServiceBuilder().WithConfig(config).Build();

        var client = ai.Client("groq");

        Assert.Equal("groq", client.Provider);
        Assert.Equal("mixtral-8x7b", client.Model);
    }

    [Fact]
    public void UnknownProvider_FallsBackToOllama()
    {
        var config = new AiProviderConfig();
        var cfg = config.GetConfig("nonexistent");

        Assert.Equal("ollama", cfg.Provider);
    }

    [Fact]
    public void FallbackProviders_CanBeConfigured()
    {
        var config = new AiProviderConfig();
        config.Gemini.FallbackProviders = ["groq", "ollama"];

        Assert.Equal(2, config.Gemini.FallbackProviders.Count);
        Assert.Equal("groq", config.Gemini.FallbackProviders[0]);
    }
}
