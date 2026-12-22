using Microsoft.Extensions.Logging;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.Functions;

/// <summary>Sends what the guard says to the Functions logger (which goes to Application Insights and the guard's Log Analytics workspace).</summary>
public sealed class LoggerGuardLog : IGuardLog
{
    private readonly ILogger _logger;

    public LoggerGuardLog(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public void Info(string message) => _logger.LogInformation("{Message}", message);

    public void Warning(string message) => _logger.LogWarning("{Message}", message);

    public void Error(string message) => _logger.LogError("{Message}", message);
}
