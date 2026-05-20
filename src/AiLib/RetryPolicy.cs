namespace AiLib;

/// <summary>
/// Retry policy configuration for transient LLM failures (429, 503, timeouts).
/// </summary>
public class RetryPolicy
{
    /// <summary>Maximum number of retry attempts (0 = no retries).</summary>
    public int MaxRetries { get; set; } = 2;
    /// <summary>Initial delay before first retry.</summary>
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(1);
    /// <summary>Multiplier applied to delay after each retry.</summary>
    public double BackoffMultiplier { get; set; } = 2.0;
    /// <summary>Maximum delay between retries.</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>Add random jitter to avoid thundering herd.</summary>
    public bool Jitter { get; set; } = true;

    public static RetryPolicy None => new() { MaxRetries = 0 };
    public static RetryPolicy Default => new();
    public static RetryPolicy Aggressive => new() { MaxRetries = 4, InitialDelay = TimeSpan.FromMilliseconds(500) };
}

/// <summary>
/// Executes async operations with exponential backoff retry on transient failures.
/// </summary>
public static class RetryExecutor
{
    private static readonly Random Rng = new();

    public static async Task<T> ExecuteAsync<T>(
        Func<Task<T>> action,
        RetryPolicy policy,
        Func<Exception, bool> isTransient,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (policy.MaxRetries == 0)
            return await action();

        var delay = policy.InitialDelay;
        Exception? lastException = null;

        for (int attempt = 0; attempt <= policy.MaxRetries; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return await action();
            }
            catch (Exception ex) when (attempt < policy.MaxRetries && isTransient(ex))
            {
                lastException = ex;
                var actualDelay = policy.Jitter
                    ? delay + TimeSpan.FromMilliseconds(Rng.Next(0, (int)delay.TotalMilliseconds / 2))
                    : delay;

                if (actualDelay > policy.MaxDelay)
                    actualDelay = policy.MaxDelay;

                onLog?.Invoke($"[Retry] Attempt {attempt + 1} failed ({ex.GetType().Name}), retrying in {actualDelay.TotalMilliseconds:F0}ms...");
                await Task.Delay(actualDelay, ct);

                delay = TimeSpan.FromMilliseconds(delay.TotalMilliseconds * policy.BackoffMultiplier);
            }
        }

        throw lastException!;
    }

    public static bool IsTransientHttpError(Exception ex)
    {
        if (ex is TaskCanceledException) return true;
        if (ex is HttpRequestException) return true;
        var msg = ex.Message.ToLowerInvariant();
        return msg.Contains("429") || msg.Contains("503") || msg.Contains("502") ||
               msg.Contains("rate_limit") || msg.Contains("overloaded") ||
               msg.Contains("temporarily unavailable");
    }
}
