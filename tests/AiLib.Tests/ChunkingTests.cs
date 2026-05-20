using AiLib;
using Xunit;

namespace AiLib.Tests;

public class ChunkingTests
{
    [Fact]
    public void ShortText_NotChunked()
    {
        var config = new ChunkConfig { MinLengthToChunk = 300, ChunkSize = 256 };
        var chunks = TextChunker.Chunk("Short text.", "parent1", config);

        Assert.Single(chunks);
        Assert.Equal("Short text.", chunks[0].Text);
        Assert.Equal("parent1", chunks[0].ParentId);
    }

    [Fact]
    public void RecursiveChunking_SplitsLongText()
    {
        var longText = string.Join(". ", Enumerable.Range(1, 30).Select(i => $"Sentence number {i} with some content about profiles and data"));
        var config = new ChunkConfig { Strategy = ChunkStrategy.Recursive, ChunkSize = 200, Overlap = 30, MinLengthToChunk = 100 };

        var chunks = TextChunker.Chunk(longText, "parent1", config);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.Equal("parent1", c.ParentId));
        Assert.All(chunks, c => Assert.False(string.IsNullOrEmpty(c.Text)));
        // Verify ordering
        for (int i = 0; i < chunks.Count; i++)
            Assert.Equal(i, chunks[i].Index);
    }

    [Fact]
    public void SentenceChunking_SplitsOnSentenceBoundaries()
    {
        var text = "First sentence about profiles. Second sentence about errors. Third sentence about sync delays. Fourth sentence about HBase. Fifth sentence about Redshift.";
        var config = new ChunkConfig { Strategy = ChunkStrategy.Sentence, ChunkSize = 80, MinLengthToChunk = 50 };

        var chunks = TextChunker.Chunk(text, "p1", config);

        Assert.True(chunks.Count >= 2);
        // Each chunk should end at a sentence boundary (contain a period)
        Assert.All(chunks, c => Assert.Contains(".", c.Text));
    }

    [Fact]
    public void SentenceWindowChunking_IncludesSurroundingContext()
    {
        var text = "First sentence. Second sentence. Third sentence. Fourth sentence. Fifth sentence.";
        var config = new ChunkConfig { Strategy = ChunkStrategy.SentenceWindow, WindowSize = 1, MinLengthToChunk = 50 };

        var chunks = TextChunker.Chunk(text, "p1", config);

        Assert.True(chunks.Count >= 3);
        // Middle chunk's window should be larger than its text (includes neighbors)
        var middle = chunks[chunks.Count / 2];
        Assert.True(middle.Window.Length >= middle.Text.Length);
    }

    [Fact]
    public void Chunks_HaveCorrectTotalCount()
    {
        var text = string.Join(" ", Enumerable.Range(1, 100).Select(i => $"Word{i}"));
        var config = new ChunkConfig { Strategy = ChunkStrategy.Recursive, ChunkSize = 100, MinLengthToChunk = 50 };

        var chunks = TextChunker.Chunk(text, "p1", config);

        Assert.All(chunks, c => Assert.Equal(chunks.Count, c.Total));
    }

    [Fact]
    public void EmptyText_ReturnsEmpty()
    {
        var config = new ChunkConfig();
        var chunks = TextChunker.Chunk("", "p1", config);
        Assert.Empty(chunks);
    }

    [Fact]
    public void ChunkIds_AreUnique()
    {
        var text = string.Join(". ", Enumerable.Range(1, 20).Select(i => $"Sentence {i} about data"));
        var config = new ChunkConfig { ChunkSize = 100, MinLengthToChunk = 50 };

        var chunks = TextChunker.Chunk(text, "p1", config);
        var ids = chunks.Select(c => c.Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
    }
}
