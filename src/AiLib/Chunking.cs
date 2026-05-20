using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace AiLib;

/// <summary>A chunk of text derived from a parent document.</summary>
public class TextChunk
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    /// <summary>The parent memory entry ID this chunk belongs to.</summary>
    public string ParentId { get; set; } = "";
    /// <summary>The chunk text content.</summary>
    public string Text { get; set; } = "";
    /// <summary>Surrounding context (for sentence-window strategy).</summary>
    public string Window { get; set; } = "";
    /// <summary>Position index within the parent document.</summary>
    public int Index { get; set; }
    /// <summary>Total chunks in the parent document.</summary>
    public int Total { get; set; }
}

/// <summary>Chunking strategy to use.</summary>
public enum ChunkStrategy
{
    /// <summary>Split on sentence boundaries.</summary>
    Sentence,
    /// <summary>Recursive: paragraph → sentence → character with overlap.</summary>
    Recursive,
    /// <summary>Each sentence is a chunk, but retrieval returns a surrounding window.</summary>
    SentenceWindow
}

/// <summary>Configuration for chunking behavior.</summary>
public class ChunkConfig
{
    public ChunkStrategy Strategy { get; set; } = ChunkStrategy.Recursive;
    /// <summary>Target chunk size in characters.</summary>
    public int ChunkSize { get; set; } = 256;
    /// <summary>Overlap between consecutive chunks in characters.</summary>
    public int Overlap { get; set; } = 50;
    /// <summary>For sentence-window: number of sentences before/after to include in the window.</summary>
    public int WindowSize { get; set; } = 2;
    /// <summary>Minimum text length to trigger chunking (shorter texts stay as one chunk).</summary>
    public int MinLengthToChunk { get; set; } = 300;
}

/// <summary>
/// Text chunking implementations: sentence, recursive, and sentence-window.
/// </summary>
public static class TextChunker
{
    /// <summary>Chunk text using the configured strategy.</summary>
    public static List<TextChunk> Chunk(string text, string parentId, ChunkConfig config)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        if (text.Length < config.MinLengthToChunk)
            return [new TextChunk { ParentId = parentId, Text = text, Window = text, Index = 0, Total = 1 }];

