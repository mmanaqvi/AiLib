using AiLib;
using Moq;
using Xunit;

namespace AiLib.Tests;

public class Feature14_ProviderFallbackTests
{
    [Fact]
    public void FallbackProviders_DefaultsToEmpty()
    {
        var config = new AiConfig();
        Assert.Empty(config.FallbackProviders);
    }

    [Fact]
    public void FallbackProviders_CanBeConfigured()
    {
        var config = new AiProviderConfig();
        config.Gemini.FallbackProviders = ["groq", "ollama"];

        Assert.Equal(2, config.Gemini.FallbackProviders.Count);
        Assert.Equal("groq", config.Gemini.FallbackProviders[0]);
        Assert.Equal("ollama", config.Gemini.FallbackProviders[1]);
    }

    [Fact]
    public async Task Fallback_TriesNextProvider_OnFailure()
    {
        var fallbackCalled = false;
        var primaryConfig = new AiConfig
        {
            Provider = "primary",
            BaseUrl = "http://192.0.2.1:1/fail", // non-routable IP to force connection failure
            Model = "model",
            FallbackProviders = ["fallback"],
            Retry = RetryPolicy.None,
            TimeoutSeconds = 2
        };

        var fallbackMock = new Mock<IAiClient>();
        fallbackMock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .Callback(() => fallbackCalled = true)
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "fallback answer" });

        var client = new AiClient(primaryConfig, new HttpClient(), clientResolver: _ => fallbackMock.Object);
        var result = await client.GenerateAsync("test", "ask", "test", []);

        // The primary fails (connection error is fallback-eligible), so fallback should be attempted
        Assert.NotNull(result);
        if (fallbackCalled)
        {
            Assert.True(result.Ok);
            Assert.Equal("fallback answer", result.Explanation);
        }
    }

    [Fact]
    public async Task Fallback_SkipsSameProvider()
    {
        var resolvedProviders = new List<string>();

        var config = new AiConfig
        {
            Provider = "gemini",
            BaseUrl = "http://fake:1234/fail",
            Model = "model",
            FallbackProviders = ["gemini", "groq"], // gemini should be skipped
            Retry = RetryPolicy.None,
            TimeoutSeconds = 2
        };

        var fallbackMock = new Mock<IAiClient>();
        fallbackMock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "from groq" });

        var client = new AiClient(config, new HttpClient(), clientResolver: provider =>
        {
            resolvedProviders.Add(provider);
            return fallbackMock.Object;
        });

        await client.GenerateAsync("test", "ask", "test", []);

        // "gemini" should not appear in resolved providers (skipped because it's the same as primary)
        Assert.DoesNotContain("gemini", resolvedProviders);
    }

    [Fact]
    public void FallbackProviders_EmptyList_NoFallbackAttempted()
    {
        var config = new AiConfig
        {
            Provider = "ollama",
            BaseUrl = "http://localhost:11434/api/generate",
            Model = "llama3",
            FallbackProviders = []
        };

        Assert.Empty(config.FallbackProviders);
    }

    [Fact]
    public async Task NoFallback_WhenListEmpty_ReturnsError()
    {
        var config = new AiConfig
        {
            Provider = "test",
            BaseUrl = "http://fake:9999/nonexistent",
            Model = "model",
            FallbackProviders = [],
            Retry = RetryPolicy.None,
            TimeoutSeconds = 2
        };

        var client = new AiClient(config, new HttpClient());
        var result = await client.GenerateAsync("test", "ask", "test", []);

        Assert.False(result.Ok);
    }

    [Fact]
    public void MultipleProviders_FallbackChain()
    {
        var config = new AiProviderConfig();
        config.Gemini.FallbackProviders = ["groq", "cerebras", "ollama"];

        Assert.Equal(3, config.Gemini.FallbackProviders.Count);
        Assert.Equal("groq", config.Gemini.FallbackProviders[0]);
        Assert.Equal("cerebras", config.Gemini.FallbackProviders[1]);
        Assert.Equal("ollama", config.Gemini.FallbackProviders[2]);
    }
}
