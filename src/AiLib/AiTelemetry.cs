using System.Diagnostics;

namespace AiLib;

/// <summary>
/// OpenTelemetry integration for AiLib. Creates Activity spans for LLM calls,
/// agent steps, and RAG retrieval — enabling distributed tracing in production.
/// 
/// Usage:
///   // Activities are auto-created when an ActivityListener is registered.
///   // In ASP.NET Core with OpenTelemetry:
///   builder.Services.AddOpenTelemetry()
///       .WithTracing(t => t.AddSource(AiTelemetry.SourceName));
/// </summary>
public static class AiTelemetry
{
    public const string SourceName = "AiLib";

    internal static readonly ActivitySource Source = new(SourceName, "1.0.0");

    /// <summary>Start a span for an LLM generation call.</summary>
    internal static Activity? StartGenerate(string provider, string model, string type)
    {
        var activity = Source.StartActivity("ai.generate", ActivityKind.Client);
        activity?.SetTag("ai.provider", provider);
        activity?.SetTag("ai.model", model);
        activity?.SetTag("ai.type", type);
        return activity;
    }

    /// <summary>Start a span for a streaming LLM call.</summary>
    internal static Activity? StartStream(string provider, string model)
    {
        var activity = Source.StartActivity("ai.stream", ActivityKind.Client);
        activity?.SetTag("ai.provider", provider);
        activity?.SetTag("ai.model", model);
        return activity;
    }

    /// <summary>Start a span for an agent step.</summary>
    internal static Activity? StartAgentStep(int step, string toolName)
    {
        var activity = Source.StartActivity("ai.agent.step", ActivityKind.Internal);
        activity?.SetTag("ai.agent.step", step);
        activity?.SetTag("ai.agent.tool", toolName);
        return activity;
    }

    /// <summary>Start a span for RAG retrieval.</summary>
    internal static Activity? StartRetrieval(string type, int candidateCount)
    {
        var activity = Source.StartActivity("ai.rag.retrieve", ActivityKind.Internal);
        activity?.SetTag("ai.rag.type", type);
        activity?.SetTag("ai.rag.candidates", candidateCount);
        return activity;
    }

    /// <summary>Start a span for embedding generation.</summary>
    internal static Activity? StartEmbed(string model, int textCount)
    {
        var activity = Source.StartActivity("ai.embed", ActivityKind.Client);
        activity?.SetTag("ai.embed.model", model);
        activity?.SetTag("ai.embed.count", textCount);
        return activity;
    }

    /// <summary>Record completion details on the current activity.</summary>
    internal static void RecordCompletion(Activity? activity, int promptChars, int responseChars, bool cached)
    {
        activity?.SetTag("ai.prompt_chars", promptChars);
        activity?.SetTag("ai.response_chars", responseChars);
        activity?.SetTag("ai.cached", cached);
    }

    /// <summary>Record an error on the current activity.</summary>
    internal static void RecordError(Activity? activity, Exception ex)
    {
        activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
        activity?.SetTag("ai.error", ex.GetType().Name);
    }
}
