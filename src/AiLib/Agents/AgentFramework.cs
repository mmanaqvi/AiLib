using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.Concurrent;
using System.Text;

namespace AiLib.Agents;

// ═══════════════════════════════════════════════════════════════════
// 1. TOOL / FUNCTION CALLING
// ═══════════════════════════════════════════════════════════════════

/// <summary>Definition of a tool the LLM can invoke.</summary>
public class ToolDefinition
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public Dictionary<string, ToolParameter> Parameters { get; set; } = new();
}

public class ToolParameter
{
    public string Type { get; set; } = "string";
    public string Description { get; set; } = "";
    public bool Required { get; set; } = true;
}

/// <summary>Result of a tool invocation.</summary>
public class ToolResult
{
    public string ToolName { get; set; } = "";
    public bool Success { get; set; }
    public string Output { get; set; } = "";
    public string? Error { get; set; }
}

/// <summary>A parsed tool call from LLM output.</summary>
public record ToolCall(string Name, Dictionary<string, string> Arguments);

/// <summary>Registry of available tools with their implementations.</summary>
public class ToolRegistry
{
    private readonly Dictionary<string, (ToolDefinition def, Func<Dictionary<string, string>, Task<string>> handler)> _tools = new(StringComparer.OrdinalIgnoreCase);

    public void Register(ToolDefinition definition, Func<Dictionary<string, string>, Task<string>> handler)
    {
        _tools[definition.Name] = (definition, handler);
    }

    public void Register(string name, string description, Func<Dictionary<string, string>, Task<string>> handler, Dictionary<string, ToolParameter>? parameters = null)
    {
        var def = new ToolDefinition { Name = name, Description = description, Parameters = parameters ?? new() };
        _tools[name] = (def, handler);
    }

    public List<ToolDefinition> GetDefinitions() => _tools.Values.Select(t => t.def).ToList();

    public bool HasTool(string name) => _tools.ContainsKey(name);

    public async Task<ToolResult> InvokeAsync(string name, Dictionary<string, string> args)
    {
        if (!_tools.TryGetValue(name, out var tool))
            return new ToolResult { ToolName = name, Success = false, Error = $"Unknown tool: {name}" };
        try
        {
            var output = await tool.handler(args);
            return new ToolResult { ToolName = name, Success = true, Output = output };
        }
        catch (Exception ex)
        {
            return new ToolResult { ToolName = name, Success = false, Error = ex.Message };
        }
    }

    /// <summary>Format tool definitions for injection into a prompt.</summary>
    public string FormatForPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine("AVAILABLE TOOLS:");
        foreach (var (_, (def, _)) in _tools)
        {
            sb.Append($"  - {def.Name}({string.Join(", ", def.Parameters.Select(p => $"{p.Key}: {p.Value.Type}"))})");
            sb.AppendLine($" — {def.Description}");
        }
        sb.AppendLine();
        sb.AppendLine("To call a tool, respond with exactly:");
        sb.AppendLine("<tool_call>{\"name\": \"tool_name\", \"arguments\": {\"param\": \"value\"}}</tool_call>");
        sb.AppendLine("Wait for the result before continuing.");
        return sb.ToString();
    }

    /// <summary>Parse tool calls from LLM output.</summary>
    public static List<ToolCall> ParseToolCalls(string llmOutput)
    {
        var calls = new List<ToolCall>();
        var idx = 0;
        while (true)
        {
            var start = llmOutput.IndexOf("<tool_call>", idx, StringComparison.OrdinalIgnoreCase);
            if (start < 0) break;
            var end = llmOutput.IndexOf("</tool_call>", start, StringComparison.OrdinalIgnoreCase);
            if (end < 0) break;

            var json = llmOutput[(start + "<tool_call>".Length)..end].Trim();
            try
            {
                var obj = JObject.Parse(json);
                var name = obj["name"]?.ToString() ?? "";
                var args = obj["arguments"]?.ToObject<Dictionary<string, string>>() ?? new();
                if (!string.IsNullOrEmpty(name))
                    calls.Add(new ToolCall(name, args));
            }
            catch { }
            idx = end + "</tool_call>".Length;
        }
        return calls;
    }
}

