using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature06_RagTests
{
    // --- BM25 Keyword Search ---

    [Fact]
    public void Bm25_AddAndSearch_FindsRelevantDoc()
    {
        var index = new Bm25Index();
        index.AddOrUpdate("doc1", "HBase timeout error during profile sync");
        index.AddOrUpdate("doc2", "Redshift connection pool exhausted");
        index.AddOrUpdate("doc3", "Profile data mismatch between sources");

        var results = index.Search("HBase timeout", topK: 2);

        Assert.NotEmpty(results);
        Assert.Equal("doc1", results[0].id);
    }

    [Fact]
    public void Bm25_EmptyQuery_ReturnsEmpty()
    {
        var index = new Bm25Index();
        index.AddOrUpdate("doc1", "some content");

        var results = index.Search("", topK: 5);

        Assert.Empty(results);
    }

    [Fact]
    public void Bm25_Remove_ExcludesFromResults()
    {
        var index = new Bm25Index();
        index.AddOrUpdate("a", "network timeout error");
        index.AddOrUpdate("b", "network connection refused");

        index.Remove("a");
        var results = index.Search("network");

        Assert.Single(results);
        Assert.Equal("b", results[0].id);
    }

    [Fact]
    public void Bm25_FilterIds_RestrictsSearch()
    {
        var index = new Bm25Index();
        index.AddOrUpdate("a", "timeout error");
        index.AddOrUpdate("b", "timeout warning");
        index.AddOrUpdate("c", "timeout critical");

        var results = index.Search("timeout", topK: 10, filterIds: new HashSet<string> { "b", "c" });

        Assert.Equal(2, results.Count);
        Assert.DoesNotContain(results, r => r.id == "a");
    }

    // --- Vector Store ---

    [Fact]
    public void VectorStore_StoreAndSearch_FindsSimilar()
    {
        var store = new VectorStore(Path.GetTempFileName());
        store.Store("a", [1f, 0f, 0f]);
        store.Store("b", [0f, 1f, 0f]);
        store.Store("c", [0.9f, 0.1f, 0f]);

        var results = store.Search([1f, 0f, 0f], topK: 2);

        Assert.Equal(2, results.Count);
        Assert.Equal("a", results[0].id);
        Assert.Equal("c", results[1].id);
    }

    [Fact]
    public void VectorStore_CosineSimilarity_IdenticalVectors_Returns1()
    {
        var sim = VectorStore.CosineSimilarity([1f, 2f, 3f], [1f, 2f, 3f]);
        Assert.Equal(1f, sim, precision: 5);
    }

    [Fact]
    public void VectorStore_CosineSimilarity_OrthogonalVectors_Returns0()
    {
        var sim = VectorStore.CosineSimilarity([1f, 0f, 0f], [0f, 1f, 0f]);
        Assert.Equal(0f, sim, precision: 5);
    }

    [Fact]
    public void VectorStore_HasEmbedding_ReturnsTrueAfterStore()
    {
        var store = new VectorStore(Path.GetTempFileName());
        store.Store("x", [1f, 0f]);

        Assert.True(store.HasEmbedding("x"));
        Assert.False(store.HasEmbedding("y"));
    }

    [Fact]
    public void VectorStore_Remove_ExcludesFromSearch()
    {
        var store = new VectorStore(Path.GetTempFileName());
        store.Store("a", [1f, 0f]);
        store.Store("b", [0.9f, 0.1f]);

        store.Remove("a");

        Assert.Equal(1, store.Count);
        var results = store.Search([1f, 0f], topK: 5);
        Assert.Single(results);
        Assert.Equal("b", results[0].id);
    }

    // --- Hybrid Search (RRF Fusion) ---

    [Fact]
    public void HybridSearcher_BM25Only_WhenNoVectorStore()
    {
        var bm25 = new Bm25Index();
        bm25.AddOrUpdate("doc1", "authentication failure login error");
        bm25.AddOrUpdate("doc2", "network timeout connection");

        var searcher = new HybridSearcher(bm25, null, null);

        Assert.False(searcher.HasVectorSearch);
        var results = searcher.Search("authentication error");
        Assert.NotEmpty(results);
        Assert.Equal("doc1", results[0].id);
    }

    [Fact]
    public void HybridSearcher_CombinesBM25AndVector_WhenBothAvailable()
    {
        var bm25 = new Bm25Index();
        bm25.AddOrUpdate("a", "database connection timeout");
        bm25.AddOrUpdate("b", "network latency spike");

        var vectorStore = new VectorStore(Path.GetTempFileName());
        vectorStore.Store("a", [0.5f, 0.5f, 0f]);
        vectorStore.Store("b", [0.9f, 0.1f, 0f]);

        // Use a fake embedder that returns a fixed vector
        var embedder = new FakeEmbeddingProvider([0.8f, 0.2f, 0f]);
        var searcher = new HybridSearcher(bm25, vectorStore, embedder);

        Assert.True(searcher.HasVectorSearch);
        var results = searcher.Search("database timeout");
        Assert.NotEmpty(results);
    }

    [Fact]
    public void HybridSearcher_FilterIds_Respected()
    {
        var bm25 = new Bm25Index();
        bm25.AddOrUpdate("a", "error timeout");
        bm25.AddOrUpdate("b", "error timeout");
        bm25.AddOrUpdate("c", "error timeout");

        var searcher = new HybridSearcher(bm25, null, null);
        var results = searcher.Search("error", topK: 10, filterIds: new HashSet<string> { "b" });

        Assert.Single(results);
        Assert.Equal("b", results[0].id);
    }

    // --- Memory-based RAG ---

    [Fact]
    public void MemoryStore_FindSimilar_ReturnsMatchingEntries()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ailib_rag_{Guid.NewGuid():N}");
        try
        {
            var store = new AiMemoryStore(tempDir);
            store.Save(new AiMemoryEntry
            {
                Type = "error", PromptSummary = "timeout", Response = "Check network",
                Tags = ["timeout", "network"], Rating = 1
            });
            store.Save(new AiMemoryEntry
            {
                Type = "error", PromptSummary = "auth fail", Response = "Check credentials",
                Tags = ["auth", "login"], Rating = 1
            });

            // Wait for async persist
            Thread.Sleep(100);

            var results = store.FindSimilar("error", ["timeout", "network"], maxResults: 1);

            Assert.Single(results);
            Assert.Contains("network", results[0].Response);
        }
        finally { try { Directory.Delete(tempDir, true); } catch { } }
    }

    [Fact]
    public void MemoryStore_FindApprovedByKey_ReturnsCachedEntry()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ailib_rag2_{Guid.NewGuid():N}");
        try
        {
            var store = new AiMemoryStore(tempDir);
            store.Save(new AiMemoryEntry
            {
                Type = "ask", Prompt = "test", Response = "cached answer",
                CacheKey = "key123", Rating = 1
            });
            Thread.Sleep(100);

            var cached = store.FindApprovedByKey("key123");

            Assert.NotNull(cached);
            Assert.Equal("cached answer", cached!.Response);
        }
        finally { try { Directory.Delete(tempDir, true); } catch { } }
    }

    [Fact]
    public void UseRag_DefaultsToTrue()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama");

        Assert.True(client.UseRag);
    }

    [Fact]
    public void WithoutRag_DisablesRag()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var client = ai.Client("ollama").WithoutRag();

        Assert.False(client.UseRag);
    }

    // --- Helper ---

    private class FakeEmbeddingProvider : IEmbeddingProvider
    {
        private readonly float[] _fixedVector;
        public FakeEmbeddingProvider(float[] fixedVector) => _fixedVector = fixedVector;
        public Task<float[]?> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult<float[]?>(_fixedVector);
        public Task<float[][]?> EmbedBatchAsync(List<string> texts, CancellationToken ct = default)
            => Task.FromResult<float[][]?>(texts.Select(_ => _fixedVector).ToArray());
    }
}
