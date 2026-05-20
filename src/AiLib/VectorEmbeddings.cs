using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;

namespace AiLib;

/// <summary>Configuration for the embedding model used for vector search.</summary>
public class EmbeddingConfig
{
    /// <summary>"ollama", "openai", "gemini", or any OpenAI-compatible endpoint.</summary>
    public string Provider { get; set; } = "ollama";
    public string BaseUrl { get; set; } = "http://localhost:11434/api/embed";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "nomic-embed-text";
    public int Dimensions { get; set; } = 768;
    public int TimeoutSeconds { get; set; } = 30;
}

/// <summary>Generates vector embeddings from text.</summary>
public interface IEmbeddingProvider
{
    Task<float[]?> EmbedAsync(string text, CancellationToken ct = default);
    Task<float[][]?> EmbedBatchAsync(List<string> texts, CancellationToken ct = default);
}

/// <summary>Embedding provider that supports Ollama and OpenAI-compatible APIs.</summary>
public class EmbeddingProvider : IEmbeddingProvider
{
    private readonly EmbeddingConfig _config;
    private readonly HttpClient _http;
    private readonly Action<string>? _onError;

    public EmbeddingProvider(EmbeddingConfig config, HttpClient? http = null, Action<string>? onError = null)
    {
        _config = config;
        _http = http ?? new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds);
        _onError = onError;
    }

    public async Task<float[]?> EmbedAsync(string text, CancellationToken ct = default)
    {
        try
        {
            return _config.Provider.ToLowerInvariant() switch
            {
                "ollama" => await EmbedOllama(text, ct),
                "gemini" => await EmbedGemini(text, ct),
                _ => await EmbedOpenAiCompatible(text, ct)
            };
        }
        catch (Exception ex)
        {
            _onError?.Invoke($"Embed failed: {ex.Message}");
            return null;
        }
    }

    public async Task<float[][]?> EmbedBatchAsync(List<string> texts, CancellationToken ct = default)
    {
        try
        {
            return _config.Provider.ToLowerInvariant() switch
            {
                "ollama" => await EmbedOllamaBatch(texts, ct),
                _ => await EmbedOpenAiCompatibleBatch(texts, ct)
            };
        }
        catch (Exception ex)
        {
            _onError?.Invoke($"EmbedBatch failed: {ex.Message}");
            return null;
        }
    }

    async Task<float[]?> EmbedOllama(string text, CancellationToken ct)
    {
        var req = new { model = _config.Model, input = text };
        var json = JsonConvert.SerializeObject(req);
        var response = await _http.PostAsync(_config.BaseUrl, new StringContent(json, Encoding.UTF8, "application/json"), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) return null;
        var jObj = JObject.Parse(body);
        var embeddings = jObj["embeddings"]?[0]?.ToObject<float[]>();
        return embeddings;
    }

    async Task<float[][]?> EmbedOllamaBatch(List<string> texts, CancellationToken ct)
    {
        var req = new { model = _config.Model, input = texts };
        var json = JsonConvert.SerializeObject(req);
        var response = await _http.PostAsync(_config.BaseUrl, new StringContent(json, Encoding.UTF8, "application/json"), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) return null;
        var jObj = JObject.Parse(body);
        var embeddings = jObj["embeddings"]?.ToObject<float[][]>();
        return embeddings;
    }

    async Task<float[]?> EmbedOpenAiCompatible(string text, CancellationToken ct)
    {
        var req = new { model = _config.Model, input = text };
        var json = JsonConvert.SerializeObject(req);
        var httpReq = new HttpRequestMessage(HttpMethod.Post, _config.BaseUrl)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrEmpty(_config.ApiKey))
            httpReq.Headers.Add("Authorization", $"Bearer {_config.ApiKey}");
        var response = await _http.SendAsync(httpReq, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) return null;
        var jObj = JObject.Parse(body);
        return jObj["data"]?[0]?["embedding"]?.ToObject<float[]>();
    }

    async Task<float[][]?> EmbedOpenAiCompatibleBatch(List<string> texts, CancellationToken ct)
    {
        var req = new { model = _config.Model, input = texts };
        var json = JsonConvert.SerializeObject(req);
        var httpReq = new HttpRequestMessage(HttpMethod.Post, _config.BaseUrl)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrEmpty(_config.ApiKey))
            httpReq.Headers.Add("Authorization", $"Bearer {_config.ApiKey}");
        var response = await _http.SendAsync(httpReq, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) return null;
        var jObj = JObject.Parse(body);
        var data = jObj["data"] as JArray;
        if (data == null) return null;
        return data.Select(d => d["embedding"]?.ToObject<float[]>()!).ToArray();
    }

    async Task<float[]?> EmbedGemini(string text, CancellationToken ct)
    {
        var req = new { model = $"models/{_config.Model}", content = new { parts = new[] { new { text } } } };
        var json = JsonConvert.SerializeObject(req);
        var url = _config.BaseUrl + ((_config.BaseUrl.Contains("?") ? "&" : "?") + "key=" + _config.ApiKey);
        var response = await _http.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) return null;
        var jObj = JObject.Parse(body);
        return jObj["embedding"]?["values"]?.ToObject<float[]>();
    }
}

