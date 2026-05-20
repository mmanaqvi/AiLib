using Newtonsoft.Json;

namespace AiLib;

public class AiMemoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Type { get; set; } = "";
    public string Provider { get; set; } = "";
    public string PromptSummary { get; set; } = "";
    public string Prompt { get; set; } = "";
    public string Response { get; set; } = "";
    public int Rating { get; set; } = 0;
    public List<string> Tags { get; set; } = [];
    public string CacheKey { get; set; } = "";
    /// <summary>Tracks which prompt template version produced this response (e.g. "explain-error:v2").</summary>
    public string PromptVersion { get; set; } = "";
    /// <summary>When true, this entry is a pinned gold-standard few-shot example that always gets injected for its Type.</summary>
    public bool Curated { get; set; }
}

public interface IAiMemoryStore
{
    void Save(AiMemoryEntry entry);
    void Rate(string id, int rating);
    void SetCurated(string id, bool curated);
    List<AiMemoryEntry> GetCuratedExamples(string type);
    List<AiMemoryEntry> GetAllCurated();
    List<AiMemoryEntry> FindSimilar(string type, List<string> tags, int maxResults = 2);
    AiMemoryEntry? FindApprovedByKey(string cacheKey);
    List<AiMemoryEntry> GetGoodEntries(int max = 20);
    AiMemoryEntry? GetLastEntry();
    AiUsageStats GetUsageStats();
    string GetKnowledgeBase();
    void SaveKnowledgeBase(string kb);
}

public class AiUsageStats
{
    public int TotalCalls { get; set; }
    public int TodayCalls { get; set; }
    public int CachedResponses { get; set; }
    public int ThumbsUp { get; set; }
    public int ThumbsDown { get; set; }
    public Dictionary<string, int> ByType { get; set; } = new();
    public Dictionary<string, ProviderUsage> ByProvider { get; set; } = new();
}

public class ProviderUsage
{
    public int TodayCalls { get; set; }
    public int DailyLimit { get; set; }
    public double PercentUsed { get; set; }
}

public class NullMemoryStore : IAiMemoryStore
{
    public void Save(AiMemoryEntry entry) { }
    public void Rate(string id, int rating) { }
    public void SetCurated(string id, bool curated) { }
    public List<AiMemoryEntry> GetCuratedExamples(string type) => [];
    public List<AiMemoryEntry> GetAllCurated() => [];
    public List<AiMemoryEntry> FindSimilar(string type, List<string> tags, int maxResults = 2) => [];
    public AiMemoryEntry? FindApprovedByKey(string cacheKey) => null;
    public List<AiMemoryEntry> GetGoodEntries(int max = 20) => [];
    public AiMemoryEntry? GetLastEntry() => null;
    public AiUsageStats GetUsageStats() => new();
    public string GetKnowledgeBase() => "";
    public void SaveKnowledgeBase(string kb) { }
}

public class AiMemoryStore : IAiMemoryStore
{
    private readonly string _storeFile;
    private readonly string _knowledgeFile;
    private List<AiMemoryEntry> _entries = [];
    private string _knowledgeBase = "";
    private readonly object _lock = new();
    private readonly Action<string>? _onError;
    private const int MaxEntries = 100;
    private bool _persistPending;
    private readonly object _persistLock = new();

    // Vector search (optional)
    private readonly IEmbeddingProvider? _embedder;
    private readonly IVectorStore? _vectorStore;
    private const float SimilarityThreshold = 0.3f;

    // Hybrid search
    private readonly Bm25Index _bm25Index = new();
    private readonly HybridSearcher? _hybridSearcher;

    // Chunking
    private readonly ChunkStore? _chunkStore;
    private readonly ChunkConfig _chunkConfig;

