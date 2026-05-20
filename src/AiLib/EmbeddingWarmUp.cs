namespace AiLib;

/// <summary>
/// Backfills embeddings for existing memory entries that don't have vectors yet.
/// Run on startup to make historical entries visible to vector search.
/// </summary>
public class EmbeddingWarmUp
{
    private readonly IAiMemoryStore _memory;
    private readonly IEmbeddingProvider _embedder;
    private readonly VectorStore _vectorStore;
    private readonly Action<string>? _onLog;

    public EmbeddingWarmUp(IAiMemoryStore memory, IEmbeddingProvider embedder, VectorStore vectorStore, Action<string>? onLog = null)
    {
        _memory = memory;
        _embedder = embedder;
        _vectorStore = vectorStore;
        _onLog = onLog;
    }

    public async Task<int> WarmUpAsync(CancellationToken ct = default)
    {
        var allEntries = _memory.GetGoodEntries(200);
        var missing = allEntries.Where(e => !_vectorStore.HasEmbedding(e.Id) && !string.IsNullOrEmpty(e.PromptSummary)).ToList();

        if (missing.Count == 0)
        {
            _onLog?.Invoke("[EmbedWarmUp] All entries already have embeddings.");
            return 0;
        }

        _onLog?.Invoke($"[EmbedWarmUp] Backfilling {missing.Count} entries...");
        var embedded = 0;

        foreach (var batch in missing.Chunk(10))
        {
            ct.ThrowIfCancellationRequested();

            var texts = batch.Select(e => $"{e.Type}: {e.PromptSummary}").ToList();
            var vectors = await _embedder.EmbedBatchAsync(texts, ct);

            if (vectors != null)
            {
                for (int i = 0; i < batch.Length && i < vectors.Length; i++)
                {
                    if (vectors[i] != null)
                    {
                        _vectorStore.Store(batch[i].Id, vectors[i]);
                        embedded++;
                    }
                }
            }
            else
            {
                foreach (var entry in batch)
                {
                    ct.ThrowIfCancellationRequested();
                    var vec = await _embedder.EmbedAsync($"{entry.Type}: {entry.PromptSummary}", ct);
                    if (vec != null)
                    {
                        _vectorStore.Store(entry.Id, vec);
                        embedded++;
                    }
                }
            }
        }

        _onLog?.Invoke($"[EmbedWarmUp] Done. Embedded {embedded}/{missing.Count} entries.");
        return embedded;
    }
}
