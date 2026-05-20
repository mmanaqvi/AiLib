using AiLib;
using Moq;
using Xunit;

namespace AiLib.Tests;

public class Feature02_SimpleAskTests
{
    [Fact]
    public async Task AskAsync_ReturnsExplanation_WhenOk()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "4" });

        var result = await mock.Object.AskAsync("What is 2+2?");

        Assert.Equal("4", result);
    }

    [Fact]
    public async Task AskAsync_ReturnsNull_WhenFailed()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = false, Message = "timeout" });

        var result = await mock.Object.AskAsync("test");

        Assert.Null(result);
    }

    [Fact]
    public async Task AskFullAsync_ReturnsFullResponse()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "answer", MemoryId = "abc123" });

        var result = await mock.Object.AskFullAsync("test");

        Assert.True(result.Ok);
        Assert.Equal("answer", result.Explanation);
        Assert.Equal("abc123", result.MemoryId);
    }

    [Fact]
    public async Task AskAsync_TruncatesSummary_ForLongPrompts()
    {
        var longPrompt = new string('x', 100);
        string? capturedSummary = null;

        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .Callback<string, string, string, List<string>, string?, CancellationToken, string?>(
                (_, _, summary, _, _, _, _) => capturedSummary = summary)
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "ok" });

        await mock.Object.AskAsync(longPrompt);

        Assert.NotNull(capturedSummary);
        Assert.Equal(60, capturedSummary!.Length);
    }

    [Fact]
    public async Task AskAsync_UsesFullPromptAsSummary_WhenShort()
    {
        var shortPrompt = "Hi";
        string? capturedSummary = null;

        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .Callback<string, string, string, List<string>, string?, CancellationToken, string?>(
                (_, _, summary, _, _, _, _) => capturedSummary = summary)
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "ok" });

        await mock.Object.AskAsync(shortPrompt);

        Assert.Equal("Hi", capturedSummary);
    }

    [Fact]
    public async Task AskAsync_PassesType_AsAsk()
    {
        string? capturedType = null;

        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .Callback<string, string, string, List<string>, string?, CancellationToken, string?>(
                (_, type, _, _, _, _, _) => capturedType = type)
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "ok" });

        await mock.Object.AskAsync("test");

        Assert.Equal("ask", capturedType);
    }

    [Fact]
    public async Task AskAsync_PassesEmptyTags()
    {
        List<string>? capturedTags = null;

        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .Callback<string, string, string, List<string>, string?, CancellationToken, string?>(
                (_, _, _, tags, _, _, _) => capturedTags = tags)
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "ok" });

        await mock.Object.AskAsync("test");

        Assert.NotNull(capturedTags);
        Assert.Empty(capturedTags!);
    }
}
