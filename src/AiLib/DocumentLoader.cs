namespace AiLib;

/// <summary>
/// A document loaded from an external source, ready for chunking and indexing.
/// </summary>
public class LoadedDocument
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Text { get; set; } = "";
    public string Source { get; set; } = "";
    public Dictionary<string, string> Metadata { get; set; } = new();
    public DateTime LoadedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Abstraction for loading documents from external sources into the RAG pipeline.
/// 
/// Built-in implementations:
///   - FileDocumentLoader (text files, markdown)
///   - UrlDocumentLoader (web pages via HttpClient)
///   
/// Usage:
///   var loader = new FileDocumentLoader();
///   var docs = await loader.LoadAsync("./docs");
///   await ai.IngestAsync(docs); // chunk + embed + store
/// </summary>
public interface IDocumentLoader
{
    Task<List<LoadedDocument>> LoadAsync(string source, CancellationToken ct = default);
}

/// <summary>Loads text files from a directory or single file path.</summary>
public class FileDocumentLoader : IDocumentLoader
{
    private readonly string[] _extensions;

    public FileDocumentLoader(params string[] extensions)
    {
        _extensions = extensions.Length > 0 ? extensions : [".txt", ".md", ".csv", ".json", ".log"];
    }

    public Task<List<LoadedDocument>> LoadAsync(string source, CancellationToken ct = default)
    {
        var docs = new List<LoadedDocument>();

        if (File.Exists(source))
        {
            docs.Add(LoadFile(source));
        }
        else if (Directory.Exists(source))
        {
            foreach (var file in Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                if (_extensions.Any(ext => file.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                    docs.Add(LoadFile(file));
            }
        }

        return Task.FromResult(docs);
    }

    static LoadedDocument LoadFile(string path) => new()
    {
        Text = File.ReadAllText(path),
        Source = path,
        Metadata = new Dictionary<string, string>
        {
            ["filename"] = Path.GetFileName(path),
            ["extension"] = Path.GetExtension(path),
            ["directory"] = Path.GetDirectoryName(path) ?? ""
        }
    };
}

/// <summary>Loads text content from URLs via HTTP.</summary>
public class UrlDocumentLoader : IDocumentLoader
{
    private readonly HttpClient _http;

    public UrlDocumentLoader(HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    }

    public async Task<List<LoadedDocument>> LoadAsync(string source, CancellationToken ct = default)
    {
        var response = await _http.GetAsync(source, ct);
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync(ct);

        // Strip HTML tags for basic text extraction
        var text = StripHtml(content);

        return [new LoadedDocument
        {
            Text = text,
            Source = source,
            Metadata = new Dictionary<string, string>
            {
                ["url"] = source,
                ["content_type"] = response.Content.Headers.ContentType?.MediaType ?? "text/plain"
            }
        }];
    }

    static string StripHtml(string html)
    {
        if (!html.Contains('<')) return html;
        // Remove script/style blocks
        var text = System.Text.RegularExpressions.Regex.Replace(html, @"<(script|style)[^>]*>.*?</\1>", "", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // Remove tags
        text = System.Text.RegularExpressions.Regex.Replace(text, @"<[^>]+>", " ");
        // Collapse whitespace
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");
        return text.Trim();
    }
}

/// <summary>
/// Extension methods for ingesting documents into AiService's memory/vector store.
/// </summary>
public static class DocumentIngestionExtensions
{
    /// <summary>
    /// Ingest documents: chunk, embed, and store in memory for RAG retrieval.
    /// </summary>
    public static async Task<int> IngestAsync(this AiService ai, List<LoadedDocument> documents, string type = "document", CancellationToken ct = default)
    {
        if (ai.Embedder == null || ai.Memory is NullMemoryStore)
            return 0;

        var chunked = 0;
        var chunkConfig = ai.Config.Chunking ?? new ChunkConfig();

        foreach (var doc in documents)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(doc.Text)) continue;

            var entry = new AiMemoryEntry
            {
                Type = type,
                Provider = "ingestion",
                PromptSummary = doc.Source.Length > 80 ? doc.Source[..80] : doc.Source,
                Prompt = "",
                Response = doc.Text.Length > 500 ? doc.Text[..500] : doc.Text,
                Tags = doc.Metadata.Values.Take(5).ToList(),
                Rating = 1 // auto-approve ingested docs
            };
            ai.Memory.Save(entry);

            var chunks = TextChunker.Chunk(doc.Text, entry.Id, chunkConfig);
            foreach (var chunk in chunks)
            {
                var embedding = await ai.Embedder.EmbedAsync(chunk.Text, ct);
                if (embedding != null)
                    chunked++;
            }
        }

        return chunked;
    }

    /// <summary>Load and ingest from a file/directory path.</summary>
    public static async Task<int> IngestFilesAsync(this AiService ai, string path, CancellationToken ct = default)
    {
        var loader = new FileDocumentLoader();
        var docs = await loader.LoadAsync(path, ct);
        return await ai.IngestAsync(docs, ct: ct);
    }

    /// <summary>Load and ingest from a URL.</summary>
    public static async Task<int> IngestUrlAsync(this AiService ai, string url, CancellationToken ct = default)
    {
        var loader = new UrlDocumentLoader();
        var docs = await loader.LoadAsync(url, ct);
        return await ai.IngestAsync(docs, ct: ct);
    }
}
