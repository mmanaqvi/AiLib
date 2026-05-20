using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature15_ConfigValidationTests
{
    // --- Ollama (no API key needed) ---

    [Fact]
    public void Validate_OllamaDefaults_NoErrors()
    {
        var config = new AiProviderConfig();
        var errors = ConfigValidator.Validate(config, "ollama");

        Assert.Empty(errors);
    }

    // --- Cloud providers require API key ---

    [Theory]
    [InlineData("gemini")]
    [InlineData("groq")]
    [InlineData("openai")]
    [InlineData("cerebras")]
    [InlineData("openrouter")]
    public void Validate_CloudProvider_MissingApiKey_Error(string provider)
    {
        var config = new AiProviderConfig();
        var cfg = config.GetConfig(provider);
        cfg.ApiKey = "";

        var errors = ConfigValidator.Validate(config, provider);

        Assert.Contains(errors, e => e.Contains("ApiKey"));
    }

    // --- Missing BaseUrl ---

    [Fact]
    public void Validate_MissingBaseUrl_Error()
    {
        var config = new AiProviderConfig();
        config.Ollama.BaseUrl = "";

        var errors = ConfigValidator.Validate(config, "ollama");

        Assert.Contains(errors, e => e.Contains("BaseUrl"));
    }

    // --- Missing Model ---

    [Fact]
    public void Validate_MissingModel_Error()
    {
        var config = new AiProviderConfig();
        config.Ollama.Model = "";

        var errors = ConfigValidator.Validate(config, "ollama");

        Assert.Contains(errors, e => e.Contains("Model"));
    }

    // --- Invalid TimeoutSeconds ---

    [Fact]
    public void Validate_ZeroTimeout_Error()
    {
        var config = new AiProviderConfig();
        config.Ollama.TimeoutSeconds = 0;

        var errors = ConfigValidator.Validate(config, "ollama");

        Assert.Contains(errors, e => e.Contains("TimeoutSeconds"));
    }

    // --- Invalid MaxTokens ---

    [Fact]
    public void Validate_ZeroMaxTokens_Error()
    {
        var config = new AiProviderConfig();
        config.Ollama.MaxTokens = 0;

        var errors = ConfigValidator.Validate(config, "ollama");

        Assert.Contains(errors, e => e.Contains("MaxTokens"));
    }

    // --- Multiple providers ---

    [Fact]
    public void Validate_MultipleProviders_CollectsAllErrors()
    {
        var config = new AiProviderConfig();
        config.Gemini.ApiKey = "";
        config.OpenAI.ApiKey = "";

        var errors = ConfigValidator.Validate(config, "gemini", "openai");

        Assert.True(errors.Count >= 2);
        Assert.Contains(errors, e => e.Contains("gemini"));
        Assert.Contains(errors, e => e.Contains("openai"));
    }

    // --- Embedding config ---

    [Fact]
    public void Validate_EmbeddingMissingModel_Error()
    {
        var config = new AiProviderConfig
        {
            Embedding = new EmbeddingConfig { Model = "" }
        };

        var errors = ConfigValidator.Validate(config);

        Assert.Contains(errors, e => e.Contains("[Embedding]") && e.Contains("Model"));
    }

    [Fact]
    public void Validate_EmbeddingMissingBaseUrl_Error()
    {
        var config = new AiProviderConfig
        {
            Embedding = new EmbeddingConfig { BaseUrl = "" }
        };

        var errors = ConfigValidator.Validate(config);

        Assert.Contains(errors, e => e.Contains("[Embedding]") && e.Contains("BaseUrl"));
    }

    // --- ValidateOrThrow ---

    [Fact]
    public void ValidateOrThrow_ThrowsAiConfigException()
    {
        var config = new AiProviderConfig();
        config.Gemini.ApiKey = "";

        var ex = Assert.Throws<AiConfigException>(() =>
            ConfigValidator.ValidateOrThrow(config, "gemini"));

        Assert.NotEmpty(ex.Errors);
        Assert.Contains("ApiKey", ex.Message);
    }

    [Fact]
    public void ValidateOrThrow_DoesNotThrow_WhenValid()
    {
        var config = new AiProviderConfig();
        config.Gemini.ApiKey = "valid-key";

        ConfigValidator.ValidateOrThrow(config, "gemini"); // should not throw
    }

    // --- AiConfigException ---

    [Fact]
    public void AiConfigException_ContainsAllErrors()
    {
        var errors = new List<string> { "Error 1", "Error 2", "Error 3" };
        var ex = new AiConfigException(errors);

        Assert.Equal(3, ex.Errors.Count);
        Assert.Contains("Error 1", ex.Message);
        Assert.Contains("Error 2", ex.Message);
        Assert.Contains("Error 3", ex.Message);
    }

    // --- Builder RequireProviders ---

    [Fact]
    public void RequireProviders_ThrowsOnBuild_WhenInvalid()
    {
        var config = new AiProviderConfig();
        config.Gemini.ApiKey = "";

        Assert.Throws<AiConfigException>(() =>
            new AiServiceBuilder()
                .WithConfig(config)
                .RequireProviders("gemini")
                .Build());
    }

    [Fact]
    public void RequireProviders_Succeeds_WhenValid()
    {
        var config = new AiProviderConfig();
        config.Gemini.ApiKey = "test-key";

        var ai = new AiServiceBuilder()
            .WithConfig(config)
            .RequireProviders("gemini")
            .Build();

        Assert.NotNull(ai);
    }

    [Fact]
    public void RequireProviders_MultipleProviders_AllValidated()
    {
        var config = new AiProviderConfig();
        config.Gemini.ApiKey = "key1";
        config.Groq.ApiKey = ""; // invalid

        Assert.Throws<AiConfigException>(() =>
            new AiServiceBuilder()
                .WithConfig(config)
                .RequireProviders("gemini", "groq")
                .Build());
    }
}
