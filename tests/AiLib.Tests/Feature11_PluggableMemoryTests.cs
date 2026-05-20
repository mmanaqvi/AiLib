using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature11_PluggableMemoryTests : IDisposable
{
    private readonly string _tempDir;

    public Feature11_PluggableMemoryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ailib_mem_{Guid.NewGuid():N}");
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }

    // --- NullMemoryStore ---

    [Fact]
    public void NullMemoryStore_SaveDoesNothing()
    {
        var store = new NullMemoryStore();
        store.Save(new AiMemoryEntry { Response = "test" });

        Assert.Null(store.GetLastEntry());
        Assert.Empty(store.GetGoodEntries());
    }

    [Fact]
    public void NullMemoryStore_FindSimilar_ReturnsEmpty()
    {
        var store = new NullMemoryStore();
        Assert.Empty(store.FindSimilar("type", ["tag"]));
    }

    [Fact]
    public void NullMemoryStore_FindApprovedByKey_ReturnsNull()
    {
        var store = new NullMemoryStore();
        Assert.Null(store.FindApprovedByKey("key"));
    }

    [Fact]
    public void NullMemoryStore_KnowledgeBase_ReturnsEmpty()
    {
        var store = new NullMemoryStore();
        store.SaveKnowledgeBase("data");
        Assert.Equal("", store.GetKnowledgeBase());
    }

    // --- Custom MemoryStoreBase ---

    [Fact]
    public void CustomStore_SaveAndRetrieve()
    {
        var store = new InMemoryTestStore();
        store.Save(new AiMemoryEntry { Type = "test", Response = "answer", Rating = 1 });

        var entries = store.GetGoodEntries();
        Assert.Single(entries);
        Assert.Equal("answer", entries[0].Response);
    }

    [Fact]
    public void CustomStore_Rate_UpdatesEntry()
    {
        var store = new InMemoryTestStore();
        var entry = new AiMemoryEntry { Type = "test", Response = "data" };
        store.Save(entry);

        store.Rate(entry.Id, 5);

        var good = store.GetGoodEntries();
        Assert.Single(good);
        Assert.Equal(5, good[0].Rating);
    }

    [Fact]
    public void CustomStore_SetCurated_MarksEntry()
    {
        var store = new InMemoryTestStore();
        var entry = new AiMemoryEntry { Type = "test", Response = "gold standard" };
        store.Save(entry);

        store.SetCurated(entry.Id, true);

        var curated = store.GetCuratedExamples("test");
        Assert.Single(curated);
    }

    [Fact]
    public void CustomStore_FindSimilar_MatchesByTags()
    {
        var store = new InMemoryTestStore();
        store.Save(new AiMemoryEntry { Type = "err", Response = "timeout fix", Tags = ["timeout", "network"], Rating = 1 });
        store.Save(new AiMemoryEntry { Type = "err", Response = "auth fix", Tags = ["auth"], Rating = 1 });

        var results = store.FindSimilar("err", ["timeout"], maxResults: 1);

        Assert.Single(results);
        Assert.Equal("timeout fix", results[0].Response);
    }

    [Fact]
    public void CustomStore_KnowledgeBase_PersistsAndRetrieves()
    {
        var store = new InMemoryTestStore();
        store.SaveKnowledgeBase("Important knowledge");

        Assert.Equal("Important knowledge", store.GetKnowledgeBase());
    }

    [Fact]
    public void CustomStore_Deduplication_SkipsNearDuplicates()
    {
        var store = new InMemoryTestStore();
        var entry1 = new AiMemoryEntry { Type = "t", PromptSummary = "same", Response = "r1", CacheKey = "k" };
        var entry2 = new AiMemoryEntry { Type = "t", PromptSummary = "same", Response = "r2", CacheKey = "k" };

        store.Save(entry1);
        store.Save(entry2); // should be deduped

        var stats = store.GetUsageStats();
        Assert.Equal(1, stats.TotalCalls);
    }

    // --- AiMemoryStore (file-based) ---

    [Fact]
    public void AiMemoryStore_SaveAndRetrieve()
    {
        var store = new AiMemoryStore(_tempDir);
        store.Save(new AiMemoryEntry { Type = "ask", Response = "persisted", Rating = 1 });
        Thread.Sleep(100); // wait for async persist

        var entries = store.GetGoodEntries();
        Assert.Single(entries);
        Assert.Equal("persisted", entries[0].Response);
    }

    [Fact]
    public void AiMemoryStore_KnowledgeBase_Persists()
    {
        var store = new AiMemoryStore(_tempDir);
        store.SaveKnowledgeBase("KB content");

        Assert.Equal("KB content", store.GetKnowledgeBase());
    }

    [Fact]
    public void AiMemoryStore_UsageStats_Tracks()
    {
        var store = new AiMemoryStore(_tempDir);
        store.Save(new AiMemoryEntry { Type = "ask", Provider = "gemini", Response = "r1" });
        store.Save(new AiMemoryEntry { Type = "explain", Provider = "ollama", Response = "r2" });

        var stats = store.GetUsageStats();

        Assert.Equal(2, stats.TotalCalls);
    }

    // --- Builder WithMemoryStore ---

    [Fact]
    public void Builder_WithMemoryStore_UsesCustomStore()
    {
        var custom = new InMemoryTestStore();
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithMemoryStore(custom)
            .Build();

        Assert.Same(custom, ai.Memory);
    }

    [Fact]
    public void Builder_WithMemoryDir_CreatesAiMemoryStore()
    {
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithMemoryDir(_tempDir)
            .Build();

        Assert.IsType<AiMemoryStore>(ai.Memory);
    }

    [Fact]
    public void Builder_NoMemory_UsesNullStore()
    {
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .Build();

        Assert.IsType<NullMemoryStore>(ai.Memory);
    }

    // --- Helper: In-memory MemoryStoreBase implementation ---

    private class InMemoryTestStore : MemoryStoreBase
    {
        private List<AiMemoryEntry> _entries = [];
        private string _kb = "";

        public InMemoryTestStore() : base() { }
        protected override List<AiMemoryEntry> LoadEntries() => _entries;
        protected override void PersistEntries(List<AiMemoryEntry> entries) => _entries = entries;
        protected override string LoadKnowledgeBase() => _kb;
        protected override void PersistKnowledgeBase(string kb) => _kb = kb;
    }
}
