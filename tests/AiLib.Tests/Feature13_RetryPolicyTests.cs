using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature13_RetryPolicyTests
{
    // --- Policy Presets ---

    [Fact]
    public void Default_Has2Retries()
    {
        var p = RetryPolicy.Default;
        Assert.Equal(2, p.MaxRetries);
        Assert.Equal(TimeSpan.FromSeconds(1), p.InitialDelay);
        Assert.Equal(2.0, p.BackoffMultiplier);
        Assert.True(p.Jitter);
    }

    [Fact]
    public void None_HasZeroRetries()
    {
        var p = RetryPolicy.None;
        Assert.Equal(0, p.MaxRetries);
    }

    [Fact]
    public void Aggressive_Has4Retries_500msStart()
    {
        var p = RetryPolicy.Aggressive;
        Assert.Equal(4, p.MaxRetries);
        Assert.Equal(TimeSpan.FromMilliseconds(500), p.InitialDelay);
    }

    [Fact]
    public void Custom_PolicyValues()
    {
        var p = new RetryPolicy
        {
            MaxRetries = 5,
            InitialDelay = TimeSpan.FromMilliseconds(100),
            BackoffMultiplier = 3.0,
            MaxDelay = TimeSpan.FromSeconds(10),
            Jitter = false
        };

        Assert.Equal(5, p.MaxRetries);
        Assert.Equal(100, p.InitialDelay.TotalMilliseconds);
        Assert.Equal(3.0, p.BackoffMultiplier);
        Assert.Equal(10, p.MaxDelay.TotalSeconds);
        Assert.False(p.Jitter);
    }

    // --- RetryExecutor ---

    [Fact]
    public async Task ExecuteAsync_NoRetry_RunsOnce()
    {
        var count = 0;
        var result = await RetryExecutor.ExecuteAsync(
            () => { count++; return Task.FromResult("ok"); },
            RetryPolicy.None, _ => true);

        Assert.Equal("ok", result);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task ExecuteAsync_SucceedsOnFirstTry_NoRetry()
    {
        var count = 0;
        var result = await RetryExecutor.ExecuteAsync(
            () => { count++; return Task.FromResult("success"); },
            RetryPolicy.Default, _ => true);

        Assert.Equal("success", result);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task ExecuteAsync_RetriesOnTransientError()
    {
        var count = 0;
        var result = await RetryExecutor.ExecuteAsync(
            () =>
            {
                count++;
                if (count < 3) throw new HttpRequestException("503");
                return Task.FromResult("recovered");
            },
            new RetryPolicy { MaxRetries = 3, InitialDelay = TimeSpan.FromMilliseconds(1), Jitter = false },
            RetryExecutor.IsTransientHttpError);

        Assert.Equal("recovered", result);
        Assert.Equal(3, count);
    }

    [Fact]
    public async Task ExecuteAsync_ThrowsAfterMaxRetries()
    {
        var count = 0;

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            RetryExecutor.ExecuteAsync<string>(
                () => { count++; throw new HttpRequestException("always fails"); },
                new RetryPolicy { MaxRetries = 2, InitialDelay = TimeSpan.FromMilliseconds(1), Jitter = false },
                RetryExecutor.IsTransientHttpError));

        Assert.Equal(3, count); // 1 initial + 2 retries
    }

    [Fact]
    public async Task ExecuteAsync_DoesNotRetry_NonTransientError()
    {
        var count = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RetryExecutor.ExecuteAsync<string>(
                () => { count++; throw new InvalidOperationException("logic error"); },
                RetryPolicy.Default,
                RetryExecutor.IsTransientHttpError));

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task ExecuteAsync_RespectsCancellation()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            RetryExecutor.ExecuteAsync(
                () => Task.FromResult("never"),
                RetryPolicy.Default,
                _ => true,
                ct: cts.Token));
    }

    [Fact]
    public async Task ExecuteAsync_LogsRetryAttempts()
    {
        var logs = new List<string>();
        var count = 0;

        await RetryExecutor.ExecuteAsync(
            () =>
            {
                count++;
                if (count < 2) throw new HttpRequestException("503");
                return Task.FromResult("ok");
            },
            new RetryPolicy { MaxRetries = 2, InitialDelay = TimeSpan.FromMilliseconds(1), Jitter = false },
            RetryExecutor.IsTransientHttpError,
            onLog: msg => logs.Add(msg));

        Assert.Single(logs);
        Assert.Contains("Retry", logs[0]);
    }

    // --- IsTransientHttpError ---

    [Fact]
    public void IsTransient_HttpRequestException_True()
    {
        Assert.True(RetryExecutor.IsTransientHttpError(new HttpRequestException("connection refused")));
    }

    [Fact]
    public void IsTransient_TaskCanceledException_True()
    {
        Assert.True(RetryExecutor.IsTransientHttpError(new TaskCanceledException()));
    }

    [Fact]
    public void IsTransient_429_True()
    {
        Assert.True(RetryExecutor.IsTransientHttpError(new Exception("HTTP 429 Too Many Requests")));
    }

    [Fact]
    public void IsTransient_503_True()
    {
        Assert.True(RetryExecutor.IsTransientHttpError(new Exception("503 Service Unavailable")));
    }

    [Fact]
    public void IsTransient_502_True()
    {
        Assert.True(RetryExecutor.IsTransientHttpError(new Exception("502 Bad Gateway")));
    }

    [Fact]
    public void IsTransient_RateLimit_True()
    {
        Assert.True(RetryExecutor.IsTransientHttpError(new Exception("rate_limit exceeded")));
    }

    [Fact]
    public void IsTransient_NonTransient_False()
    {
        Assert.False(RetryExecutor.IsTransientHttpError(new InvalidOperationException("bad logic")));
    }

    // --- Config Integration ---

    [Fact]
    public void RetryPolicy_CanBeSetOnAiConfig()
    {
        var config = new AiProviderConfig();
        config.Gemini.Retry = new RetryPolicy { MaxRetries = 5 };
        config.Ollama.Retry = RetryPolicy.None;

        Assert.Equal(5, config.Gemini.Retry.MaxRetries);
        Assert.Equal(0, config.Ollama.Retry.MaxRetries);
    }

    [Fact]
    public void RetryPolicy_NullByDefault()
    {
        var config = new AiProviderConfig();
        Assert.Null(config.Ollama.Retry);
        Assert.Null(config.Gemini.Retry);
    }
}