// ═══════════════════════════════════════════════════════════════════
// 2. ReAct AGENT LOOP
// ═══════════════════════════════════════════════════════════════════

/// <summary>A single step in the ReAct loop.</summary>
public class AgentStep
{
    public int StepNumber { get; set; }
    public string Thought { get; set; } = "";
    public string Action { get; set; } = "";
    public string Observation { get; set; } = "";
}

/// <summary>Result of a full agent execution.</summary>
public class AgentResult
{
    public bool Ok { get; set; }
    public string FinalAnswer { get; set; } = "";
    public List<AgentStep> Steps { get; set; } = [];
    public int TotalSteps { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// ReAct agent: Reason → Act → Observe loop.
/// The LLM reasons about what to do, calls tools, observes results, and repeats until done.
/// </summary>
public class ReactAgent
{
    private readonly IAiClient _client;
    private readonly ToolRegistry _tools;
    private readonly int _maxSteps;
    private readonly Action<string>? _onLog;

    public ReactAgent(IAiClient client, ToolRegistry tools, int maxSteps = 8, Action<string>? onLog = null)
    {
        _client = client;
        _tools = tools;
        _maxSteps = maxSteps;
        _onLog = onLog;
    }

    public async Task<AgentResult> RunAsync(string goal, string context = "", CancellationToken ct = default)
    {
        var steps = new List<AgentStep>();
        var history = new StringBuilder();

        var systemPrompt = BuildSystemPrompt(goal, context);

        for (int i = 0; i < _maxSteps; i++)
        {
            ct.ThrowIfCancellationRequested();

            var prompt = systemPrompt + "\n\n" + history + $"\nStep {i + 1}: Think about what to do next.";

            var response = await _client.GenerateAsync(prompt, "agent", $"Agent step {i + 1}", ["agent", "react"], ct: ct);
            if (!response.Ok)
                return new AgentResult { Ok = false, Error = response.Message, Steps = steps, TotalSteps = i + 1 };

            var output = response.Explanation;
            _onLog?.Invoke($"[Agent Step {i + 1}] {output}");

            // Check for final answer
            var finalAnswer = ExtractFinalAnswer(output);
            if (finalAnswer != null)
            {
                steps.Add(new AgentStep { StepNumber = i + 1, Thought = output, Action = "FINAL_ANSWER", Observation = finalAnswer });
                return new AgentResult { Ok = true, FinalAnswer = finalAnswer, Steps = steps, TotalSteps = i + 1 };
            }

            // Check for tool calls
            var toolCalls = ToolRegistry.ParseToolCalls(output);
            if (toolCalls.Count > 0)
            {
                var observations = new StringBuilder();
                foreach (var call in toolCalls)
                {
                    var result = await _tools.InvokeAsync(call.Name, call.Arguments);
                    var obs = result.Success ? result.Output : $"ERROR: {result.Error}";
                    observations.AppendLine($"[{call.Name}] → {Truncate(obs, 500)}");
                }

                var step = new AgentStep
                {
                    StepNumber = i + 1,
                    Thought = ExtractThought(output),
                    Action = string.Join(", ", toolCalls.Select(c => c.Name)),
                    Observation = observations.ToString()
                };
                steps.Add(step);

                history.AppendLine($"Step {i + 1} Thought: {step.Thought}");
                history.AppendLine($"Step {i + 1} Action: {step.Action}");
                history.AppendLine($"Step {i + 1} Observation: {step.Observation}");
            }
            else
            {
                // No tool call and no final answer — treat as thinking step
                steps.Add(new AgentStep { StepNumber = i + 1, Thought = output, Action = "THINK", Observation = "" });
                history.AppendLine($"Step {i + 1} Thought: {output}");
            }
        }

        // Max steps reached — ask for final answer
        var lastAnswer = steps.LastOrDefault()?.Thought ?? "Could not complete the task within the step limit.";
        return new AgentResult { Ok = true, FinalAnswer = lastAnswer, Steps = steps, TotalSteps = _maxSteps };
    }

    string BuildSystemPrompt(string goal, string context)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are a ReAct agent. You solve problems by reasoning step-by-step and using tools.");
        sb.AppendLine();
        sb.AppendLine(_tools.FormatForPrompt());
        sb.AppendLine("WORKFLOW:");
        sb.AppendLine("1. Think about what information you need");
        sb.AppendLine("2. Call a tool if needed using <tool_call> tags");
        sb.AppendLine("3. Observe the result");
        sb.AppendLine("4. Repeat until you can answer");
        sb.AppendLine("5. When done, respond with: <final_answer>your answer</final_answer>");
        sb.AppendLine();
        if (!string.IsNullOrEmpty(context))
        {
            sb.AppendLine("CONTEXT:");
            sb.AppendLine(context);
            sb.AppendLine();
        }
        sb.AppendLine($"GOAL: {goal}");
        return sb.ToString();
    }

    static string? ExtractFinalAnswer(string output)
    {
        var start = output.IndexOf("<final_answer>", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        var contentStart = start + "<final_answer>".Length;
        var end = output.IndexOf("</final_answer>", contentStart, StringComparison.OrdinalIgnoreCase);
        return end >= 0 ? output[contentStart..end].Trim() : output[contentStart..].Trim();
    }

    static string ExtractThought(string output)
    {
        var toolStart = output.IndexOf("<tool_call>", StringComparison.OrdinalIgnoreCase);
        return toolStart > 0 ? output[..toolStart].Trim() : output.Trim();
    }

    static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}

// ═══════════════════════════════════════════════════════════════════
// 3. TASK DECOMPOSITION
// ═══════════════════════════════════════════════════════════════════

/// <summary>A subtask generated by task decomposition.</summary>
public class SubTask
{
    public int Order { get; set; }
    public string Description { get; set; } = "";
    public string Status { get; set; } = "pending";
    public string Result { get; set; } = "";
}

/// <summary>Result of task decomposition and execution.</summary>
public class DecompositionResult
{
    public bool Ok { get; set; }
    public string FinalSynthesis { get; set; } = "";
    public List<SubTask> SubTasks { get; set; } = [];
    public string? Error { get; set; }
}

/// <summary>
/// Decomposes a complex goal into subtasks, executes them in order,
/// and synthesizes the results into a final answer.
/// </summary>
public class TaskDecomposer
{
    private readonly IAiClient _client;
    private readonly ToolRegistry? _tools;
    private readonly int _maxSubTasks;
    private readonly Action<string>? _onLog;

    public TaskDecomposer(IAiClient client, ToolRegistry? tools = null, int maxSubTasks = 6, Action<string>? onLog = null)
    {
        _client = client;
        _tools = tools;
        _maxSubTasks = maxSubTasks;
        _onLog = onLog;
    }

    public async Task<DecompositionResult> ExecuteAsync(string goal, string context = "", CancellationToken ct = default)
    {
        var subtasks = await DecomposeAsync(goal, context, ct);
        if (subtasks.Count == 0)
            return new DecompositionResult { Ok = false, Error = "Failed to decompose task." };

        _onLog?.Invoke($"[Decompose] {subtasks.Count} subtasks: {string.Join(", ", subtasks.Select(s => s.Description))}");

        var completedContext = new StringBuilder();
        if (!string.IsNullOrEmpty(context))
            completedContext.AppendLine($"Background: {context}");

        foreach (var task in subtasks)
        {
            ct.ThrowIfCancellationRequested();
            task.Status = "running";

            var taskPrompt = $"Complete this subtask:\n{task.Description}\n\nContext from previous steps:\n{completedContext}\n\nProvide a concise result.";

            if (_tools != null)
            {
                var agent = new ReactAgent(_client, _tools, maxSteps: 4, _onLog);
                var agentResult = await agent.RunAsync(task.Description, completedContext.ToString(), ct);
                task.Result = agentResult.FinalAnswer;
                task.Status = agentResult.Ok ? "done" : "failed";
            }
            else
            {
                var result = await _client.GenerateAsync(taskPrompt, "decompose", task.Description, ["decompose"], ct: ct);
                task.Result = result.Ok ? result.Explanation : (result.Message ?? "Failed");
                task.Status = result.Ok ? "done" : "failed";
            }

            completedContext.AppendLine($"[Subtask {task.Order}] {task.Description} → {Truncate(task.Result, 200)}");
            _onLog?.Invoke($"[Subtask {task.Order}] {task.Status}: {Truncate(task.Result, 100)}");
        }

        var synthesis = await SynthesizeAsync(goal, subtasks, ct);
        return new DecompositionResult { Ok = true, FinalSynthesis = synthesis, SubTasks = subtasks };
    }

    async Task<List<SubTask>> DecomposeAsync(string goal, string context, CancellationToken ct)
    {
        var prompt = $"Break this goal into {_maxSubTasks} or fewer sequential subtasks. " +
                     $"Each subtask should be a single concrete step.\n\n" +
                     $"Goal: {goal}\n" +
                     (string.IsNullOrEmpty(context) ? "" : $"Context: {context}\n") +
                     $"\nRespond with JSON: {{\"subtasks\": [\"step 1\", \"step 2\", ...]}}";

        var response = await _client.GenerateAsync(prompt, "decompose-plan", "Task decomposition", ["decompose", "plan"], ct: ct);
        if (!response.Ok) return [];

        try
        {
            var text = response.Explanation.Trim();
            if (text.StartsWith("```")) text = text[(text.IndexOf('\n') + 1)..text.LastIndexOf("```")].Trim();
            var obj = JObject.Parse(text);
            var tasks = obj["subtasks"]?.ToObject<List<string>>() ?? [];
            return tasks.Take(_maxSubTasks).Select((desc, i) => new SubTask { Order = i + 1, Description = desc }).ToList();
        }
        catch
        {
            return [new SubTask { Order = 1, Description = goal }];
        }
    }

    async Task<string> SynthesizeAsync(string goal, List<SubTask> subtasks, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Original goal: {goal}");
        sb.AppendLine("\nSubtask results:");
        foreach (var t in subtasks)
            sb.AppendLine($"  {t.Order}. [{t.Status}] {t.Description}: {Truncate(t.Result, 300)}");
        sb.AppendLine("\nSynthesize these results into a clear, concise final answer.");

        var response = await _client.GenerateAsync(sb.ToString(), "synthesize", "Synthesis", ["decompose", "synthesis"], ct: ct);
        return response.Ok ? response.Explanation : string.Join("\n", subtasks.Where(t => t.Status == "done").Select(t => t.Result));
    }

    static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}

// ═══════════════════════════════════════════════════════════════════
// 4. SELF-REFLECTION LOOP
// ═══════════════════════════════════════════════════════════════════

/// <summary>Result of self-reflection scoring.</summary>
public class ReflectionScore
{
    public int Score { get; set; }
    public string Critique { get; set; } = "";
    public List<string> Improvements { get; set; } = [];
}

/// <summary>Result of a self-reflecting generation.</summary>
public class ReflectiveResult
{
    public bool Ok { get; set; }
    public string FinalAnswer { get; set; } = "";
    public int Attempts { get; set; }
    public int FinalScore { get; set; }
    public List<(string answer, ReflectionScore reflection)> History { get; set; } = [];
    public string? Error { get; set; }
}

/// <summary>
/// Self-reflection loop: generate → critique → retry if below threshold.
/// The LLM scores its own output and iterates until quality is acceptable.
/// </summary>
public class SelfReflector
{
    private readonly IAiClient _client;
    private readonly int _maxAttempts;
    private readonly int _qualityThreshold;
    private readonly Action<string>? _onLog;

    /// <param name="qualityThreshold">Minimum score (1-10) to accept. Default 7.</param>
    public SelfReflector(IAiClient client, int maxAttempts = 3, int qualityThreshold = 7, Action<string>? onLog = null)
    {
        _client = client;
        _maxAttempts = maxAttempts;
        _qualityThreshold = qualityThreshold;
        _onLog = onLog;
    }

    public async Task<ReflectiveResult> GenerateAsync(string prompt, string type, List<string> tags, CancellationToken ct = default)
    {
        var history = new List<(string answer, ReflectionScore reflection)>();
        string? previousCritique = null;

        for (int attempt = 1; attempt <= _maxAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            var genPrompt = prompt;
            if (previousCritique != null)
                genPrompt += $"\n\nPREVIOUS ATTEMPT WAS INSUFFICIENT. Critique:\n{previousCritique}\n\nImprove your answer addressing the above issues.";

            var response = await _client.GenerateAsync(genPrompt, type, $"Attempt {attempt}", tags, ct: ct);
            if (!response.Ok)
                return new ReflectiveResult { Ok = false, Error = response.Message, Attempts = attempt, History = history };

            var answer = response.Explanation;
            var reflection = await ReflectAsync(prompt, answer, ct);
            history.Add((answer, reflection));

            _onLog?.Invoke($"[Reflect] Attempt {attempt}: score={reflection.Score}/10 — {reflection.Critique}");

            if (reflection.Score >= _qualityThreshold || attempt == _maxAttempts)
            {
                return new ReflectiveResult
                {
                    Ok = true,
                    FinalAnswer = answer,
                    Attempts = attempt,
                    FinalScore = reflection.Score,
                    History = history
                };
            }

            previousCritique = $"Score: {reflection.Score}/10\n{reflection.Critique}";
            if (reflection.Improvements.Count > 0)
                previousCritique += "\nNeeded improvements:\n" + string.Join("\n", reflection.Improvements.Select(i => $"- {i}"));
        }

        var best = history.OrderByDescending(h => h.reflection.Score).First();
        return new ReflectiveResult { Ok = true, FinalAnswer = best.answer, Attempts = _maxAttempts, FinalScore = best.reflection.Score, History = history };
    }

    async Task<ReflectionScore> ReflectAsync(string originalPrompt, string answer, CancellationToken ct)
    {
        var reflectPrompt = $"Rate this answer on a scale of 1-10 for accuracy, completeness, and clarity.\n\n" +
                            $"ORIGINAL TASK:\n{Truncate(originalPrompt, 500)}\n\n" +
                            $"ANSWER:\n{Truncate(answer, 800)}\n\n" +
                            $"Respond with JSON: {{\"score\": N, \"critique\": \"...\", \"improvements\": [\"...\"]}}";

        var response = await _client.GenerateAsync(reflectPrompt, "reflect", "Self-reflection", ["reflect", "meta"], ct: ct);
        if (!response.Ok)
            return new ReflectionScore { Score = 5, Critique = "Could not self-evaluate." };

        try
        {
            var text = response.Explanation.Trim();
            if (text.StartsWith("```")) text = text[(text.IndexOf('\n') + 1)..text.LastIndexOf("```")].Trim();
            var obj = JObject.Parse(text);
            return new ReflectionScore
            {
                Score = obj["score"]?.ToObject<int>() ?? 5,
                Critique = obj["critique"]?.ToString() ?? "",
                Improvements = obj["improvements"]?.ToObject<List<string>>() ?? []
            };
        }
        catch
        {
            var scoreMatch = System.Text.RegularExpressions.Regex.Match(response.Explanation, @"\b(\d+)\s*/\s*10\b");
            var score = scoreMatch.Success ? int.Parse(scoreMatch.Groups[1].Value) : 6;
            return new ReflectionScore { Score = score, Critique = response.Explanation };
        }
    }

    static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}


// ═══════════════════════════════════════════════════════════════════
// 5. TOOL RESULT CACHING
// ═══════════════════════════════════════════════════════════════════

/// <summary>
/// Caches tool results within an agent run to avoid redundant calls
/// when the same tool is called with the same arguments across steps.
/// </summary>
public class ToolResultCache
{
    private readonly ConcurrentDictionary<string, (string result, DateTime expiry)> _cache = new();
    private readonly TimeSpan _ttl;

    public ToolResultCache(TimeSpan? ttl = null)
    {
        _ttl = ttl ?? TimeSpan.FromMinutes(5);
    }

    public string? Get(string toolName, Dictionary<string, string> args)
    {
        var key = BuildKey(toolName, args);
        if (_cache.TryGetValue(key, out var entry) && entry.expiry > DateTime.UtcNow)
            return entry.result;
        return null;
    }

    public void Set(string toolName, Dictionary<string, string> args, string result)
    {
        var key = BuildKey(toolName, args);
        _cache[key] = (result, DateTime.UtcNow + _ttl);
    }

    public void Clear() => _cache.Clear();
    public int Count => _cache.Count;

    static string BuildKey(string toolName, Dictionary<string, string> args)
    {
        var sortedArgs = string.Join("&", args.OrderBy(kvp => kvp.Key).Select(kvp => $"{kvp.Key}={kvp.Value}"));
        return $"{toolName}?{sortedArgs}";
    }
}