        return config.Strategy switch
        {
            ChunkStrategy.Sentence => ChunkBySentence(text, parentId, config),
            ChunkStrategy.SentenceWindow => ChunkBySentenceWindow(text, parentId, config),
            _ => ChunkRecursive(text, parentId, config)
        };
    }

    /// <summary>Split text into sentence-based chunks, grouping sentences to meet target size.</summary>
    static List<TextChunk> ChunkBySentence(string text, string parentId, ChunkConfig config)
    {
        var sentences = SplitSentences(text);
        if (sentences.Count == 0) return [];

        var chunks = new List<TextChunk>();
        var current = new List<string>();
        var currentLen = 0;

        foreach (var sentence in sentences)
        {
            if (currentLen + sentence.Length > config.ChunkSize && current.Count > 0)
            {
                chunks.Add(new TextChunk
                {
                    ParentId = parentId,
                    Text = string.Join(" ", current),
                    Window = string.Join(" ", current),
                    Index = chunks.Count
                });
                // Keep last sentence as overlap
                var last = current[^1];
                current.Clear();
                current.Add(last);
                currentLen = last.Length;
            }
            current.Add(sentence);
            currentLen += sentence.Length + 1;
        }

        if (current.Count > 0)
        {
            chunks.Add(new TextChunk
            {
                ParentId = parentId,
                Text = string.Join(" ", current),
                Window = string.Join(" ", current),
                Index = chunks.Count
            });
        }

        foreach (var c in chunks) c.Total = chunks.Count;
        return chunks;
    }

    /// <summary>
    /// Recursive chunking: try splitting by paragraphs first, then sentences, then characters.
    /// Each level tries to keep chunks under the target size with overlap.
    /// </summary>
    static List<TextChunk> ChunkRecursive(string text, string parentId, ChunkConfig config)
    {
        var separators = new[] { "\n\n", "\n", ". ", "! ", "? ", "; ", ", ", " " };
        var rawChunks = RecursiveSplit(text, separators, config.ChunkSize, config.Overlap);

        var chunks = new List<TextChunk>();
        for (int i = 0; i < rawChunks.Count; i++)
        {
            chunks.Add(new TextChunk
            {
                ParentId = parentId,
                Text = rawChunks[i],
                Window = BuildWindowFromChunks(rawChunks, i, 1),
                Index = i,
                Total = rawChunks.Count
            });
        }
        return chunks;
    }

    static List<string> RecursiveSplit(string text, string[] separators, int chunkSize, int overlap)
    {
        if (text.Length <= chunkSize)
            return [text];

        // Find the best separator that produces splits
        foreach (var sep in separators)
        {
            var parts = SplitKeepSeparator(text, sep);
            if (parts.Count <= 1) continue;

            // Merge parts into chunks respecting size limit
            var chunks = new List<string>();
            var current = "";

            foreach (var part in parts)
            {
                if (current.Length + part.Length > chunkSize && !string.IsNullOrWhiteSpace(current))
                {
                    chunks.Add(current.Trim());
                    // Overlap: keep tail of current chunk
                    current = overlap > 0 && current.Length > overlap
                        ? current[^overlap..] + part
                        : part;
                }
                else
                {
                    current += part;
                }
            }
            if (!string.IsNullOrWhiteSpace(current))
                chunks.Add(current.Trim());

            if (chunks.Count > 1)
            {
                // Recursively split any chunks that are still too large
                var result = new List<string>();
                foreach (var chunk in chunks)
                {
                    if (chunk.Length > chunkSize * 1.5)
                        result.AddRange(RecursiveSplit(chunk, separators, chunkSize, overlap));
                    else
                        result.Add(chunk);
                }
                return result;
            }
        }

        // Last resort: hard split by character count with overlap
        return HardSplit(text, chunkSize, overlap);
    }

    /// <summary>
    /// Sentence-window chunking: each sentence is its own chunk for embedding,
    /// but the Window field contains surrounding sentences for context when retrieved.
    /// </summary>
    static List<TextChunk> ChunkBySentenceWindow(string text, string parentId, ChunkConfig config)
    {
        var sentences = SplitSentences(text);
        if (sentences.Count == 0) return [];

        var chunks = new List<TextChunk>();
        for (int i = 0; i < sentences.Count; i++)
        {
            var windowStart = Math.Max(0, i - config.WindowSize);
            var windowEnd = Math.Min(sentences.Count - 1, i + config.WindowSize);
            var window = string.Join(" ", sentences.Skip(windowStart).Take(windowEnd - windowStart + 1));

            chunks.Add(new TextChunk
            {
                ParentId = parentId,
                Text = sentences[i],
                Window = window,
                Index = i,
                Total = sentences.Count
            });
        }
        return chunks;
    }

    // --- Helpers ---

    static List<string> SplitSentences(string text)
    {
        // Split on sentence-ending punctuation followed by space or newline
        var pattern = @"(?<=[.!?])\s+";
        var parts = Regex.Split(text, pattern)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();
        return parts;
    }

    static List<string> SplitKeepSeparator(string text, string separator)
    {
        var parts = new List<string>();
        int start = 0;
        int idx;
        while ((idx = text.IndexOf(separator, start, StringComparison.Ordinal)) >= 0)
        {
            parts.Add(text[start..(idx + separator.Length)]);
            start = idx + separator.Length;
        }
        if (start < text.Length)
            parts.Add(text[start..]);
        return parts;
    }

    static List<string> HardSplit(string text, int chunkSize, int overlap)
    {
        var chunks = new List<string>();
        int pos = 0;
        while (pos < text.Length)
        {
            var end = Math.Min(pos + chunkSize, text.Length);
            chunks.Add(text[pos..end]);
            pos += chunkSize - overlap;
        }
        return chunks;
    }

    static string BuildWindowFromChunks(List<string> chunks, int index, int windowSize)
    {
        var start = Math.Max(0, index - windowSize);
        var end = Math.Min(chunks.Count - 1, index + windowSize);
        return string.Join(" ", chunks.Skip(start).Take(end - start + 1));
    }
}

