using System.Globalization;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>Remembers when each reaper last read the month's cost, so it reads it about once an hour and not on every 15-minute run.</summary>
public interface ICostCheckSchedule
{
    /// <summary>True (and the time is recorded) when this reaper's hourly cost check is due; false when it ran less than an hour ago. When it cannot tell, it says true.</summary>
    Task<bool> TryStartAsync(string reaperName, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>
/// The attempt time is written BEFORE the cost is read, so a cost service that is throttling or failing is asked once an hour, not
/// every run. A recorded time in the future (clock step back) counts as due: a damaged record must never switch the check off.
/// </summary>
public sealed class CostCheckSchedule : ICostCheckSchedule
{
    internal const string Partition = "costcheck";
    internal const string LastKey = "lastUtc";

    private readonly IStateTable _table;

    public CostCheckSchedule(IStateTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
    }

    public async Task<bool> TryStartAsync(string reaperName, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reaperName);

        var rowKey = new string(reaperName.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        try
        {
            var row = await _table.GetAsync(Partition, rowKey, cancellationToken);
            if (row is not null && row.Values.TryGetValue(LastKey, out var text) && StateText.TryInstant(text, out var last))
            {
                var age = now - last;
                if (age >= TimeSpan.Zero && age < GuardSettings.CostCheckInterval - GuardSettings.CostCheckSlack)
                {
                    return false;
                }
            }

            await _table.UpsertAsync(new StateRow(Partition, rowKey, StateText.Values(LastKey, StateText.FromInstant(now))), cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
    }
}

/// <summary>What the hourly cost check found and did. <see cref="Checked"/> is false when it was not due.</summary>
public sealed record CostWatchResult(
    bool Checked,
    decimal? MonthToDateNzd,
    EmergencyLevel? Triggered,
    string? UnavailableReason,
    EmergencyResult? Emergency,
    IReadOnlyList<string> AlertsRaised);

/// <summary>
/// Ruling R-C6: the emergency stop must not depend only on the budget alert reaching a function. Once an hour a reaper reads the
/// month-to-date cost itself and runs labs-off at 60% of the budget and core-off at 80%. Without cost data it says so (once a day)
/// and the time-based reaping carries on: unknown spend never deletes anything by itself and never counts as zero.
/// </summary>
public sealed class CostWatch
{
    private readonly ICostQuery _costs;
    private readonly ICostCheckSchedule _schedule;
    private readonly EmergencyStopper _emergency;
    private readonly AlertCenter _alerts;
    private readonly TimeProvider _time;
    private readonly IGuardLog _log;
    private readonly string _reaperName;

    public CostWatch(
        ICostQuery costs, ICostCheckSchedule schedule, EmergencyStopper emergency, AlertCenter alerts, TimeProvider time, IGuardLog log, string reaperName)
    {
        ArgumentNullException.ThrowIfNull(costs);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(emergency);
        ArgumentNullException.ThrowIfNull(alerts);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentException.ThrowIfNullOrWhiteSpace(reaperName);
        _costs = costs;
        _schedule = schedule;
        _emergency = emergency;
        _alerts = alerts;
        _time = time;
        _log = log;
        _reaperName = reaperName;
    }

    public async Task<CostWatchResult> RunIfDueAsync(CancellationToken cancellationToken = default)
    {
        if (!await _schedule.TryStartAsync(_reaperName, _time.GetUtcNow(), cancellationToken))
        {
            return new CostWatchResult(false, null, null, null, null, Array.Empty<string>());
        }

        Reading<decimal> reading;
        try
        {
            reading = await _costs.MonthToDateNzdAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            reading = Reading<decimal>.Unavailable("Reading the month's cost failed: " + LogRedaction.Describe(ex));
        }

        if (!reading.TryGet(out var spent))
        {
            var raised = new List<string>();
            _log.Warning("The month's cost is unavailable; expired labs are still reaped by time. " + reading.UnavailableReason);
            var outcome = await _alerts.RaiseAsync(
                AlertKeys.CostUnavailable,
                "Cost data is unavailable: labs are reaped by time only",
                "The month-to-date cost could not be read: " + reading.UnavailableReason + Environment.NewLine
                + "Expired labs are still deleted on time. The automatic 60% and 80% emergency checks cannot run until cost data is available "
                + "(a new subscription can take up to 48 hours).",
                cancellationToken);
            if (outcome.Raised)
            {
                raised.Add("Cost data is unavailable");
            }

            return new CostWatchResult(true, null, null, reading.UnavailableReason, null, raised);
        }

        var budget = GuardSettings.MonthlyBudgetNzd;
        var percent = budget == 0 ? 0m : spent / budget * 100m;
        EmergencyLevel? level =
            spent * 100m >= budget * GuardSettings.EmergencyCoreOffPercent ? EmergencyLevel.Core
            : spent * 100m >= budget * GuardSettings.EmergencyLabsOffPercent ? EmergencyLevel.Labs
            : null;

        _log.Info(Text.Inv($"{_reaperName}: month-to-date spend {CostGate.Nzd(spent)} is {percent:0.#}% of the {CostGate.Nzd(budget)} budget."));
        if (level is null)
        {
            return new CostWatchResult(true, spent, null, null, null, Array.Empty<string>());
        }

        var limit = level == EmergencyLevel.Core ? GuardSettings.EmergencyCoreOffPercent : GuardSettings.EmergencyLabsOffPercent;
        var trigger = Text.Inv(
            $"month-to-date spend {CostGate.Nzd(spent)} is {percent:0.#}% of the {CostGate.Nzd(budget)} monthly budget (the limit for this step is {limit}%)");
        var emergency = await _emergency.RunAsync(level.Value, trigger, cancellationToken);
        return new CostWatchResult(true, spent, level, null, emergency, emergency.AlertsRaised);
    }
}
