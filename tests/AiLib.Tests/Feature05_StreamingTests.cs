using AiLib;
using Moq;
using Xunit;

namespace AiLib.Tests;

public class Feature05_StreamingTests
{
    [Fact]
    public async Task AskStreamAsync_YieldsTokens()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>()))
            .Returns(GenerateTokens("Hello", " ", "world"));

        var tokens = new List<string>();
        await foreach (var token in mock.Object.AskStreamAsync("Write something"))
            tokens.Add(token);

        Assert.Equal(3, tokens.Count);
        Assert.Equal("Hello", tokens[0]);
        Assert.Equal(" ", tokens[1]);
        Assert.Equal("world", tokens[2]);
    }

    [Fact]
    public async Task AskStreamAsync_EmptyStream_YieldsNothing()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>()))
            .Returns(GenerateTokens());

        var tokens = new List<string>();
        await foreach (var token in mock.Object.AskStreamAsync("test"))
            tokens.Add(token);

        Assert.Empty(tokens);
    }

    [Fact]
    public async Task AskStreamAsync_PassesTypeAsAsk()
    {
        string? capturedType = null;
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>()))
            .Callback<string, string, string, List<string>, string?, CancellationToken>(
                (_, type, _, _, _, _) => capturedType = type)
            .Returns(GenerateTokens("ok"));

        await foreach (var _ in mock.Object.AskStreamAsync("test")) { }

        Assert.Equal("ask", capturedType);
    }

    [Fact]
    public async Task AskStreamAsync_CancellationRespected()
    {
        var cts = new CancellationTokenSource();
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>()))
            .Returns((string _, string _, string _, List<string> _, string? _, CancellationToken ct) =>
                GenerateTokensWithCancellation(ct, "a", "b", "c", "d", "e"));

        var tokens = new List<string>();
        try
        {
            await foreach (var token in mock.Object.AskStreamAsync("test", cts.Token))
            {
                tokens.Add(token);
                if (tokens.Count == 2) cts.Cancel();
            }
        }
        catch (OperationCanceledException) { }

        Assert.Equal(2, tokens.Count);
    }

    [Fact]
    public async Task AskStreamAsync_ConcatenatedTokens_FormFullResponse()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.StreamAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>()))
            .Returns(GenerateTokens("The ", "answer ", "is ", "42."));

        var full = "";
        await foreach (var token in mock.Object.AskStreamAsync("What is the answer?"))
            full += token;

        Assert.Equal("The answer is 42.", full);
    }

    private static async IAsyncEnumerable<string> GenerateTokens(params string[] tokens)
    {
        foreach (var token in tokens)
        {
            await Task.CompletedTask;
            yield return token;
        }
    }

    private static async IAsyncEnumerable<string> GenerateTokensWithCancellation(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct,
        params string[] tokens)
    {
        foreach (var token in tokens)
        {
            ct.ThrowIfCancellationRequested();
            await Task.CompletedTask;
            yield return token;
        }
    }
}
