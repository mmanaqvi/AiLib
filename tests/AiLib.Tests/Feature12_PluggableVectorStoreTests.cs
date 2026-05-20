using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature12_PluggableVectorStoreTests
{
    // --- IVectorStore contract ---

    [Fact]
    public void VectorStore_ImplementsInterface()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        Assert.NotNull(store);
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void VectorStore_StoreAndCount()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        store.Store("a", [1f, 0f, 0f]);
        store.Store("b", [0f, 1f, 0f]);

        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void VectorStore_HasEmbedding()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        store.Store("x", [1f, 0f]);

        Assert.True(store.HasEmbedding("x"));
        Assert.False(store.HasEmbedding("y"));
    }

    [Fact]
    public void VectorStore_Remove()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        store.Store("a", [1f, 0f]);
        store.Store("b", [0f, 1f]);

        store.Remove("a");

        Assert.Equal(1, store.Count);
        Assert.False(store.HasEmbedding("a"));
    }

    [Fact]
    public void VectorStore_Search_ReturnsSortedBySimilarity()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        store.Store("exact", [1f, 0f, 0f]);
        store.Store("close", [0.9f, 0.1f, 0f]);
        store.Store("far", [0f, 0f, 1f]);

        var results = store.Search([1f, 0f, 0f], topK: 3);

        Assert.Equal(3, results.Count);
        Assert.Equal("exact", results[0].id);
        Assert.Equal(1f, results[0].similarity, precision: 4);
        Assert.Equal("close", results[1].id);
        Assert.Equal("far", results[2].id);
    }

    [Fact]
    public void VectorStore_Search_RespectsTopK()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        store.Store("a", [1f, 0f]);
        store.Store("b", [0.9f, 0.1f]);
        store.Store("c", [0.8f, 0.2f]);

        var results = store.Search([1f, 0f], topK: 2);

        Assert.Equal(2, results.Count);
    }

    [Fact]
    public void VectorStore_Search_FilterIds()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        store.Store("a", [1f, 0f]);
        store.Store("b", [0.9f, 0.1f]);
        store.Store("c", [0.8f, 0.2f]);

        var results = store.Search([1f, 0f], topK: 10, filterIds: new HashSet<string> { "b", "c" });

        Assert.Equal(2, results.Count);
        Assert.DoesNotContain(results, r => r.id == "a");
    }

    [Fact]
    public void VectorStore_Search_WithMetadataFilter_DelegatesToBasicSearch()
    {
        IVectorStore store = new VectorStore(Path.GetTempFileName());
        store.Store("a", [1f, 0f]);
        store.Store("b", [0f, 1f]);

        // In-memory store ignores metadata filter
        var results = store.Search([1f, 0f], topK: 5, filterIds: null,
            metadataFilter: new Dictionary<string, string> { ["type"] = "doc" });

        Assert.Equal(2, results.Count);
    }

    // --- Custom IVectorStore ---

    [Fact]
    public void CustomVectorStore_CanBeUsed()
    {
        IVectorStore custom = new FakeVectorStore();
        custom.Store("doc1", [1f, 2f, 3f]);

        Assert.Equal(1, custom.Count);
        Assert.True(custom.HasEmbedding("doc1"));

        var results = custom.Search([1f, 2f, 3f], topK: 1);
        Assert.Single(results);
        Assert.Equal("doc1", results[0].id);
    }

    [Fact]
    public void CustomVectorStore_Remove_Works()
    {
        IVectorStore custom = new FakeVectorStore();
        custom.Store("a", [1f, 0f]);
        custom.Store("b", [0f, 1f]);

        custom.Remove("a");

        Assert.Equal(1, custom.Count);
        Assert.False(custom.HasEmbedding("a"));
    }

    // --- Builder Integration ---

    [Fact]
    public void Builder_WithVectorStore_UsesCustomStore()
    {
        var custom = new FakeVectorStore();
        // VectorStore is used internally by AiMemoryStore, but we can verify the builder accepts it
        // The builder passes it through to the memory layer
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithVectorStore(custom)
            .Build();

        Assert.NotNull(ai);
    }

    // --- Cosine Similarity Edge Cases ---

    [Fact]
    public void CosineSimilarity_ZeroVector_ReturnsZero()
    {
        var sim = VectorStore.CosineSimilarity([0f, 0f, 0f], [1f, 2f, 3f]);
        Assert.Equal(0f, sim);
    }

    [Fact]
    public void CosineSimilarity_DifferentLengths_ReturnsZero()
    {
        var sim = VectorStore.CosineSimilarity([1f, 2f], [1f, 2f, 3f]);
        Assert.Equal(0f, sim);
    }

    [Fact]
    public void CosineSimilarity_EmptyVectors_ReturnsZero()
    {
        var sim = VectorStore.CosineSimilarity([], []);
        Assert.Equal(0f, sim);
    }

    [Fact]
    public void CosineSimilarity_OppositeVectors_ReturnsNegative()
    {
        var sim = VectorStore.CosineSimilarity([1f, 0f], [-1f, 0f]);
        Assert.Equal(-1f, sim, precision: 5);
    }

    // --- Helper ---

    private class FakeVectorStore : IVectorStore
    {
        private readonly Dictionary<string, float[]> _data = new();

        public int Count => _data.Count;
        public void Store(string id, float[] embedding) => _data[id] = embedding;
        public void Remove(string id) => _data.Remove(id);
        public bool HasEmbedding(string id) => _data.ContainsKey(id);

        public List<(string id, float similarity)> Search(float[] query, int topK = 5, HashSet<string>? filterIds = null)
        {
            return _data
                .Where(kvp => filterIds == null || filterIds.Contains(kvp.Key))
                .Select(kvp => (kvp.Key, VectorStore.CosineSimilarity(query, kvp.Value)))
                .OrderByDescending(x => x.Item2)
                .Take(topK)
                .ToList();
        }
    }
}