    public AiMemoryStore(string storeDir, Action<string>? onError = null, IEmbeddingProvider? embedder = null, ChunkConfig? chunkConfig = null, IHydeGenerator? hyde = null)
    {
        _onError = onError;
        _embedder = embedder;
        _chunkConfig = chunkConfig ?? new ChunkConfig();
        Directory.CreateDirectory(storeDir);
        _storeFile = Path.Combine(storeDir, "ai_memory.json");
        _knowledgeFile = Path.Combine(storeDir, "ai_knowledge_base.txt");
        if (embedder != null)
        {
            _vectorStore = new VectorStore(Path.Combine(storeDir, "ai_vectors.json"), onError);
            _chunkStore = new ChunkStore(Path.Combine(storeDir, "ai_chunks.json"), onError);
        }
        _hybridSearcher = new HybridSearcher(_bm25Index, _vectorStore, _embedder, onError) { Hyde = hyde };
        Load();
        RebuildBm25Index();
    }

    /// <summary>Whether vector search is available.</summary>
    public bool HasVectorSearch => _embedder != null && _vectorStore != null;

    /// <summary>Path to the memory store file (for external access).</summary>
    public string StoreFilePath => _storeFile;

    public void Save(AiMemoryEntry entry)
    {
        // Deduplication: skip near-identical entries
        lock (_lock)
        {
            if (IsDuplicate(entry)) return;

            _entries.Add(entry);
            if (_entries.Count > MaxEntries * 2)
            {
                var curated = _entries.Where(e => e.Curated).ToList();
                var rest = _entries
                    .Where(e => !e.Curated && e.Rating > 0 && !string.IsNullOrEmpty(e.Response))
                    .OrderByDescending(e => e.Rating)
                    .ThenByDescending(e => e.Timestamp)
                    .Take(MaxEntries - curated.Count)
                    .ToList();
                _entries = curated.Concat(rest).ToList();
            }
            Persist();
        }

        // Index in BM25
        var docText = BuildSearchableText(entry);
        _bm25Index.AddOrUpdate(entry.Id, docText);

        // Chunk and index asynchronously
        if (_embedder != null && _vectorStore != null && _chunkStore != null)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var textToChunk = $"{entry.Type}: {entry.PromptSummary}\n{entry.Response}";
                    var chunks = TextChunker.Chunk(textToChunk, entry.Id, _chunkConfig);
                    _chunkStore.StoreChunks(chunks);

                    foreach (var chunk in chunks)
                    {
                        _bm25Index.AddOrUpdate(chunk.Id, chunk.Text);
                        var embedding = await _embedder.EmbedAsync(chunk.Text);
                        if (embedding != null)
                            _vectorStore.Store(chunk.Id, embedding);
                    }
                }
                catch (Exception ex) { _onError?.Invoke($"Chunk+embed on save: {ex.Message}"); }
            });
        }
        else if (_embedder != null && _vectorStore != null && !string.IsNullOrEmpty(entry.PromptSummary))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var textToEmbed = $"{entry.Type}: {entry.PromptSummary}";
                    var embedding = await _embedder.EmbedAsync(textToEmbed);
                    if (embedding != null)
                        _vectorStore.Store(entry.Id, embedding);
                }
                catch (Exception ex) { _onError?.Invoke($"Embed on save: {ex.Message}"); }
            });
        }
    }

    bool IsDuplicate(AiMemoryEntry entry)
    {
        if (string.IsNullOrEmpty(entry.Response)) return false;

        if (!string.IsNullOrEmpty(entry.CacheKey))
        {
            var existing = _entries.FirstOrDefault(e =>
                e.CacheKey == entry.CacheKey && e.Type == entry.Type &&
                Math.Abs(e.Prompt.Length - entry.Prompt.Length) < entry.Prompt.Length * 0.1 &&
                (DateTime.UtcNow - e.Timestamp).TotalMinutes < 2);
            if (existing != null) return true;
        }

        return _entries.Any(e =>
            e.Type == entry.Type && e.PromptSummary == entry.PromptSummary &&
            !string.IsNullOrEmpty(e.Response) && (DateTime.UtcNow - e.Timestamp).TotalMinutes < 1);
    }

    public void Rate(string id, int rating)
    {
        lock (_lock)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            if (entry != null) { entry.Rating = rating; Persist(); }
        }
    }

    public void SetCurated(string id, bool curated)
    {
        lock (_lock)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            if (entry != null) { entry.Curated = curated; Persist(); }
        }
    }

    public List<AiMemoryEntry> GetCuratedExamples(string type)
    {
        lock (_lock)
        {
            return _entries
                .Where(e => e.Curated && e.Type == type && !string.IsNullOrEmpty(e.Response))
                .OrderByDescending(e => e.Rating)
                .ThenByDescending(e => e.Timestamp)
                .ToList();
        }
    }

    public List<AiMemoryEntry> GetAllCurated()
    {
        lock (_lock)
        {
            return _entries
                .Where(e => e.Curated && !string.IsNullOrEmpty(e.Response))
                .OrderBy(e => e.Type)
                .ThenByDescending(e => e.Timestamp)
                .ToList();
        }
    }

    public List<AiMemoryEntry> FindSimilar(string type, List<string> tags, int maxResults = 2)
    {
        var queryText = $"{type}: {string.Join(", ", tags.Where(t => !string.IsNullOrEmpty(t)).Take(8))}";

        // Embed query OUTSIDE the lock to avoid blocking on I/O
        float[]? queryVec = null;
        if (_embedder != null && _vectorStore != null && _vectorStore.Count > 0)
        {
            try { queryVec = _embedder.EmbedAsync(queryText).GetAwaiter().GetResult(); }
            catch (Exception ex) { _onError?.Invoke($"FindSimilar embed: {ex.Message}"); }
        }

        lock (_lock)
        {
            var candidates = _entries
                .Where(e => e.Type == type && e.Rating >= 0 && !string.IsNullOrEmpty(e.Response))
                .ToList();
            if (candidates.Count == 0) return [];

            var candidateIds = candidates.Select(e => e.Id).ToHashSet();

            if (_hybridSearcher != null && _bm25Index.Count > 0)
            {
                HashSet<string> searchIds;
                if (_chunkStore != null && _chunkStore.Count > 0)
                {
                    var chunkIds = _chunkStore.GetChunkIdsForParents(candidateIds);
                    searchIds = new HashSet<string>(candidateIds);
                    searchIds.UnionWith(chunkIds);
                }
                else
                {
                    searchIds = candidateIds;
                }

                // Use pre-computed vector to avoid re-embedding inside hybrid searcher
                var ranked = _hybridSearcher.SearchWithVector(queryText, queryVec, maxResults * 4, searchIds);
                if (ranked.Count > 0)
                {
                    var results = new List<AiMemoryEntry>();
                    var seen = new HashSet<string>();
                    foreach (var (id, _) in ranked)
                    {
                        var parentId = _chunkStore?.GetParentId(id) ?? id;
                        if (!seen.Add(parentId)) continue;
                        var entry = candidates.FirstOrDefault(e => e.Id == parentId);
                        if (entry != null)
                            results.Add(entry);
                        if (results.Count >= maxResults) break;
                    }
                    if (results.Count > 0) return results;
                }
            }

            return candidates
                .Select(e => new { entry = e, score = ComputeScore(e, tags) })
                .Where(x => x.score > 0)
                .OrderByDescending(x => x.entry.Rating)
                .ThenByDescending(x => x.score)
                .ThenByDescending(x => x.entry.Timestamp)
                .Take(maxResults)
                .Select(x => x.entry)
                .ToList();
        }
    }

    public AiMemoryEntry? FindApprovedByKey(string cacheKey)
    {
        if (string.IsNullOrEmpty(cacheKey)) return null;
        lock (_lock)
        {
            return _entries
                .Where(e => e.CacheKey == cacheKey && e.Rating > 0 && !string.IsNullOrEmpty(e.Response))
                .OrderByDescending(e => e.Timestamp)
                .FirstOrDefault();
        }
    }

    public List<AiMemoryEntry> GetGoodEntries(int max = 20)
    {
        lock (_lock)
        {
            return _entries
                .Where(e => e.Rating > 0 && !string.IsNullOrEmpty(e.Response))
                .OrderByDescending(e => e.Timestamp)
                .Take(max)
                .ToList();
        }
    }

    public AiMemoryEntry? GetLastEntry()
    {
        lock (_lock)
        {
            return _entries.OrderByDescending(e => e.Timestamp).FirstOrDefault();
        }
    }

    public AiUsageStats GetUsageStats()
    {
        lock (_lock)
        {
            var today = DateTime.UtcNow.Date;
            var todayEntries = _entries.Where(e => e.Timestamp.Date == today).ToList();
            var allEntries = _entries;

            var byProvider = todayEntries
                .Where(e => !string.IsNullOrEmpty(e.Provider))
                .GroupBy(e => e.Provider.ToLowerInvariant())
                .ToDictionary(g => g.Key, g => new ProviderUsage
                {
                    TodayCalls = g.Count(),
                    DailyLimit = 0,
                    PercentUsed = 0
                });

            return new AiUsageStats
            {
                TotalCalls = allEntries.Count,
                TodayCalls = todayEntries.Count,
                CachedResponses = allEntries.Count(e => !string.IsNullOrEmpty(e.CacheKey) && e.Rating > 0),
                ThumbsUp = allEntries.Count(e => e.Rating > 0),
                ThumbsDown = allEntries.Count(e => e.Rating < 0),
                ByType = todayEntries.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.Count()),
                ByProvider = byProvider
            };
        }
    }

    public string GetKnowledgeBase()
    {
        lock (_lock) { return _knowledgeBase; }
    }

    public void SaveKnowledgeBase(string kb)
    {
        lock (_lock)
        {
            _knowledgeBase = kb;
            try { File.WriteAllText(_knowledgeFile, kb); }
            catch (Exception ex) { _onError?.Invoke($"SaveKnowledgeBase: {ex.Message}"); }
        }
    }

    static int ComputeScore(AiMemoryEntry entry, List<string> tags)
    {
        if (tags.Count == 0) return 0;
        var score = 0;
        foreach (var tag in tags)
        {
            if (string.IsNullOrEmpty(tag)) continue;
            if (entry.Tags.Any(t => t.Equals(tag, StringComparison.OrdinalIgnoreCase))) score += 3;
            else if (entry.Tags.Any(t => t.Contains(tag, StringComparison.OrdinalIgnoreCase) || tag.Contains(t, StringComparison.OrdinalIgnoreCase))) score += 1;
        }
        if (entry.Rating > 0) score += 5;
        return score;
    }

    static string BuildSearchableText(AiMemoryEntry entry)
    {
        // Combine all searchable fields into one text for BM25 indexing
        var parts = new List<string> { entry.Type, entry.PromptSummary };
        parts.AddRange(entry.Tags.Where(t => !string.IsNullOrEmpty(t)));
        // Include first 200 chars of response for keyword matching
        if (!string.IsNullOrEmpty(entry.Response))
            parts.Add(entry.Response.Length > 200 ? entry.Response[..200] : entry.Response);
        return string.Join(" ", parts);
    }

    void RebuildBm25Index()
    {
        foreach (var entry in _entries)
        {
            if (string.IsNullOrEmpty(entry.Response)) continue;
            _bm25Index.AddOrUpdate(entry.Id, BuildSearchableText(entry));
        }
    }

    void Load()
    {
        try
        {
            if (File.Exists(_storeFile))
                _entries = JsonConvert.DeserializeObject<List<AiMemoryEntry>>(File.ReadAllText(_storeFile)) ?? [];
            if (File.Exists(_knowledgeFile))
                _knowledgeBase = File.ReadAllText(_knowledgeFile);
        }
        catch (Exception ex)
        {
            _entries = [];
            _onError?.Invoke($"Load: {ex.Message}");
        }
    }

    void Persist()
    {
        // Debounced async persist to avoid blocking callers
        if (_persistPending) return;
        _persistPending = true;
        _ = Task.Run(() =>
        {
            try
            {
                string json;
                lock (_lock) { json = JsonConvert.SerializeObject(_entries, Formatting.Indented); }
                lock (_persistLock) { File.WriteAllText(_storeFile, json); }
            }
            catch (Exception ex) { _onError?.Invoke($"Persist: {ex.Message}"); }
            finally { _persistPending = false; }
        });
    }
}
