using AiLib;
using AiLib.Agents;
using Moq;
using Xunit;

namespace AiLib.Tests;

public class Feature07_AgentTests
{
    // --- Tool Registry ---

    [Fact]
    public async Task ToolRegistry_Register_And_Invoke()
    {
        var tools = new ToolRegistry();
        tools.Register("greet", "Greets a user", args => Task.FromResult($"Hello {args["name"]}!"));

        var result = await tools.InvokeAsync("greet", new() { ["name"] = "Alice" });

        Assert.True(result.Success);
        Assert.Equal("Hello Alice!", result.Output);
    }

    [Fact]
    public async Task ToolRegistry_UnknownTool_ReturnsError()
    {
        var tools = new ToolRegistry();

        var result = await tools.InvokeAsync("missing", new());

        Assert.False(result.Success);
        Assert.Contains("Unknown tool", result.Error);
    }

    [Fact]
    public async Task ToolRegistry_HandlerThrows_ReturnsError()
    {
        var tools = new ToolRegistry();
        tools.Register("boom", "Explodes", _ => throw new InvalidOperationException("kaboom"));

        var result = await tools.InvokeAsync("boom", new());

        Assert.False(result.Success);
        Assert.Contains("kaboom", result.Error);
    }

    [Fact]
    public void ToolRegistry_HasTool_Works()
    {
        var tools = new ToolRegistry();
        tools.Register("exists", "desc", _ => Task.FromResult(""));

        Assert.True(tools.HasTool("exists"));
        Assert.False(tools.HasTool("nope"));
    }

    [Fact]
    public void ToolRegistry_FormatForPrompt_IncludesAllTools()
    {
        var tools = new ToolRegistry();
        tools.Register("lookup", "Look up data", _ => Task.FromResult(""));
        tools.Register("calculate", "Do math", _ => Task.FromResult(""));

        var prompt = tools.FormatForPrompt();

        Assert.Contains("lookup", prompt);
        Assert.Contains("calculate", prompt);
        Assert.Contains("<tool_call>", prompt);
    }

    // --- Tool Call Parsing ---

    [Fact]
    public void ParseToolCalls_SingleCall()
    {
        var output = "Let me look that up.\n<tool_call>{\"name\": \"lookup\", \"arguments\": {\"id\": \"123\"}}</tool_call>";

        var calls = ToolRegistry.ParseToolCalls(output);

        Assert.Single(calls);
        Assert.Equal("lookup", calls[0].Name);
        Assert.Equal("123", calls[0].Arguments["id"]);
    }

    [Fact]
    public void ParseToolCalls_MultipleCalls()
    {
        var output = "<tool_call>{\"name\": \"a\", \"arguments\": {}}</tool_call> text <tool_call>{\"name\": \"b\", \"arguments\": {\"x\": \"1\"}}</tool_call>";

        var calls = ToolRegistry.ParseToolCalls(output);

        Assert.Equal(2, calls.Count);
        Assert.Equal("a", calls[0].Name);
        Assert.Equal("b", calls[1].Name);
    }

    [Fact]
    public void ParseToolCalls_NoTags_ReturnsEmpty()
    {
        var calls = ToolRegistry.ParseToolCalls("Just a normal response.");
        Assert.Empty(calls);
    }

    [Fact]
    public void ParseToolCalls_MalformedJson_SkipsGracefully()
    {
        var output = "<tool_call>not json</tool_call><tool_call>{\"name\": \"valid\", \"arguments\": {}}</tool_call>";

        var calls = ToolRegistry.ParseToolCalls(output);

        Assert.Single(calls);
        Assert.Equal("valid", calls[0].Name);
    }

    // --- Tool Result Cache ---

    [Fact]
    public void ToolResultCache_CachesAndRetrieves()
    {
        var cache = new ToolResultCache();
        cache.Set("lookup", new() { ["id"] = "42" }, "result data");

        Assert.Equal("result data", cache.Get("lookup", new() { ["id"] = "42" }));
    }

    [Fact]
    public void ToolResultCache_DifferentArgs_Miss()
    {
        var cache = new ToolResultCache();
        cache.Set("lookup", new() { ["id"] = "1" }, "data");

        Assert.Null(cache.Get("lookup", new() { ["id"] = "2" }));
    }

    [Fact]
    public void ToolResultCache_Expires()
    {
        var cache = new ToolResultCache(TimeSpan.FromMilliseconds(1));
        cache.Set("t", new(), "val");
        Thread.Sleep(10);

        Assert.Null(cache.Get("t", new()));
    }

    // --- ReactAgent ---

    [Fact]
    public async Task ReactAgent_FinalAnswer_ReturnsImmediately()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "agent", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "<final_answer>The answer is 42.</final_answer>" });

        var tools = new ToolRegistry();
        var agent = new ReactAgent(mock.Object, tools, maxSteps: 5);

        var result = await agent.RunAsync("What is the answer?");

        Assert.True(result.Ok);
        Assert.Equal("The answer is 42.", result.FinalAnswer);
        Assert.Equal(1, result.TotalSteps);
    }

    [Fact]
    public async Task ReactAgent_CallsTool_ThenAnswers()
    {
        var callCount = 0;
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "agent", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(() =>
            {
                callCount++;
                if (callCount == 1)
                    return new AiResponse { Ok = true, Explanation = "I need to look this up.\n<tool_call>{\"name\": \"db\", \"arguments\": {\"id\": \"5\"}}</tool_call>" };
                return new AiResponse { Ok = true, Explanation = "<final_answer>Profile 5 is active.</final_answer>" };
            });

        var tools = new ToolRegistry();
        tools.Register("db", "Query database", args => Task.FromResult($"Profile {args["id"]}: active"));

        var agent = new ReactAgent(mock.Object, tools, maxSteps: 5);
        var result = await agent.RunAsync("Check profile 5");

        Assert.True(result.Ok);
        Assert.Equal("Profile 5 is active.", result.FinalAnswer);
        Assert.Equal(2, result.TotalSteps);
    }

    [Fact]
    public async Task ReactAgent_MaxSteps_StopsGracefully()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "agent", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "Still thinking..." });

        var tools = new ToolRegistry();
        var agent = new ReactAgent(mock.Object, tools, maxSteps: 3);

        var result = await agent.RunAsync("Complex task");

        Assert.True(result.Ok);
        Assert.Equal(3, result.TotalSteps);
    }

    [Fact]
    public async Task ReactAgent_LlmFailure_ReturnsError()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), "agent", It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = false, Message = "Provider unavailable" });

        var agent = new ReactAgent(mock.Object, new ToolRegistry(), maxSteps: 5);
        var result = await agent.RunAsync("Do something");

        Assert.False(result.Ok);
        Assert.Equal("Provider unavailable", result.Error);
    }

    // --- AiService.CreateAgent ---

    [Fact]
    public void CreateAgent_ReturnsConfiguredAgent()
    {
        var ai = new AiServiceBuilder().WithConfig(new AiProviderConfig()).Build();
        var tools = new ToolRegistry();
        tools.Register("test", "desc", _ => Task.FromResult("ok"));

        var agent = ai.CreateAgent(tools, maxSteps: 3);

        Assert.NotNull(agent);
    }
}
