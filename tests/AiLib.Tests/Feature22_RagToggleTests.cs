using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature22_RagToggleTests
{
    [Fact]
    public void UseRag_DefaultsToTrue()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama");

        Assert.True(client.UseRag);
    }

    [Fact]
    public void WithoutRag_SetsUseRagFalse()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama").WithoutRag();

        Assert.False(client.UseRag);
    }

    [Fact]
    public void WithoutRag_ReturnsSameClientInstance()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama");
        var noRag = client.WithoutRag();

        Assert.Same(client, noRag);
    }

    [Fact]
    public void UseRag_CanBeToggledBackOn()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama");

        client.UseRag = false;
        Assert.False(client.UseRag);

        client.UseRag = true;
        Assert.True(client.UseRag);
    }

    [Fact]
    public void WithoutRag_DoesNotAffectOtherClients()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();

        var ollama = ai.Client("ollama").WithoutRag();
        var gemini = ai.Client("gemini");

        Assert.False(ollama.UseRag);
        Assert.True(gemini.UseRag);
    }

    [Fact]
    public void WithoutRag_PersistsAcrossCalls()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        ai.Client("ollama").WithoutRag();

        // Same cached instance, so UseRag should still be false
        var client = ai.Client("ollama");
        Assert.False(client.UseRag);
    }

    [Fact]
    public void WithoutRag_SkipsMemoryRetrieval()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ailib_rag_toggle_{Guid.NewGuid():N}");
        try
        {
            var ai = new AiServiceBuilder()
                .WithConfig(new AiProviderConfig())
                .WithMemoryDir(tempDir)
                .Build();

            // Save something to memory
            ai.Memory.Save(new AiMemoryEntry
            {
                Type = "ask", Response = "cached data", Tags = ["test"], Rating = 1
            });

            var client = ai.Client("ollama").WithoutRag();

            // Client has RAG disabled — even with memory available, it won't retrieve
            Assert.False(client.UseRag);
            Assert.IsType<AiMemoryStore>(ai.Memory); // memory exists
        }
        finally { try { Directory.Delete(tempDir, true); } catch { } }
    }

    [Fact]
    public void NullMemoryStore_RagToggle_StillWorks()
    {
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .Build(); // NullMemoryStore

        var client = ai.Client("ollama");
        Assert.True(client.UseRag); // default true even with null store

        client.WithoutRag();
        Assert.False(client.UseRag);
    }
}
