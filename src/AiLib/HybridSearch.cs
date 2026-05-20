namespace AiLib;

/// <summary>
/// BM25 keyword search implementation for in-memory document scoring.
/// Operates on tokenized text from memory entries.
/// </summary>
public class Bm25Index
{
    private readonly double _k1;
    private readonly double _b;
    private readonly Dictionary<string, DocumentStats> _docs = new();
    private readonly Dictionary<string, int> _docFreq = new(); // term → number of docs containing it
    private double _avgDocLength;
    private int _totalDocs;

    record DocumentStats(string Id, Dictionary<string, int> TermFreqs, int Length);

    public Bm25Index(double k1 = 1.2, double b = 0.75)
    {
        _k1 = k1;
        _b = b;
    }

    public int Count => _totalDocs;

    public void AddOrUpdate(string id, string text)
    {
        var tokens = Tokenize(text);
        var termFreqs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in tokens)
            termFreqs[token] = termFreqs.GetValueOrDefault(token) + 1;

        // Remove old doc stats if updating
        if (_docs.TryGetValue(id, out var old))
        {
            foreach (var term in old.TermFreqs.Keys)
            {
                if (_docFreq.ContainsKey(term))
                {
                    _docFreq[term]--;
                    if (_docFreq[term] <= 0) _docFreq.Remove(term);
                }
            }
            _totalDocs--;
        }

        _docs[id] = new DocumentStats(id, termFreqs, tokens.Length);
        _totalDocs++;

        foreach (var term in termFreqs.Keys)
            _docFreq[term] = _docFreq.GetValueOrDefault(term) + 1;

        // Recompute average doc length
        _avgDocLength = _totalDocs > 0
            ? _docs.Values.Sum(d => (double)d.Length) / _totalDocs
            : 0;
    }

    public void Remove(string id)
    {
        if (!_docs.TryGetValue(id, out var doc)) return;
        foreach (var term in doc.TermFreqs.Keys)
        {
            if (_docFreq.ContainsKey(term))
            {
                _docFreq[term]--;
                if (_docFreq[term] <= 0) _docFreq.Remove(term);
            }
        }
        _docs.Remove(id);
        _totalDocs--;
        _avgDocLength = _totalDocs > 0
            ? _docs.Values.Sum(d => (double)d.Length) / _totalDocs
            : 0;
    }

    /// <summary>Score all documents against a query. Returns (id, score) sorted descending.</summary>
    public List<(string id, double score)> Search(string query, int topK = 10, HashSet<string>? filterIds = null)
    {
        var queryTokens = Tokenize(query);
        if (queryTokens.Length == 0) return [];

        var results = new List<(string id, double score)>();

        foreach (var (id, doc) in _docs)
        {
            if (filterIds != null && !filterIds.Contains(id)) continue;

            double score = 0;
            foreach (var term in queryTokens)
            {
                if (!doc.TermFreqs.TryGetValue(term, out var tf)) continue;
                var df = _docFreq.GetValueOrDefault(term, 0);
                var idf = Math.Log((_totalDocs - df + 0.5) / (df + 0.5) + 1.0);
                var numerator = tf * (_k1 + 1);
                var denominator = tf + _k1 * (1 - _b + _b * doc.Length / Math.Max(_avgDocLength, 1));
                score += idf * (numerator / denominator);
            }

            if (score > 0)
                results.Add((id, score));
        }

        return results.OrderByDescending(r => r.score).Take(topK).ToList();
    }

    static string[] Tokenize(string text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        // Simple whitespace + punctuation tokenizer, lowercase, min 2 chars
        return text
            .ToLowerInvariant()
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 2)
            .ToArray();
    }

    static readonly char[] Separators = [' ', '\t', '\n', '\r', ',', '.', ';', ':', '!', '?', '(', ')', '[', ']', '{', '}', '"', '\'', '/', '\\', '|', '=', '<', '>', '+', '-', '_', '#', '@', '&', '*'];
}

