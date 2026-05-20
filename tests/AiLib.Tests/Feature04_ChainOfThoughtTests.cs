using AiLib;
using Moq;
using Xunit;

namespace AiLib.Tests;

public class Feature04_ChainOfThoughtTests
{
    [Fact]
    public void WrapPrompt_AppendsCoTInstruction()
    {
        var wrapped = ChainOfThought.WrapPrompt("Why did the build fail?");

        Assert.Contains("<thinking>", wrapped);
        Assert.Contains("<answer>", wrapped);
        Assert.StartsWith("Why did the build fail?", wrapped);
    }

    [Fact]
    public void Parse_ExtractsThinkingAndAnswer()
    {
        var response = "<thinking>The error is a null ref on line 42.</thinking><answer>NullReferenceException at line 42.</answer>";

        var result = ChainOfThought.Parse(response);

        Assert.Equal("NullReferenceException at line 42.", result.Answer);
        Assert.Equal("The error is a null ref on line 42.", result.Reasoning);
        Assert.True(result.HasReasoning);
    }

    [Fact]
    public void Parse_NoTags_ReturnsFullResponseAsAnswer()
    {
        var response = "The build failed because of a missing dependency.";

        var result = ChainOfThought.Parse(response);

        Assert.Equal(response, result.Answer);
        Assert.Equal("", result.Reasoning);
        Assert.False(result.HasReasoning);
    }

    [Fact]
    public void Parse_EmptyResponse_ReturnsEmpty()
    {
        var result = ChainOfThought.Parse("");

        Assert.Equal("", result.Answer);
        Assert.Equal("", result.Reasoning);
    }

    [Fact]
    public void Parse_OnlyAnswerTag_ExtractsAnswer()
    {
        var response = "Some preamble <answer>The fix is to add the package.</answer>";

        var result = ChainOfThought.Parse(response);

        Assert.Equal("The fix is to add the package.", result.Answer);
    }

    [Fact]
    public void Parse_UnclosedThinkingTag_TakesRemainder()
    {
        var response = "<thinking>Step 1: check logs. Step 2: verify config.";

        var result = ChainOfThought.Parse(response);

        // No answer tag, so full response is the answer
        Assert.Equal(response.Trim(), result.Answer);
    }

    [Fact]
    public void Parse_CaseInsensitive()
    {
        var response = "<THINKING>reasoning here</THINKING><ANSWER>final answer</ANSWER>";

        var result = ChainOfThought.Parse(response);

        Assert.Equal("final answer", result.Answer);
        Assert.Equal("reasoning here", result.Reasoning);
    }

    [Fact]
    public void AiCoTResponse_StructureIsCorrect()
    {
        var response = new AiCoTResponse
        {
            Ok = true,
            Answer = "The answer",
            Reasoning = "Step 1, Step 2",
            MemoryId = "mem123",
            Cached = false
        };

        Assert.True(response.Ok);
        Assert.Equal("The answer", response.Answer);
        Assert.Equal("Step 1, Step 2", response.Reasoning);
    }

    [Fact]
    public async Task AskWithReasoningAsync_DelegatesToGenerateWithReasoning()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateWithReasoningAsync(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiCoTResponse
            {
                Ok = true,
                Answer = "42",
                Reasoning = "2+2=4, then multiply by 10.5"
            });

        var result = await mock.Object.AskWithReasoningAsync("What is 2+2 * 10.5?");

        Assert.True(result.Ok);
        Assert.Equal("42", result.Answer);
        Assert.NotEmpty(result.Reasoning);
    }

    [Fact]
    public void AiCoTStructuredResponse_CombinesReasoningWithTypedData()
    {
        var response = new AiCoTStructuredResponse<TestDto>
        {
            Ok = true,
            Data = new TestDto { Value = "parsed" },
            Reasoning = "I analyzed the input",
            Answer = "parsed result",
            ParsedSuccessfully = true
        };

        Assert.True(response.ParsedSuccessfully);
        Assert.Equal("parsed", response.Data!.Value);
        Assert.NotEmpty(response.Reasoning);
    }

    record TestDto { public string Value { get; init; } = ""; }
}