/// <summary>
/// Stores chunks and maps them back to parent entries.
/// Integrates with VectorStore and BM25 for chunk-level retrieval.
/// </summary>
public class ChunkStore
{
    private readonly Dictionary<string, TextChunk> _chunks = new(); // chunkId → chunk
    private readonly Dictionary<string, List<string>> _parentToChunks = new(); // parentId → [chunkIds]
    private readonly string _filePath;
    private readonly Action<string>? _onError;
    private readonly object _lock = new();

    public ChunkStore(string filePath, Action<string>? onError = null)
    {
        _filePath = filePath;
        _onError = onError;
        Load();
    }

    public int Count { get { lock (_lock) { return _chunks.Count; } } }

    public void StoreChunks(List<TextChunk> chunks)
    {
        lock (_lock)
        {
            foreach (var chunk in chunks)
            {
                _chunks[chunk.Id] = chunk;
                if (!_parentToChunks.ContainsKey(chunk.ParentId))
                    _parentToChunks[chunk.ParentId] = [];
                _parentToChunks[chunk.ParentId].Add(chunk.Id);
            }
            PersistAsync();
        }
    }

    public void RemoveByParent(string parentId)
    {
        lock (_lock)
        {
            if (!_parentToChunks.TryGetValue(parentId, out var chunkIds)) return;
            foreach (var id in chunkIds)
                _chunks.Remove(id);
            _parentToChunks.Remove(parentId);
        }
    }

    public TextChunk? GetChunk(string chunkId)
    {
        lock (_lock) { return _chunks.GetValueOrDefault(chunkId); }
    }

    public List<TextChunk> GetChunksByParent(string parentId)
    {
        lock (_lock)
        {
            if (!_parentToChunks.TryGetValue(parentId, out var ids)) return [];
            return ids.Select(id => _chunks.GetValueOrDefault(id)).Where(c => c != null).ToList()!;
        }
    }

    /// <summary>Get the parent ID for a chunk (for mapping search results back to entries).</summary>
    public string? GetParentId(string chunkId)
    {
        lock (_lock) { return _chunks.TryGetValue(chunkId, out var c) ? c.ParentId : null; }
    }

    /// <summary>Get the window text for a chunk (expanded context for retrieval).</summary>
    public string GetWindowText(string chunkId)
    {
        lock (_lock)
        {
            return _chunks.TryGetValue(chunkId, out var c) ? c.Window : "";
        }
    }

    /// <summary>All chunk IDs for a given set of parent IDs.</summary>
    public HashSet<string> GetChunkIdsForParents(HashSet<string> parentIds)
    {
        lock (_lock)
        {
            var result = new HashSet<string>();
            foreach (var pid in parentIds)
            {
                if (_parentToChunks.TryGetValue(pid, out var ids))
                    foreach (var id in ids)
                        result.Add(id);
            }
            return result;
        }
    }

    void Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return;
            var json = File.ReadAllText(_filePath);
            var chunks = JsonConvert.DeserializeObject<List<TextChunk>>(json) ?? [];
            foreach (var chunk in chunks)
            {
                _chunks[chunk.Id] = chunk;
                if (!_parentToChunks.ContainsKey(chunk.ParentId))
                    _parentToChunks[chunk.ParentId] = [];
                _parentToChunks[chunk.ParentId].Add(chunk.Id);
            }
        }
        catch (Exception ex)
        {
            _onError?.Invoke($"ChunkStore.Load: {ex.Message}");
        }
    }

    void PersistAsync()
    {
        _ = Task.Run(() =>
        {
            try
            {
                List<TextChunk> all;
                lock (_lock) { all = _chunks.Values.ToList(); }
                File.WriteAllText(_filePath, JsonConvert.SerializeObject(all));
            }
            catch (Exception ex) { _onError?.Invoke($"ChunkStore.Persist: {ex.Message}"); }
        });
    }
}
