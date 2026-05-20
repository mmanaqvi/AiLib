using Microsoft.Extensions.Logging;

namespace AiLib;

/// <summary>
/// Bridges Microsoft.Extensions.Logging.ILogger to AiLib's Action&lt;string&gt; callbacks.
/// Use this when integrating AiLib into apps that use structured logging.
/// 
/// Usage:
///   var ai = new AiServiceBuilder()
///       .WithConfig(config)
///       .WithLogger(loggerFactory.CreateLogger("AiLib"))
///       .Build();
/// </summary>
public static class AiLoggerExtensions
{
    /// <summary>Use an ILogger for all AiLib logging (replaces WithLogging/WithErrorHandler).</summary>
    public static AiServiceBuilder WithLogger(this AiServiceBuilder builder, ILogger logger)
    {
        builder.WithLogging(msg => logger.LogInformation("{AiLibMessage}", msg));
        builder.WithErrorHandler(msg => logger.LogError("{AiLibError}", msg));
        return builder;
    }

    /// <summary>Use an ILoggerFactory — creates a category-specific logger.</summary>
    public static AiServiceBuilder WithLoggerFactory(this AiServiceBuilder builder, ILoggerFactory factory)
    {
        return builder.WithLogger(factory.CreateLogger("AiLib"));
    }
}
