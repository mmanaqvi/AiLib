using Newtonsoft.Json;

namespace AiLib;

public class PromptTemplate
{
    public string Id { get; set; } = "";
    public string Version { get; set; } = "1";
    public string Template { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;
    /// <summary>Weight for A/B selection. Higher = more likely to be chosen.</summary>
    public int Weight { get; set; } = 100;
}

public class PromptGroup
{
    public string Name { get; set; } = "";
    public List<PromptTemplate> Variants { get; set; } = [];
}

public class PromptVersionStats
{
    public string PromptId { get; set; } = "";
    public string Version { get; set; } = "";
    public int TotalCalls { get; set; }
    public int ThumbsUp { get; set; }
    public int ThumbsDown { get; set; }
    public double ApprovalRate { get; set; }
}

public class PromptTemplateStore
{
    private Dictionary<string, PromptGroup> _prompts = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _filePath;
    private readonly Action<string>? _onError;
    private readonly Random _rng = new();
    private DateTime _lastModified;

    public PromptTemplateStore(string filePath, Action<string>? onError = null)
    {
        _filePath = filePath;
        _onError = onError;
        Load();
    }

    /// <summary>Get a prompt by name. If multiple active variants exist, selects by weight (A/B).</summary>
    public (string text, string versionTag) Get(string name)
    {
        ReloadIfChanged();

        if (!_prompts.TryGetValue(name, out var group) || group.Variants.Count == 0)
            return ("", $"{name}:missing");

        var active = group.Variants.Where(v => v.Active).ToList();
        if (active.Count == 0)
            return ("", $"{name}:none-active");

        if (active.Count == 1)
            return (active[0].Template, $"{name}:v{active[0].Version}");

        // Weighted random selection for A/B
        var totalWeight = active.Sum(v => v.Weight);
        var roll = _rng.Next(totalWeight);
        var cumulative = 0;
        foreach (var variant in active)
        {
            cumulative += variant.Weight;
            if (roll < cumulative)
                return (variant.Template, $"{name}:v{variant.Version}");
        }

        // Fallback (shouldn't reach here)
        var last = active[^1];
        return (last.Template, $"{name}:v{last.Version}");
    }

    /// <summary>Get a specific version of a prompt (no A/B randomization).</summary>
    public string GetVersion(string name, string version)
    {
        ReloadIfChanged();
        if (!_prompts.TryGetValue(name, out var group)) return "";
        return group.Variants.FirstOrDefault(v => v.Version == version)?.Template ?? "";
    }

    /// <summary>All registered prompt groups.</summary>
    public IReadOnlyDictionary<string, PromptGroup> All => _prompts;

    /// <summary>Compute approval stats per prompt version using memory entries.</summary>
    public List<PromptVersionStats> GetStats(IAiMemoryStore memory)
    {
        var entries = memory.GetGoodEntries(200);
        // Also need all entries (including bad ones) for full stats
        // We'll work with what's available from the interface
        var allGood = memory.GetGoodEntries(500);

        var stats = new Dictionary<string, PromptVersionStats>();

        // Group by PromptVersion field
        foreach (var entry in allGood)
        {
            var key = !string.IsNullOrEmpty(entry.PromptVersion) ? entry.PromptVersion : $"{entry.Type}:v1";
            if (!stats.TryGetValue(key, out var s))
            {
                var parts = key.Split(':');
                s = new PromptVersionStats { PromptId = parts[0], Version = parts.Length > 1 ? parts[1] : "v1" };
                stats[key] = s;
            }
            s.TotalCalls++;
            if (entry.Rating > 0) s.ThumbsUp++;
            else if (entry.Rating < 0) s.ThumbsDown++;
        }

        foreach (var s in stats.Values)
        {
            var rated = s.ThumbsUp + s.ThumbsDown;
            s.ApprovalRate = rated > 0 ? Math.Round(s.ThumbsUp * 100.0 / rated, 1) : 0;
        }

        return stats.Values.OrderBy(s => s.PromptId).ThenBy(s => s.Version).ToList();
    }

    void Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                _prompts = new(StringComparer.OrdinalIgnoreCase);
                return;
            }
            var json = File.ReadAllText(_filePath);
            var groups = JsonConvert.DeserializeObject<Dictionary<string, PromptGroup>>(json);
            _prompts = groups != null
                ? new Dictionary<string, PromptGroup>(groups, StringComparer.OrdinalIgnoreCase)
                : new(StringComparer.OrdinalIgnoreCase);
            _lastModified = File.GetLastWriteTimeUtc(_filePath);
        }
        catch (Exception ex)
        {
            _prompts = new(StringComparer.OrdinalIgnoreCase);
            _onError?.Invoke($"PromptTemplateStore.Load: {ex.Message}");
        }
    }

    void ReloadIfChanged()
    {
        try
        {
            if (!File.Exists(_filePath)) return;
            var mod = File.GetLastWriteTimeUtc(_filePath);
            if (mod > _lastModified)
                Load();
        }
        catch { }
    }
}
