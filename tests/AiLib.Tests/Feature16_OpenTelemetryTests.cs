using AiLib;
using System.Diagnostics;
using Xunit;

namespace AiLib.Tests;

public class Feature16_OpenTelemetryTests : IDisposable
{
    private readonly ActivityListener _listener;
    private readonly List<Activity> _activities = [];

    public Feature16_OpenTelemetryTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AiTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity => _activities.Add(activity)
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose()
    {
        _listener.Dispose();
    }

    [Fact]
    public void SourceName_IsAiLib()
    {
        Assert.Equal("AiLib", AiTelemetry.SourceName);
    }

    [Fact]
    public void StartGenerate_CreatesActivity_WithTags()
    {
        using var activity = AiTelemetry.StartGenerate("gemini", "gemini-flash", "explain");

        Assert.NotNull(activity);
        Assert.Equal("ai.generate", activity!.OperationName);
        Assert.Equal("gemini", activity.GetTagItem("ai.provider"));
        Assert.Equal("gemini-flash", activity.GetTagItem("ai.model"));
        Assert.Equal("explain", activity.GetTagItem("ai.type"));
    }

    [Fact]
    public void StartStream_CreatesActivity_WithTags()
    {
        using var activity = AiTelemetry.StartStream("ollama", "llama3");

        Assert.NotNull(activity);
        Assert.Equal("ai.stream", activity!.OperationName);
        Assert.Equal("ollama", activity.GetTagItem("ai.provider"));
        Assert.Equal("llama3", activity.GetTagItem("ai.model"));
    }

    [Fact]
    public void StartAgentStep_CreatesActivity_WithTags()
    {
        using var activity = AiTelemetry.StartAgentStep(3, "lookup_profile");

        Assert.NotNull(activity);
        Assert.Equal("ai.agent.step", activity!.OperationName);
        Assert.Equal(3, activity.GetTagItem("ai.agent.step"));
        Assert.Equal("lookup_profile", activity.GetTagItem("ai.agent.tool"));
    }

    [Fact]
    public void StartRetrieval_CreatesActivity_WithTags()
    {
        using var activity = AiTelemetry.StartRetrieval("error", 5);

        Assert.NotNull(activity);
        Assert.Equal("ai.rag.retrieve", activity!.OperationName);
        Assert.Equal("error", activity.GetTagItem("ai.rag.type"));
        Assert.Equal(5, activity.GetTagItem("ai.rag.candidates"));
    }

    [Fact]
    public void StartEmbed_CreatesActivity_WithTags()
    {
        using var activity = AiTelemetry.StartEmbed("nomic-embed-text", 3);

        Assert.NotNull(activity);
        Assert.Equal("ai.embed", activity!.OperationName);
        Assert.Equal("nomic-embed-text", activity.GetTagItem("ai.embed.model"));
        Assert.Equal(3, activity.GetTagItem("ai.embed.count"));
    }

    [Fact]
    public void RecordCompletion_SetsTags()
    {
        using var activity = AiTelemetry.StartGenerate("test", "model", "type");
        AiTelemetry.RecordCompletion(activity, 100, 250, false);

        Assert.Equal(100, activity!.GetTagItem("ai.prompt_chars"));
        Assert.Equal(250, activity.GetTagItem("ai.response_chars"));
        Assert.Equal(false, activity.GetTagItem("ai.cached"));
    }

    [Fact]
    public void RecordCompletion_Cached_SetsTrue()
    {
        using var activity = AiTelemetry.StartGenerate("test", "model", "type");
        AiTelemetry.RecordCompletion(activity, 50, 200, true);

        Assert.Equal(true, activity!.GetTagItem("ai.cached"));
    }

    [Fact]
    public void RecordError_SetsErrorStatus()
    {
        using var activity = AiTelemetry.StartGenerate("test", "model", "type");
        AiTelemetry.RecordError(activity, new HttpRequestException("connection refused"));

        Assert.Equal(ActivityStatusCode.Error, activity!.Status);
        Assert.Equal("HttpRequestException", activity.GetTagItem("ai.error"));
    }

    [Fact]
    public void RecordCompletion_NullActivity_DoesNotThrow()
    {
        // Should be a no-op
        AiTelemetry.RecordCompletion(null, 100, 200, false);
        AiTelemetry.RecordError(null, new Exception("test"));
    }

    [Fact]
    public void Activities_AreCollected_ByListener()
    {
        using var a1 = AiTelemetry.StartGenerate("p1", "m1", "t1");
        using var a2 = AiTelemetry.StartStream("p2", "m2");

        Assert.True(_activities.Count >= 2);
    }
}
