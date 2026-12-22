using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.Functions;

/// <summary>
/// Fires every 15 minutes and sends the daily summary when it is due (20:00 New Zealand time, once per New Zealand day, daylight
/// saving aware). All the decisions are in <see cref="DailySummaryRunner"/>; most runs do one table read and stop.
/// </summary>
public sealed class DailySummaryTimer
{
    public const string Schedule = "0 */15 * * * *";

    private readonly DailySummaryRunner _runner;
    private readonly ILogger<DailySummaryTimer> _logger;

    public DailySummaryTimer(DailySummaryRunner runner, ILogger<DailySummaryTimer> logger)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(logger);
        _runner = runner;
        _logger = logger;
    }

    [Function("DailySummaryTimer")]
    public async Task Run([TimerTrigger(Schedule)] TimerInfo timer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(timer);

        try
        {
            var result = await _runner.RunAsync(cancellationToken);
            if (result.Outcome != SummaryOutcome.NotDue)
            {
                _logger.LogInformation("Daily summary: {Outcome}.", result.Outcome);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError("The daily summary crashed: {Error}", LogRedaction.Describe(ex));
            throw;
        }
    }
}
