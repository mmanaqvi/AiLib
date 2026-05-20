using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using AiLib.Metrics;

namespace AiLib;

public class AiClient : IAiClient
{
    private readonly HttpClient _http;
    private readonly AiConfig _config;
    private readonly IAiMemoryStore _memory;
    private readonly IAiMetricsRecorder? _metrics;
    private readonly string? _logFile;
    private bool _warmed;

    CancellationTokenSource CreateTimeoutCts(CancellationToken ct)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(_config.TimeoutSeconds));
        return cts;
    }

    private readonly Func<string, IAiClient>? _clientResolver;

    /// <summary>Provider name for this client.</summary>
    public string Provider => _config.Provider;
    /// <summary>Model name for this client.</summary>
    public string Model => _config.Model;

    public AiClient(AiConfig config, HttpClient httpClient, IAiMemoryStore? memory = null, IAiMetricsRecorder? metrics = null, Func<string, IAiClient>? clientResolver = null)
    {
        _config = config;
        _http = httpClient;
        _memory = memory ?? new NullMemoryStore();
        _metrics = metrics;
        _clientResolver = clientResolver;
        _logFile = string.IsNullOrEmpty(config.LogFile) ? null : config.LogFile;
    }

    public async Task WarmUpAsync(CancellationToken ct = default)
    {
        if (_warmed || _config.Provider != "ollama") return;
        _warmed = true;
        try
        {
            using var cts = CreateTimeoutCts(ct);
            var req = new { model = _config.Model, prompt = "hi", stream = false, keep_alive = _config.KeepAlive, options = new { num_predict = 1 } };
            var json = JsonConvert.SerializeObject(req);
            await _http.PostAsync(_config.BaseUrl, new StringContent(json, Encoding.UTF8, "application/json"), cts.Token);
        }
        catch (Exception ex) { _config.OnLog?.Invoke($"WarmUp failed: {ex.Message}"); }
    }

    /// <summary>Whether to use RAG (memory retrieval) for this client. Defaults to true when memory is available.</summary>
    public bool UseRag { get; set; } = true;

    public async Task<AiResponse> GenerateAsync(string prompt, string type, string summary, List<string> tags, string? cacheKey = null, CancellationToken ct = default, string? promptVersion = null)
    {
        using var activity = AiTelemetry.StartGenerate(_config.Provider, _config.Model, type);

        if (cacheKey != null)
        {
            var cached = _memory.FindApprovedByKey(cacheKey);
            if (cached != null && prompt.Length <= cached.Prompt.Length * 1.15)
            {
                AiTelemetry.RecordCompletion(activity, prompt.Length, cached.Response.Length, true);
                return new AiResponse { Ok = true, Explanation = cached.Response, MemoryId = cached.Id, Cached = true };
            }
        }

        var fullPrompt = prompt;
        if (UseRag && _memory is not NullMemoryStore)
        {
            var isRichProvider = _config.Provider != "ollama";
            var curated = _memory.GetCuratedExamples(type);
            var similar = _memory.FindSimilar(type, tags, isRichProvider ? 5 : 2);
            fullPrompt = BuildRagPrompt(prompt, similar, curated, isRichProvider);
        }

        try
        {
            var retryPolicy = _config.Retry ?? RetryPolicy.Default;
            var response = await RetryExecutor.ExecuteAsync(
                () => _config.Provider switch
                {
                    "ollama" => CallOllama(fullPrompt, ct),
                    "gemini" => CallGemini(fullPrompt, ct),
                    _ => CallOpenAiCompatible(fullPrompt, ct)
                },
                retryPolicy,
                RetryExecutor.IsTransientHttpError,
                _config.OnLog,
                ct);

            Log(type, prompt, response);

            var entry = new AiMemoryEntry
            {
                Type = type, Provider = _config.Provider, PromptSummary = summary, Prompt = prompt,
                Response = response, Tags = EnrichTags(tags, response), CacheKey = cacheKey ?? "",
                PromptVersion = promptVersion ?? ""
            };
            _memory.Save(entry);

            return new AiResponse { Ok = true, Explanation = response, MemoryId = entry.Id };
        }
        catch (Exception ex) when (ShouldFallback(ex))
        {
            AiTelemetry.RecordError(activity, ex);
            // Automatic provider fallback
            var fallbackResult = await TryFallbackAsync(fullPrompt, type, summary, tags, cacheKey, promptVersion, prompt, ct);
            if (fallbackResult != null) return fallbackResult;

            Log(type, prompt, $"ERROR: {ex.Message}");
            return ClassifyError(ex);
        }
        catch (HttpRequestException ex)
        {
            Log(type, prompt, $"ERROR: {ex.Message}");
            return new AiResponse { Ok = false, Message = $"Cannot connect to {_config.Provider}.", Details = ex.Message };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            Log(type, prompt, $"ERROR: Timed out after {_config.TimeoutSeconds}s");
            return new AiResponse { Ok = false, Message = $"Request timed out after {_config.TimeoutSeconds}s." };
        }
        catch (OperationCanceledException)
        {
            return new AiResponse { Ok = false, Message = "Request was cancelled." };
        }
        catch (Exception ex)
        {
            Log(type, prompt, $"ERROR: {ex.Message}");
            return new AiResponse { Ok = false, Message = ex.Message };
        }
    }

    // --- Automatic Provider Fallback ---

    bool ShouldFallback(Exception ex)
    {
        if (_config.FallbackProviders.Count == 0) return false;
        var msg = ex.Message.ToLowerInvariant();
        return msg.Contains("rate_limit") || msg.Contains("too large") || msg.Contains("unauthorized") ||
               msg.Contains("429") || msg.Contains("413") || msg.Contains("401") || msg.Contains("503") ||
               ex is TaskCanceledException || ex is HttpRequestException;
    }

    async Task<AiResponse?> TryFallbackAsync(string fullPrompt, string type, string summary, List<string> tags, string? cacheKey, string? promptVersion, string originalPrompt, CancellationToken ct)
    {
        var resolver = _clientResolver ?? TryGetFactoryClient;
        foreach (var fallbackProvider in _config.FallbackProviders)
        {
            if (fallbackProvider.Equals(_config.Provider, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                _config.OnLog?.Invoke($"Falling back to {fallbackProvider}...");
                var fallbackClient = resolver(fallbackProvider);
                var result = await fallbackClient.GenerateAsync(originalPrompt, type, summary, tags, cacheKey, ct, promptVersion);
                if (result.Ok) return result;
            }
            catch { continue; }
        }
        return null;
    }

    static IAiClient TryGetFactoryClient(string provider)
    {
        try { return AiClientFactory.GetClient(provider); }
        catch { throw new InvalidOperationException($"No client resolver configured and AiClientFactory not initialized for fallback to '{provider}'."); }
    }

    static AiResponse ClassifyError(Exception ex) => ex switch
    {
        HttpRequestException => new AiResponse { Ok = false, Message = "Cannot connect to provider.", Details = ex.Message },
        TaskCanceledException => new AiResponse { Ok = false, Message = "Request timed out." },
        _ => new AiResponse { Ok = false, Message = ex.Message }
    };

    public async IAsyncEnumerable<string> StreamAsync(string prompt, string type, string summary, List<string> tags, string? cacheKey = null, [EnumeratorCancellation] CancellationToken ct = default)
    {
        string? cachedResponse = null;
        if (cacheKey != null)
        {
            var cached = _memory.FindApprovedByKey(cacheKey);
            if (cached != null) cachedResponse = cached.Response;
        }

        string fullPrompt;
        if (UseRag && _memory is not NullMemoryStore)
        {
            var isRichProvider = _config.Provider != "ollama";
            if (cachedResponse != null)
            {
                var incrementalPrompt = $"PREVIOUS GOOD RESPONSE (enhance with current data):\n{cachedResponse}\n\n---\nCURRENT DATA:\n{prompt}\n\nRefine with current data. Keep what's accurate, update what changed.";
                var similar = _memory.FindSimilar(type, tags, isRichProvider ? 3 : 1);
                var curated = _memory.GetCuratedExamples(type);
                fullPrompt = BuildRagPrompt(incrementalPrompt, similar, curated, isRichProvider);
            }
            else
            {
                var similar = _memory.FindSimilar(type, tags, isRichProvider ? 5 : 2);
                var curated = _memory.GetCuratedExamples(type);
                fullPrompt = BuildRagPrompt(prompt, similar, curated, isRichProvider);
            }
        }
        else
        {
            fullPrompt = cachedResponse != null
                ? $"PREVIOUS GOOD RESPONSE (enhance with current data):\n{cachedResponse}\n\n---\nCURRENT DATA:\n{prompt}\n\nRefine with current data. Keep what's accurate, update what changed."
                : prompt;
        }

        var fullResponse = new StringBuilder();

        if (_config.Provider == "ollama")
        {
            await foreach (var token in StreamOllama(fullPrompt, ct))
            {
                fullResponse.Append(token);
                yield return token;
            }
        }
        else if (_config.Provider == "gemini")
        {
            await foreach (var token in StreamGemini(fullPrompt, ct))
            {
                fullResponse.Append(token);
                yield return token;
            }
        }
        else
        {
            await foreach (var token in StreamOpenAiCompatible(fullPrompt, ct))
            {
                fullResponse.Append(token);
                yield return token;
            }
        }

        var explanation = fullResponse.ToString().Trim();
        if (!string.IsNullOrEmpty(explanation))
        {
            Log(type, prompt, explanation);
            var entry = new AiMemoryEntry
            {
                Type = type, Provider = _config.Provider, PromptSummary = summary, Prompt = prompt,
                Response = explanation, Tags = EnrichTags(tags, explanation), CacheKey = cacheKey ?? ""
            };
            _memory.Save(entry);
        }
    }

    public async Task<AiStructuredResponse<T>> GenerateStructuredAsync<T>(string prompt, string type, string summary, List<string> tags, JsonResponseSchema schema, string? cacheKey = null, CancellationToken ct = default, string? promptVersion = null) where T : class
    {
        if (cacheKey != null)
        {
            var cached = _memory.FindApprovedByKey(cacheKey);
            if (cached != null && prompt.Length <= cached.Prompt.Length * 1.15)
            {
                var cachedParsed = TryParse<T>(cached.Response);
                return new AiStructuredResponse<T>
                {
                    Ok = true, Data = cachedParsed, RawText = cached.Response,
                    MemoryId = cached.Id, Cached = true, ParsedSuccessfully = cachedParsed != null
                };
            }
        }

        var fullPrompt = prompt;
        if (UseRag && _memory is not NullMemoryStore)
        {
            var isRichProvider = _config.Provider != "ollama";
            var curated = _memory.GetCuratedExamples(type);
            var similar = _memory.FindSimilar(type, tags, isRichProvider ? 5 : 2);
            fullPrompt = BuildRagPrompt(prompt, similar, curated, isRichProvider);
        }

        try
        {
            var retryPolicy = _config.Retry ?? RetryPolicy.Default;
            var response = await RetryExecutor.ExecuteAsync(
                () => _config.Provider switch
                {
                    "ollama" => CallOllamaStructured(fullPrompt, schema, ct),
                    "gemini" => CallGeminiStructured(fullPrompt, schema, ct),
                    _ => CallOpenAiCompatibleStructured(fullPrompt, schema, ct)
                },
                retryPolicy,
                RetryExecutor.IsTransientHttpError,
                _config.OnLog,
                ct);

            Log(type, prompt, response);

            var entry = new AiMemoryEntry
            {
                Type = type, Provider = _config.Provider, PromptSummary = summary, Prompt = prompt,
                Response = response, Tags = EnrichTags(tags, response), CacheKey = cacheKey ?? "",
                PromptVersion = promptVersion ?? ""
            };
            _memory.Save(entry);

            var parsed = TryParse<T>(response);
            return new AiStructuredResponse<T>
            {
                Ok = true, Data = parsed, RawText = response,
                MemoryId = entry.Id, ParsedSuccessfully = parsed != null
            };
        }
        catch (HttpRequestException ex)
        {
            Log(type, prompt, $"ERROR: {ex.Message}");
            return new AiStructuredResponse<T> { Ok = false, Message = $"Cannot connect to {_config.Provider}. {ex.Message}" };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            Log(type, prompt, $"ERROR: Timed out after {_config.TimeoutSeconds}s");
            return new AiStructuredResponse<T> { Ok = false, Message = $"Request timed out after {_config.TimeoutSeconds}s." };
        }
        catch (OperationCanceledException)
        {
            return new AiStructuredResponse<T> { Ok = false, Message = "Request was cancelled." };
        }
        catch (Exception ex)
        {
            Log(type, prompt, $"ERROR: {ex.Message}");
            return new AiStructuredResponse<T> { Ok = false, Message = ex.Message };
        }
    }

    static T? TryParse<T>(string json) where T : class
    {
        try
        {
            var trimmed = json.Trim();
            // Handle cases where LLM wraps JSON in markdown code fences
            if (trimmed.StartsWith("```"))
            {
                var start = trimmed.IndexOf('\n');
                var end = trimmed.LastIndexOf("```");
                if (start > 0 && end > start)
                    trimmed = trimmed[(start + 1)..end].Trim();
            }
            return JsonConvert.DeserializeObject<T>(trimmed);
        }
        catch { return null; }
    }

    public async Task<AiCoTResponse> GenerateWithReasoningAsync(string prompt, string type, string summary, List<string> tags, string? cacheKey = null, CancellationToken ct = default, string? promptVersion = null)
    {
        // Wrap prompt with CoT instructions
        var cotPrompt = ChainOfThought.WrapPrompt(prompt);
        var result = await GenerateAsync(cotPrompt, type, summary, tags, cacheKey, ct, promptVersion);

        if (!result.Ok)
            return new AiCoTResponse { Ok = false, Message = result.Message, Details = result.Details };

        var parsed = ChainOfThought.Parse(result.Explanation);
        return new AiCoTResponse
        {
            Ok = true,
            Answer = parsed.Answer,
            Reasoning = parsed.Reasoning,
            MemoryId = result.MemoryId,
            Cached = result.Cached
        };
    }

    public async Task<AiCoTStructuredResponse<T>> GenerateStructuredWithReasoningAsync<T>(string prompt, string type, string summary, List<string> tags, JsonResponseSchema schema, string? cacheKey = null, CancellationToken ct = default, string? promptVersion = null) where T : class
    {
        // For structured + CoT: ask for reasoning in text, then the JSON answer
        var cotPrompt = prompt +
            "\n\nIMPORTANT: Think step by step. First write your reasoning inside <thinking> tags, " +
            "then provide your final JSON answer inside <answer> tags.\n" +
            "Example: <thinking>...analysis...</thinking>\n<answer>{...json...}</answer>";

        // Use non-structured call since we need to parse tags from free text
        var result = await GenerateAsync(cotPrompt, type, summary, tags, cacheKey, ct, promptVersion);

        if (!result.Ok)
            return new AiCoTStructuredResponse<T> { Ok = false, Message = result.Message };

        var parsed = ChainOfThought.Parse(result.Explanation);
        var data = TryParse<T>(parsed.Answer);

        return new AiCoTStructuredResponse<T>
        {
            Ok = true,
            Data = data,
            Answer = parsed.Answer,
            Reasoning = parsed.Reasoning,
            MemoryId = result.MemoryId,
            Cached = result.Cached,
            ParsedSuccessfully = data != null
        };
    }

    public void RateResponse(string memoryId, int rating) => _memory.Rate(memoryId, rating);

    // --- Provider implementations ---

    async Task<string> CallOllama(string prompt, CancellationToken ct)
    {
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model, ["prompt"] = prompt, ["stream"] = false,
            ["keep_alive"] = _config.KeepAlive,
            ["options"] = BuildOllamaOptions()
        };
        if (!string.IsNullOrEmpty(_config.SystemPrompt))
            req["system"] = _config.SystemPrompt;

        var json = JsonConvert.SerializeObject(req);
        using var cts = CreateTimeoutCts(ct);
        var response = await _http.PostAsync(_config.BaseUrl, new StringContent(json, Encoding.UTF8, "application/json"), cts.Token);
        var body = await response.Content.ReadAsStringAsync(cts.Token);
        if (!response.IsSuccessStatusCode) throw new Exception($"Ollama {response.StatusCode}: {body}");
        return JObject.Parse(body)["response"]?.ToString()?.Trim() ?? "";
    }

    async Task<string> CallOllamaStructured(string prompt, JsonResponseSchema schema, CancellationToken ct)
    {
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model, ["prompt"] = prompt, ["stream"] = false,
            ["keep_alive"] = _config.KeepAlive,
            ["format"] = schema.Schema,
            ["options"] = BuildOllamaOptions()
        };
        if (!string.IsNullOrEmpty(_config.SystemPrompt))
            req["system"] = _config.SystemPrompt;

        var json = JsonConvert.SerializeObject(req);
        using var cts = CreateTimeoutCts(ct);
        var response = await _http.PostAsync(_config.BaseUrl, new StringContent(json, Encoding.UTF8, "application/json"), cts.Token);
        var body = await response.Content.ReadAsStringAsync(cts.Token);
        if (!response.IsSuccessStatusCode) throw new Exception($"Ollama {response.StatusCode}: {body}");
        return JObject.Parse(body)["response"]?.ToString()?.Trim() ?? "";
    }

    async Task<string> CallOpenAiCompatible(string prompt, CancellationToken ct)
    {
        var messages = BuildMessages(prompt);
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model,
            ["messages"] = messages,
            ["max_tokens"] = _config.MaxTokens,
            ["temperature"] = _config.Temperature,
            ["top_p"] = 0.95,
            ["frequency_penalty"] = 0.1
        };
        var json = JsonConvert.SerializeObject(req);
        var httpReq = new HttpRequestMessage(HttpMethod.Post, _config.BaseUrl) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        AddAuthHeaders(httpReq);
        using var cts = CreateTimeoutCts(ct);
        var sw = Stopwatch.StartNew();
        var response = await _http.SendAsync(httpReq, cts.Token);
        sw.Stop();
        var body = await response.Content.ReadAsStringAsync(cts.Token);
        if (!response.IsSuccessStatusCode) throw new Exception($"{_config.Provider} {response.StatusCode}: {body}");

        if (_metrics is not null)
        {
            var p = _config.Provider.ToLowerInvariant();
            if (p == "groq")
                await _metrics.RecordGroqChatAsync(body, response.Headers, _config.Model, sw.Elapsed, cts.Token);
            else if (p == "openrouter")
                _metrics.RecordOpenRouterChat(body, _config.Model, sw.Elapsed);
            else
                _metrics.RecordOpenAiCompatibleChat(body, _config.Model, sw.Elapsed, p);
        }

        return JObject.Parse(body)["choices"]?[0]?["message"]?["content"]?.ToString()?.Trim() ?? "";
    }

    async Task<string> CallOpenAiCompatibleStructured(string prompt, JsonResponseSchema schema, CancellationToken ct)
    {
        var messages = BuildMessages(prompt);
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model,
            ["messages"] = messages,
            ["max_tokens"] = _config.MaxTokens,
            ["temperature"] = _config.Temperature,
            ["top_p"] = 0.95,
            ["frequency_penalty"] = 0.1,
            ["response_format"] = new Dictionary<string, object>
            {
                ["type"] = "json_schema",
                ["json_schema"] = new Dictionary<string, object>
                {
                    ["name"] = schema.Name,
                    ["strict"] = true,
                    ["schema"] = schema.Schema
                }
            }
        };
        var json = JsonConvert.SerializeObject(req);
        var httpReq = new HttpRequestMessage(HttpMethod.Post, _config.BaseUrl) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        AddAuthHeaders(httpReq);
        using var cts = CreateTimeoutCts(ct);
        var sw = Stopwatch.StartNew();
        var response = await _http.SendAsync(httpReq, cts.Token);
        sw.Stop();
        var body = await response.Content.ReadAsStringAsync(cts.Token);
        if (!response.IsSuccessStatusCode) throw new Exception($"{_config.Provider} {response.StatusCode}: {body}");

        if (_metrics is not null)
        {
            var p = _config.Provider.ToLowerInvariant();
            if (p == "groq")
                await _metrics.RecordGroqChatAsync(body, response.Headers, _config.Model, sw.Elapsed, cts.Token);
            else if (p == "openrouter")
                _metrics.RecordOpenRouterChat(body, _config.Model, sw.Elapsed);
            else
                _metrics.RecordOpenAiCompatibleChat(body, _config.Model, sw.Elapsed, p);
        }

        return JObject.Parse(body)["choices"]?[0]?["message"]?["content"]?.ToString()?.Trim() ?? "";
    }

    async Task<string> CallGemini(string prompt, CancellationToken ct)
    {
        var contents = BuildGeminiContents(prompt);
        var req = new Dictionary<string, object> { ["contents"] = contents };
        if (_config.MaxTokens > 0)
            req["generationConfig"] = new { maxOutputTokens = _config.MaxTokens, temperature = _config.Temperature };
        var json = JsonConvert.SerializeObject(req);
        var url = _config.BaseUrl + (_config.BaseUrl.Contains("?") ? "&" : "?") + "key=" + _config.ApiKey;
        var httpReq = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        foreach (var (key, value) in _config.CustomHeaders)
            httpReq.Headers.TryAddWithoutValidation(key, value);
        using var cts = CreateTimeoutCts(ct);
        var sw = Stopwatch.StartNew();
        var response = await _http.SendAsync(httpReq, cts.Token);
        sw.Stop();
        var body = await response.Content.ReadAsStringAsync(cts.Token);
        if (!response.IsSuccessStatusCode) throw new Exception($"Gemini {response.StatusCode}: {body}");

        if (_metrics is not null)
            _metrics.RecordGeminiGenerate(body, _config.Model, sw.Elapsed);

        var jObj = JObject.Parse(body);
        return jObj["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.ToString()?.Trim() ?? "";
    }

    async Task<string> CallGeminiStructured(string prompt, JsonResponseSchema schema, CancellationToken ct)
    {
        var contents = BuildGeminiContents(prompt);
        var req = new Dictionary<string, object> { ["contents"] = contents };
        var genConfig = new Dictionary<string, object>
        {
            ["responseMimeType"] = "application/json",
            ["responseSchema"] = schema.Schema
        };
        if (_config.MaxTokens > 0)
        {
            genConfig["maxOutputTokens"] = _config.MaxTokens;
            genConfig["temperature"] = _config.Temperature;
        }
        req["generationConfig"] = genConfig;

        var json = JsonConvert.SerializeObject(req);
        var url = _config.BaseUrl + (_config.BaseUrl.Contains("?") ? "&" : "?") + "key=" + _config.ApiKey;
        var httpReq = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        foreach (var (key, value) in _config.CustomHeaders)
            httpReq.Headers.TryAddWithoutValidation(key, value);
        using var cts = CreateTimeoutCts(ct);
        var sw = Stopwatch.StartNew();
        var response = await _http.SendAsync(httpReq, cts.Token);
        sw.Stop();
        var body = await response.Content.ReadAsStringAsync(cts.Token);
        if (!response.IsSuccessStatusCode) throw new Exception($"Gemini {response.StatusCode}: {body}");

        if (_metrics is not null)
            _metrics.RecordGeminiGenerate(body, _config.Model, sw.Elapsed);

        var jObj = JObject.Parse(body);
        return jObj["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.ToString()?.Trim() ?? "";
    }

    async IAsyncEnumerable<string> StreamGemini(string prompt, [EnumeratorCancellation] CancellationToken ct)
    {
        var contents = BuildGeminiContents(prompt);
        var req = new Dictionary<string, object> { ["contents"] = contents };
        if (_config.MaxTokens > 0)
            req["generationConfig"] = new { maxOutputTokens = _config.MaxTokens, temperature = _config.Temperature };
        var json = JsonConvert.SerializeObject(req);
        var baseUrl = _config.BaseUrl.Replace(":generateContent", ":streamGenerateContent");
        var url = baseUrl + (baseUrl.Contains("?") ? "&" : "?") + "key=" + _config.ApiKey + "&alt=sse";
        var httpReq = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        foreach (var (key, value) in _config.CustomHeaders)
            httpReq.Headers.TryAddWithoutValidation(key, value);
        using var cts = CreateTimeoutCts(ct);
        using var response = await _http.SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cts.Token);
            throw new Exception($"Gemini {response.StatusCode}: {err}");
        }
        using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = await reader.ReadLineAsync(cts.Token)) != null)
        {
            cts.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(line) || !line.StartsWith("data: ")) continue;
            var payload = line["data: ".Length..];
            if (payload == "[DONE]") break;
            var chunk = JObject.Parse(payload);
            var text = chunk["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.ToString();
            if (!string.IsNullOrEmpty(text)) yield return text;
        }
    }

    object[] BuildGeminiContents(string prompt)
    {
        var parts = new List<object>();
        if (!string.IsNullOrEmpty(_config.SystemPrompt))
            parts.Add(new { text = _config.SystemPrompt + "\n\n" + prompt });
        else
            parts.Add(new { text = prompt });
        return [new { role = "user", parts }];
    }

    async IAsyncEnumerable<string> StreamOllama(string prompt, [EnumeratorCancellation] CancellationToken ct)
    {
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model, ["prompt"] = prompt, ["stream"] = true,
            ["keep_alive"] = _config.KeepAlive,
            ["options"] = BuildOllamaOptions()
        };
        if (!string.IsNullOrEmpty(_config.SystemPrompt))
            req["system"] = _config.SystemPrompt;

        var json = JsonConvert.SerializeObject(req);
        var httpReq = new HttpRequestMessage(HttpMethod.Post, _config.BaseUrl) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        using var cts = CreateTimeoutCts(ct);
        using var response = await _http.SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cts.Token);
            throw new Exception($"Ollama {response.StatusCode}: {err}");
        }
        using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = await reader.ReadLineAsync(cts.Token)) != null)
        {
            cts.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(line)) continue;
            var chunk = JObject.Parse(line);
            var token = chunk["response"]?.ToString() ?? "";
            if (!string.IsNullOrEmpty(token)) yield return token;
            if (chunk["done"]?.Value<bool>() == true) break;
        }
    }

    async IAsyncEnumerable<string> StreamOpenAiCompatible(string prompt, [EnumeratorCancellation] CancellationToken ct)
    {
        var messages = BuildMessages(prompt);
        var req = new Dictionary<string, object>
        {
            ["model"] = _config.Model,
            ["messages"] = messages,
            ["max_tokens"] = _config.MaxTokens,
            ["temperature"] = _config.Temperature,
            ["top_p"] = 0.95,
            ["frequency_penalty"] = 0.1,
            ["stream"] = true
        };
        var json = JsonConvert.SerializeObject(req);
        var httpReq = new HttpRequestMessage(HttpMethod.Post, _config.BaseUrl) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        AddAuthHeaders(httpReq);
        using var cts = CreateTimeoutCts(ct);
        using var response = await _http.SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cts.Token);
            throw new Exception($"{_config.Provider} {response.StatusCode}: {err}");
        }
        using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = await reader.ReadLineAsync(cts.Token)) != null)
        {
            cts.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(line) || line == "data: [DONE]") continue;
            if (!line.StartsWith("data: ")) continue;
            var payload = line["data: ".Length..];
            if (payload == "[DONE]") break;
            var chunk = JObject.Parse(payload);
            var token = chunk["choices"]?[0]?["delta"]?["content"]?.ToString();
            if (!string.IsNullOrEmpty(token)) yield return token;
        }
    }

    Dictionary<string, object> BuildOllamaOptions()
    {
        var opts = new Dictionary<string, object>
        {
            ["temperature"] = _config.Temperature,
            ["num_predict"] = _config.MaxTokens
        };
        if (_config.NumCtx > 0)
            opts["num_ctx"] = _config.NumCtx;
        return opts;
    }

    void AddAuthHeaders(HttpRequestMessage req)
    {
        if (!string.IsNullOrEmpty(_config.ApiKey))
        {
            if (_config.Provider == "azure")
                req.Headers.Add("api-key", _config.ApiKey);
            else
                req.Headers.Add("Authorization", $"Bearer {_config.ApiKey}");
        }
        foreach (var (key, value) in _config.CustomHeaders)
            req.Headers.TryAddWithoutValidation(key, value);
    }

    // --- Helpers ---

    object[] BuildMessages(string prompt)
    {
        var messages = new List<object>();
        var systemBudget = Math.Min(_config.MaxContextChars / 3, 1500);

        if (_config.Provider != "ollama")
        {
            var systemContent = new StringBuilder();
            if (!string.IsNullOrEmpty(_config.SystemPrompt))
                systemContent.AppendLine(_config.SystemPrompt);

            var budgetRemaining = systemBudget - systemContent.Length;

            var kb = _memory.GetKnowledgeBase();
            if (!string.IsNullOrEmpty(kb) && budgetRemaining > 200)
            {
                var maxKb = Math.Min(kb.Length, budgetRemaining - 50);
                var kbSnippet = kb.Length > maxKb ? kb[..maxKb] + "..." : kb;
                systemContent.AppendLine();
                systemContent.AppendLine("LEARNED PATTERNS:");
                systemContent.AppendLine(kbSnippet);
                budgetRemaining -= kbSnippet.Length + 20;
            }

            if (budgetRemaining > 200)
            {
                var goodEntries = _memory.GetGoodEntries(3);
                var nonCuratedGood = goodEntries.Where(e => !e.Curated).Take(2).ToList();
                if (nonCuratedGood.Count > 0)
                {
                    systemContent.AppendLine();
                    systemContent.AppendLine("EXAMPLES OF GOOD RESPONSES:");
                    foreach (var e in nonCuratedGood)
                    {
                        var snippet = $"- [{e.Type}] {e.PromptSummary}: {(e.Response.Length > 150 ? e.Response[..150] + "..." : e.Response)}";
                        if (systemContent.Length + snippet.Length > systemBudget) break;
                        systemContent.AppendLine(snippet);
                    }
                }
            }

            if (systemContent.Length > 0)
                messages.Add(new { role = "system", content = systemContent.ToString() });
        }
        else if (!string.IsNullOrEmpty(_config.SystemPrompt))
        {
            messages.Add(new { role = "system", content = _config.SystemPrompt });
        }

        messages.Add(new { role = "user", content = prompt });
        return messages.ToArray();
    }

    string BuildRagPrompt(string prompt, List<AiMemoryEntry> similar, List<AiMemoryEntry> curated, bool rich = false)
    {
        var hasCurated = curated.Count > 0;
        var good = similar.Where(s => s.Rating > 0 && !s.Curated).ToList();
        if (!hasCurated && good.Count == 0) return prompt;

        // Use provider-specific budget (2/3 of MaxContextChars for RAG, rest for system)
        var budget = _config.MaxContextChars * 2 / 3;
        var sb = new StringBuilder();

        if (hasCurated)
        {
            sb.AppendLine("FEW-SHOT EXAMPLES (gold-standard, follow this style closely):");
            var snippetMax = Math.Min(300, budget / (curated.Count + 1));
            foreach (var c in curated.Take(2))
            {
                var responseSnippet = c.Response.Length > snippetMax ? c.Response[..snippetMax] + "..." : c.Response;
                sb.AppendLine($"[{c.Type} | {c.PromptSummary}]");
                if (rich && !string.IsNullOrEmpty(c.Prompt))
                {
                    var promptSnippet = c.Prompt.Length > 150 ? c.Prompt[..150] + "..." : c.Prompt;
                    sb.AppendLine($"  Input: {promptSnippet}");
                }
                sb.AppendLine($"  Output: {responseSnippet}");
                sb.AppendLine();
                if (sb.Length > budget) break;
            }
            sb.AppendLine("---");
        }

        if (good.Count > 0 && sb.Length < budget)
        {
            sb.AppendLine("REFERENCE (verified good responses from similar queries):");
            var snippetLen = Math.Min(rich ? 300 : 120, (budget - sb.Length) / (good.Count + 1));
            foreach (var s in good.Take(3))
            {
                sb.AppendLine($"[{s.Type} | {s.PromptSummary}]:");
                sb.AppendLine(s.Response.Length > snippetLen ? s.Response[..snippetLen] + "..." : s.Response);
                sb.AppendLine();
                if (sb.Length > budget) break;
            }
            sb.AppendLine("---");
        }

        sb.Append(prompt);
        return sb.ToString();
    }

    List<string> EnrichTags(List<string> tags, string response)
    {
        if (_config.EnrichmentKeywords.Count == 0) return new List<string>(tags);
        var enriched = new List<string>(tags);
        var lower = response.ToLowerInvariant();
        foreach (var kw in _config.EnrichmentKeywords)
            if (lower.Contains(kw, StringComparison.OrdinalIgnoreCase) && !enriched.Contains(kw))
                enriched.Add(kw);
        return enriched;
    }

    void Log(string type, string prompt, string response)
    {
        if (_logFile == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_logFile)!);
            var entry = $"\n= [{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Provider={_config.Provider} Type={type} =\n" +
                        $"--- PROMPT ({prompt.Length} chars) ---\n{prompt}\n" +
                        $"--- RESPONSE ({response.Length} chars) ---\n{response}\n";
            File.AppendAllText(_logFile, entry);
        }
        catch (Exception ex) { _config.OnLog?.Invoke($"Log write failed: {ex.Message}"); }
    }
}
