namespace AiLib;

/// <summary>
/// Abstraction for memory persistence. Implement this to store AI memory
/// in a custom backend (SQLite, Redis, PostgreSQL, etc.) instead of JSON files.
/// 
/// Usage:
///   public class SqliteMemoryStore : MemoryStoreBase
///   {
///       protected override List&lt;AiMemoryEntry&gt; LoadEntries() => db.Query&lt;AiMemoryEntry&gt;("SELECT * FROM entries");
///       protected override void PersistEntries(List&lt;AiMemoryEntry&gt; entries) => db.BulkUpsert(entries);
///       protected override string LoadKnowledgeBase() => db.GetValue("knowledge_base") ?? "";
///       protected override void PersistKnowledgeBase(string kb) => db.SetValue("knowledge_base", kb);
///   }
///   
///   var ai = new AiServiceBuilder()
///       .WithMemoryStore(new SqliteMemoryStore("data.db"))
///       .Build();
/// </summary>
public interface IMemoryPersistence
{
    List<AiMemoryEntry> LoadEntries();
    void PersistEntries(List<AiMemoryEntry> entries);
    string LoadKnowledgeBase();
    void PersistKnowledgeBase(string kb);
}

/// <summary>
/// Base class for custom memory stores. Handles all the in-memory logic
/// (dedup, scoring, BM25) — you only implement the 4 persistence methods.
/// </summary>
public abstract class MemoryStoreBase : IAiMemoryStore
{
    private List<AiMemoryEntry> _entries = [];
    private string _knowledgeBase = "";
    private readonly object _lock = new();
    private const int MaxEntries = 100;

    protected MemoryStoreBase()
    {
        _entries = LoadEntries();
        _knowledgeBase = LoadKnowledgeBase();
    }

    protected abstract List<AiMemoryEntry> LoadEntries();
    protected abstract void PersistEntries(List<AiMemoryEntry> entries);
    protected abstract string LoadKnowledgeBase();
    protected abstract void PersistKnowledgeBase(string kb);

    public void Save(AiMemoryEntry entry)
    {
        lock (_lock)
        {
            if (IsDuplicate(entry)) return;
            _entries.Add(entry);
            if (_entries.Count > MaxEntries * 2)
                Compact();
            PersistEntries(_entries);
        }
    }

    public void Rate(string id, int rating)
    {
        lock (_lock)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            if (entry != null) { entry.Rating = rating; PersistEntries(_entries); }
        }
    }

    public void SetCurated(string id, bool curated)
    {
        lock (_lock)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            if (entry != null) { entry.Curated = curated; PersistEntries(_entries); }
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
        lock (_lock)
        {
            return _entries
                .Where(e => e.Type == type && e.Rating >= 0 && !string.IsNullOrEmpty(e.Response))
                .Select(e => new { entry = e, score = ComputeScore(e, tags) })
                .Where(x => x.score > 0)
                .OrderByDescending(x => x.entry.Rating)
                .ThenByDescending(x => x.score)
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
        lock (_lock) { return _entries.OrderByDescending(e => e.Timestamp).FirstOrDefault(); }
    }

    public AiUsageStats GetUsageStats()
    {
        lock (_lock)
        {
            var today = DateTime.UtcNow.Date;
            var todayEntries = _entries.Where(e => e.Timestamp.Date == today).ToList();
            return new AiUsageStats
            {
                TotalCalls = _entries.Count,
                TodayCalls = todayEntries.Count,
                CachedResponses = _entries.Count(e => !string.IsNullOrEmpty(e.CacheKey) && e.Rating > 0),
                ThumbsUp = _entries.Count(e => e.Rating > 0),
                ThumbsDown = _entries.Count(e => e.Rating < 0),
                ByType = todayEntries.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.Count()),
                ByProvider = todayEntries
                    .Where(e => !string.IsNullOrEmpty(e.Provider))
                    .GroupBy(e => e.Provider.ToLowerInvariant())
                    .ToDictionary(g => g.Key, g => new ProviderUsage { TodayCalls = g.Count() })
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
            PersistKnowledgeBase(kb);
        }
    }

    bool IsDuplicate(AiMemoryEntry entry)
    {
        if (string.IsNullOrEmpty(entry.Response)) return false;
        if (!string.IsNullOrEmpty(entry.CacheKey))
        {
            var existing = _entries.FirstOrDefault(e =>
                e.CacheKey == entry.CacheKey && e.Type == entry.Type &&
                (DateTime.UtcNow - e.Timestamp).TotalMinutes < 2);
            if (existing != null) return true;
        }
        return _entries.Any(e =>
            e.Type == entry.Type && e.PromptSummary == entry.PromptSummary &&
            !string.IsNullOrEmpty(e.Response) && (DateTime.UtcNow - e.Timestamp).TotalMinutes < 1);
    }

    void Compact()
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
}