/// <summary>
/// Abstraction for vector storage and similarity search.
/// Implement this to use external vector databases (Qdrant, pgvector, Pinecone, etc.).
/// </summary>
public interface IVectorStore
{
    int Count { get; }
    void Store(string id, float[] embedding);
    void Remove(string id);
    bool HasEmbedding(string id);
    /// <summary>Find top-N most similar vectors. Returns (id, similarity) sorted descending.</summary>
    List<(string id, float similarity)> Search(float[] query, int topK = 5, HashSet<string>? filterIds = null);
    /// <summary>Search with metadata filter. Default implementation ignores metadata and delegates to Search.</summary>
    List<(string id, float similarity)> Search(float[] query, int topK, HashSet<string>? filterIds, Dictionary<string, string>? metadataFilter) =>
        Search(query, topK, filterIds);
}

/// <summary>
/// In-memory vector store that persists embeddings to disk.
/// Performs cosine similarity search over stored vectors.
/// </summary>
public class VectorStore : IVectorStore
{
    private readonly string _filePath;
    private readonly Action<string>? _onError;
    private Dictionary<string, float[]> _vectors = new(); // memoryId → embedding
    private readonly object _lock = new();

    public VectorStore(string filePath, Action<string>? onError = null)
    {
        _filePath = filePath;
        _onError = onError;
        Load();
    }

    public int Count { get { lock (_lock) { return _vectors.Count; } } }

    public void Store(string id, float[] embedding)
    {
        lock (_lock)
        {
            _vectors[id] = embedding;
            PersistAsync();
        }
    }

    public void Remove(string id)
    {
        lock (_lock)
        {
            _vectors.Remove(id);
        }
    }

    public bool HasEmbedding(string id)
    {
        lock (_lock) { return _vectors.ContainsKey(id); }
    }

    public List<(string id, float similarity)> Search(float[] query, int topK = 5, HashSet<string>? filterIds = null)
    {
        lock (_lock)
        {
            var results = new List<(string id, float sim)>();
            foreach (var (id, vec) in _vectors)
            {
                if (filterIds != null && !filterIds.Contains(id)) continue;
                var sim = CosineSimilarity(query, vec);
                results.Add((id, sim));
            }
            return results
                .OrderByDescending(r => r.sim)
                .Take(topK)
                .ToList();
        }
    }

    public List<(string id, float similarity)> Search(float[] query, int topK, HashSet<string>? filterIds, Dictionary<string, string>? metadataFilter)
    {
        // In-memory store doesn't support metadata filtering — delegates to basic search
        return Search(query, topK, filterIds);
    }

    /// <summary>Cosine similarity between two vectors. Returns value in [-1, 1].</summary>
    public static float CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0f;

        float dot = 0f, normA = 0f, normB = 0f;
        for (int i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        var denom = MathF.Sqrt(normA) * MathF.Sqrt(normB);
        return denom == 0f ? 0f : dot / denom;
    }

    void Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return;
            var json = File.ReadAllText(_filePath);
            _vectors = JsonConvert.DeserializeObject<Dictionary<string, float[]>>(json) ?? new();
        }
        catch (Exception ex)
        {
            _vectors = new();
            _onError?.Invoke($"VectorStore.Load: {ex.Message}");
        }
    }

    void PersistAsync()
    {
        // Fire-and-forget persist to avoid blocking the caller
        _ = Task.Run(() =>
        {
            try
            {
                string json;
                lock (_lock) { json = JsonConvert.SerializeObject(_vectors); }
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex) { _onError?.Invoke($"VectorStore.Persist: {ex.Message}"); }
        });
    }
}
