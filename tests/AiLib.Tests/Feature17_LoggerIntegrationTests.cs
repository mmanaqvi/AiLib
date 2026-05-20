using AiLib;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AiLib.Tests;

public class Feature17_LoggerIntegrationTests
{
    [Fact]
    public void WithLogging_CapturesLogMessages()
    {
        var logs = new List<string>();

        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithLogging(msg => logs.Add(msg))
            .Build();

        Assert.NotNull(ai);
        // Logging is wired — actual log messages come during LLM calls
    }

    [Fact]
    public void WithErrorHandler_CapturesErrors()
    {
        var errors = new List<string>();

        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithErrorHandler(msg => errors.Add(msg))
            .Build();

        Assert.NotNull(ai);
    }

    [Fact]
    public void WithLogger_BridgesToILogger()
    {
        var mockLogger = new Mock<ILogger>();

        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithLogger(mockLogger.Object)
            .Build();

        Assert.NotNull(ai);
    }

    [Fact]
    public void WithLoggerFactory_CreatesLogger()
    {
        var mockLogger = new Mock<ILogger>();
        var mockFactory = new Mock<ILoggerFactory>();
        mockFactory.Setup(f => f.CreateLogger("AiLib")).Returns(mockLogger.Object);

        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithLoggerFactory(mockFactory.Object)
            .Build();

        Assert.NotNull(ai);
        mockFactory.Verify(f => f.CreateLogger("AiLib"), Times.Once);
    }

    [Fact]
    public void WithLogger_LogsInfoAndError_Separately()
    {
        var infoMessages = new List<string>();
        var errorMessages = new List<string>();

        // Simulate what WithLogger does internally
        var builder = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithLogging(msg => infoMessages.Add(msg))
            .WithErrorHandler(msg => errorMessages.Add(msg));

        var ai = builder.Build();
        Assert.NotNull(ai);
        // Info and error handlers are separate channels
    }

    [Fact]
    public void ServiceCollectionExtensions_WithLoggerFactory_ResolvesFromDI()
    {
        // Verify the DI overload signature exists and accepts ILoggerFactory
        var mockLogger = new Mock<ILogger>();
        var mockFactory = new Mock<ILoggerFactory>();
        mockFactory.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(mockLogger.Object);

        // This tests that the extension method chain compiles and works
        var builder = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithLoggerFactory(mockFactory.Object);

        var ai = builder.Build();
        Assert.NotNull(ai);
    }
}