/// <summary>
/// Hybrid search combining BM25 keyword scoring and vector semantic search,
/// fused using Reciprocal Rank Fusion (RRF).
/// Optionally uses HyDE (Hypothetical Document Embeddings) for improved semantic retrieval.
/// </summary>
public class HybridSearcher
{
    private readonly Bm25Index _bm25;
    private readonly IVectorStore? _vectorStore;
    private readonly IEmbeddingProvider? _embedder;
    private readonly Action<string>? _onError;

    /// <summary>RRF constant (higher = less emphasis on top ranks).</summary>
    private const int RrfK = 60;

    /// <summary>Weight for BM25 in the final score (0-1).</summary>
    public float KeywordWeight { get; set; } = 0.4f;

    /// <summary>Weight for vector similarity in the final score (0-1).</summary>
    public float SemanticWeight { get; set; } = 0.6f;

    /// <summary>HyDE generator (optional). When set, generates a hypothetical answer before embedding.</summary>
    public IHydeGenerator? Hyde { get; set; }

    public HybridSearcher(Bm25Index bm25, IVectorStore? vectorStore, IEmbeddingProvider? embedder, Action<string>? onError = null)
    {
        _bm25 = bm25;
        _vectorStore = vectorStore;
        _embedder = embedder;
        _onError = onError;
    }

    public bool HasVectorSearch => _vectorStore != null && _embedder != null && _vectorStore.Count > 0;

    /// <summary>
    /// Perform hybrid search. Returns entry IDs ranked by fused score.
    /// Falls back to BM25-only if vector search is unavailable.
    /// </summary>
    public List<(string id, double score)> Search(string query, int topK = 5, HashSet<string>? filterIds = null)
    {
        return SearchWithVector(query, null, topK, filterIds);
    }

    /// <summary>
    /// Hybrid search with a pre-computed query vector (avoids re-embedding).
    /// If queryVec is null, embeds the query internally (or skips vector search).
    /// </summary>
    public List<(string id, double score)> SearchWithVector(string query, float[]? queryVec, int topK = 5, HashSet<string>? filterIds = null)
    {
        var bm25Results = _bm25.Search(query, topK * 3, filterIds);

        if (!HasVectorSearch)
            return bm25Results.Take(topK).ToList();

        // Get vector results using pre-computed vector or embed now
        List<(string id, float similarity)> vectorResults;
        try
        {
            var vecToUse = queryVec;

            // HyDE: generate hypothetical answer, embed that instead
            if (vecToUse == null && Hyde != null)
            {
                var hypothetical = Hyde.GenerateHypothetical(query);
                if (!string.IsNullOrEmpty(hypothetical))
                    vecToUse = _embedder!.EmbedAsync(hypothetical).GetAwaiter().GetResult();
            }

            // Fallback: embed raw query
            vecToUse ??= _embedder!.EmbedAsync(query).GetAwaiter().GetResult();

            if (vecToUse == null)
                return bm25Results.Take(topK).ToList();

            vectorResults = _vectorStore!.Search(vecToUse, topK * 3, filterIds);
        }
        catch (Exception ex)
        {
            _onError?.Invoke($"HybridSearch vector: {ex.Message}");
            return bm25Results.Take(topK).ToList();
        }

        return FuseRRF(bm25Results, vectorResults, topK);
    }

    /// <summary>
    /// Reciprocal Rank Fusion: combines two ranked lists into one.
    /// Score = weight_kw * 1/(k+rank_bm25) + weight_vec * 1/(k+rank_vec)
    /// </summary>
    List<(string id, double score)> FuseRRF(
        List<(string id, double score)> keywordResults,
        List<(string id, float similarity)> vectorResults,
        int topK)
    {
        var scores = new Dictionary<string, double>();

        // BM25 contribution
        for (int i = 0; i < keywordResults.Count; i++)
        {
            var id = keywordResults[i].id;
            var rrfScore = KeywordWeight * (1.0 / (RrfK + i + 1));
            scores[id] = scores.GetValueOrDefault(id) + rrfScore;
        }

        // Vector contribution
        for (int i = 0; i < vectorResults.Count; i++)
        {
            var id = vectorResults[i].id;
            var rrfScore = SemanticWeight * (1.0 / (RrfK + i + 1));
            scores[id] = scores.GetValueOrDefault(id) + rrfScore;
        }

        return scores
            .OrderByDescending(kvp => kvp.Value)
            .Take(topK)
            .Select(kvp => (kvp.Key, kvp.Value))
            .ToList();
    }
}

