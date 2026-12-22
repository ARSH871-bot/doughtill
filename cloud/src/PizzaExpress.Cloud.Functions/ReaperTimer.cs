using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.Functions;

/// <summary>
/// Reaper A: every 15 minutes it deletes the expired labs (and only provable, expired labs), reports what it cannot delete and a
/// stale Reaper B, reads the month's cost once an hour and runs the emergency stop at 60% / 80% of the budget on its own
/// (ruling R-C6), and records its heartbeat. The work is in <see cref="ReaperRunner"/>, shared with <c>pe-lab reap --once</c>.
/// </summary>
public sealed class ReaperTimer
{
    /// <summary>Every 15 minutes, on the quarter hour (six-field NCRONTAB: second minute hour day month weekday).</summary>
    public const string Schedule = "0 */15 * * * *";

    private readonly ReaperRunner _runner;
    private readonly ILogger<ReaperTimer> _logger;

    public ReaperTimer(ReaperRunner runner, ILogger<ReaperTimer> logger)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(logger);
        _runner = runner;
        _logger = logger;
    }

    [Function("ReaperTimer")]
    public async Task Run([TimerTrigger(Schedule)] TimerInfo timer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(timer);

        if (timer.IsPastDue)
        {
            _logger.LogWarning("The reaper timer is running late (past due); running now.");
        }

        try
        {
            var result = await _runner.RunOnceAsync(dryRun: false, cancellationToken);
            _logger.LogInformation(
                "Reaper A: {Deleted} deleted, {Failed} delete failure(s), healthy={Healthy}.", result.Deleted.Count, result.DeleteFailures.Count, result.Healthy);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The runner reports every expected failure itself; this is a bug. Make the invocation fail visibly (the stale heartbeat
            // is then reported by Reaper B) and never print the raw exception text, which can carry ids.
            _logger.LogError("Reaper A crashed: {Error}", LogRedaction.Describe(ex));
            throw;
        }
    }
}