/// <summary>Generates hypothetical documents for HyDE retrieval.</summary>
public interface IHydeGenerator
{
    /// <summary>Given a query, generate a short hypothetical answer that would match good documents.</summary>
    string? GenerateHypothetical(string query);
}

/// <summary>
/// HyDE implementation that uses a fast LLM to generate a hypothetical answer,
/// which is then embedded for semantic search instead of the raw query.
/// </summary>
public class HydeGenerator : IHydeGenerator
{
    private readonly HttpClient _http;
    private readonly AiConfig _config;
    private readonly Action<string>? _onError;

    // Cache recent HyDE generations to avoid redundant LLM calls
    private readonly Dictionary<string, (string result, DateTime expiry)> _cache = new();
    private const int CacheMaxSize = 50;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

    public HydeGenerator(AiConfig config, HttpClient? http = null, Action<string>? onError = null)
    {
        _config = config;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds > 0 ? config.TimeoutSeconds : 60) };
        _onError = onError;
    }

    public string? GenerateHypothetical(string query)
    {
        // Check cache
        var cacheKey = query.Length > 100 ? query[..100] : query;
        if (_cache.TryGetValue(cacheKey, out var cached) && cached.expiry > DateTime.UtcNow)
            return cached.result;

        try
        {
            var prompt = $"Write a short 2-3 sentence answer to this query as if you were an expert. " +
                         $"Do not explain, just write the answer directly.\n\nQuery: {query}";

            var result = _config.Provider.ToLowerInvariant() switch
            {
                "ollama" => CallOllamaSync(prompt),
                _ => CallOpenAiCompatibleSync(prompt)
            };

            if (!string.IsNullOrEmpty(result))
            {
                // Evict old cache entries
                if (_cache.Count >= CacheMaxSize)
                {
                    var expired = _cache.Where(kvp => kvp.Value.expiry < DateTime.UtcNow).Select(kvp => kvp.Key).ToList();
                    foreach (var k in expired) _cache.Remove(k);
                    if (_cache.Count >= CacheMaxSize)
                        _cache.Clear();
                }
                _cache[cacheKey] = (result, DateTime.UtcNow + CacheTtl);
            }

            return result;
        }
        catch (Exception ex)
        {
            _onError?.Invoke($"HyDE generate: {ex.Message}");
            return null;
        }
    }

    string? CallOllamaSync(string prompt)
    {
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model,
            ["prompt"] = prompt,
            ["stream"] = false,
            ["options"] = new Dictionary<string, object> { ["temperature"] = 0.3, ["num_predict"] = 80 }
        };
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(req);
        var response = _http.PostAsync(_config.BaseUrl, new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode) return null;
        var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        return Newtonsoft.Json.Linq.JObject.Parse(body)["response"]?.ToString()?.Trim();
    }

    string? CallOpenAiCompatibleSync(string prompt)
    {
        var messages = new[] { new { role = "user", content = prompt } };
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model,
            ["messages"] = messages,
            ["max_tokens"] = 80,
            ["temperature"] = 0.3
        };
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(req);
        var httpReq = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, _config.BaseUrl)
        {
            Content = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrEmpty(_config.ApiKey))
            httpReq.Headers.Add("Authorization", $"Bearer {_config.ApiKey}");
        var response = _http.SendAsync(httpReq).GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode) return null;
        var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        return Newtonsoft.Json.Linq.JObject.Parse(body)["choices"]?[0]?["message"]?["content"]?.ToString()?.Trim();
    }
}
