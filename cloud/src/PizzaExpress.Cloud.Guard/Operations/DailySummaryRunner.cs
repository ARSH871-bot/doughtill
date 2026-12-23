using System.Globalization;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

public enum SummaryOutcome
{
    /// <summary>It is not 20:00 New Zealand time yet, or today's summary has already been sent.</summary>
    NotDue,

    Sent,

    /// <summary>It was due but no channel delivered it; it is tried again on the next run.</summary>
    NotSent,
}

public sealed record SummaryRunResult(SummaryOutcome Outcome, string? Text, NotifyResult? Delivery);

/// <summary>
/// The 8 pm New Zealand daily summary. The timer fires every 15 minutes and this decides (cheaply, from one table read) whether the
/// day's summary is due; it then gathers every figure, builds the text and sends it. Each source is read on its own: one that fails
/// shows up in the summary as "unavailable / not checked" with a redacted reason, never as 0 or "none", and never stops the summary.
/// </summary>
public sealed class DailySummaryRunner
{
    private const int TopCostItemCount = 5;

    private readonly IResourceGroups _groups;
    private readonly ICostQuery _costs;
    private readonly IDefenderPlans _defender;
    private readonly IAlertRuleCounter _alertRules;
    private readonly IHeartbeats _heartbeats;
    private readonly ISummaryLog _summaryLog;
    private readonly INotifier _notifier;
    private readonly TimeProvider _time;
    private readonly IGuardLog _log;
    private readonly ILabNotes? _labNotes;

    public DailySummaryRunner(
        IResourceGroups groups, ICostQuery costs, IDefenderPlans defender, IAlertRuleCounter alertRules, IHeartbeats heartbeats,
        ISummaryLog summaryLog, INotifier notifier, TimeProvider time, IGuardLog log, ILabNotes? labNotes = null)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(costs);
        ArgumentNullException.ThrowIfNull(defender);
        ArgumentNullException.ThrowIfNull(alertRules);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(summaryLog);
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _groups = groups;
        _costs = costs;
        _defender = defender;
        _alertRules = alertRules;
        _heartbeats = heartbeats;
        _summaryLog = summaryLog;
        _notifier = notifier;
        _time = time;
        _log = log;
        _labNotes = labNotes;
    }

    /// <summary>A straight-line guess of the month's cost: the month-to-date spread over the whole month (at least one day is assumed to have passed).</summary>
    public static decimal Forecast(decimal monthToDateNzd, DateTimeOffset nowUtc)
    {
        var utc = nowUtc.ToUniversalTime();
        var monthStart = new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var elapsedDays = Math.Max(1d, (utc - monthStart).TotalDays);
        var daysInMonth = DateTime.DaysInMonth(utc.Year, utc.Month);
        return monthToDateNzd * daysInMonth / (decimal)elapsedDays;
    }

    public async Task<SummaryRunResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();

        DateOnly? lastSent = null;
        var logReadable = true;
        try
        {
            lastSent = await _summaryLog.LastSentNzDateAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logReadable = false;
            _log.Error("The record of the last summary could not be read: " + LogRedaction.Describe(ex));
        }

        // When the record cannot be read the summary is sent in the first 15 minutes of 20:00 only: never silent, never every run.
        var due = logReadable ? Summary.IsDue(now, lastSent) : Summary.IsDue(now, null) && Summary.IsInFirstWindow(now);
        if (!due)
        {
            return new SummaryRunResult(SummaryOutcome.NotDue, null, null);
        }

        var input = await GatherAsync(now, lastSent, cancellationToken);
        var text = Summary.Build(input);
        var nzDate = Summary.NzDateOf(now);
        var subject = (text.Contains("ATTENTION", StringComparison.Ordinal) ? "ATTENTION: " : string.Empty)
            + "Pizza Express Cloud daily summary " + nzDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        NotifyResult delivery;
        try
        {
            delivery = await _notifier.SendAsync(subject, text, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            delivery = new NotifyResult(false, null, new[] { "The notifier failed: " + LogRedaction.Describe(ex) });
        }

        if (!delivery.Sent)
        {
            _log.Error($"The daily summary was NOT delivered by any channel ({delivery}); it will be tried again on the next run.");
            return new SummaryRunResult(SummaryOutcome.NotSent, text, delivery);
        }

        _log.Info($"The daily summary for {nzDate:yyyy-MM-dd} was sent ({delivery}).");
        try
        {
            await _summaryLog.RecordSentAsync(nzDate, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.Error("The summary was sent but could not be recorded as sent (it may be sent again): " + LogRedaction.Describe(ex));
        }

        return new SummaryRunResult(SummaryOutcome.Sent, text, delivery);
    }

    private async Task<SummaryInput> GatherAsync(DateTimeOffset now, DateOnly? lastSent, CancellationToken cancellationToken)
    {
        var notes = new List<string>();

        // ---- resource groups: running labs and look-alikes (an unreadable list is "unknown", never "no labs")
        var running = new List<(string Name, DateTimeOffset Expires)>();
        var malformed = new List<(string Name, string Reason)>();
        var (groups, groupsUnavailable) = await ReadAsync(() => _groups.ListAsync(cancellationToken), "The resource group list");
        if (groups is not null)
        {
            foreach (var group in groups)
            {
                var verdict = LabRules.Classify(group, now, out _);
                if (verdict is LabVerdict.LabActive or LabVerdict.LabExpired
                    && group.Tags.TryGetValue(GuardSettings.ExpiresTagKey, out var tag) && LabRules.TryReadExpires(tag, out var expires))
                {
                    running.Add((group.Name, expires));
                }
            }

            malformed.AddRange(LabRules.Plan(groups, now).Report);
        }

        // ---- cost
        var monthToDate = await ReadingAsync(() => _costs.MonthToDateNzdAsync(cancellationToken), "Reading the month's cost");
        var groupCosts = await ReadingAsync(() => _costs.GroupCostsThisMonthNzdAsync(cancellationToken), "Reading the cost of each resource group");
        var top = await ReadingAsync(() => _costs.TopCostItemsAsync(TopCostItemCount, cancellationToken), "Reading the biggest cost items");
        var foreign = await ReadingAsync(() => _costs.NonProjectGroupCostsAsync(cancellationToken), "Reading the cost of other resource groups");
        var defender = await ReadingAsync(() => _defender.PaidPlansOnAsync(cancellationToken), "Checking Defender for Cloud");
        var rules = await ReadingAsync(() => _alertRules.CountAsync(cancellationToken), "Counting the alert rules");

        IReadOnlyDictionary<string, decimal>? costByGroup = groupCosts.TryGet(out var gc)
            ? new Dictionary<string, decimal>(gc, StringComparer.OrdinalIgnoreCase)
            : null;
        var labs = new List<RunningLab>();
        foreach (var lab in running.OrderBy(l => l.Expires))
        {
            labs.Add(
                new RunningLab(lab.Name, lab.Expires, costByGroup is not null && costByGroup.TryGetValue(lab.Name, out var c) ? c : null)
                {
                    Unestimated = await IsUnestimatedAsync(lab.Name, notes, cancellationToken),
                });
        }

        // ---- heartbeats
        var (beats, beatsUnavailable) = await ReadAsync(() => _heartbeats.ReadAllAsync(cancellationToken), "The reaper heartbeats");

        var spent = monthToDate.TryGet(out var mtd) ? mtd : 0m;
        return new SummaryInput(
            NowUtc: now,
            RunningLabs: labs,
            MonthToDateNzd: spent,
            ForecastNzd: monthToDate.IsAvailable ? Forecast(spent, now) : 0m,
            Heartbeats: beats ?? Array.Empty<ReaperHeartbeat>(),
            PaidDefenderPlans: defender.TryGet(out var plans) ? plans : Array.Empty<string>(),
            AlertRuleCount: rules.TryGet(out var count) ? count : 0,
            MalformedGroups: malformed,
            ForeignGroups: foreign.TryGet(out var others) ? others : Array.Empty<ForeignGroup>(),
            LastSentNzDate: lastSent)
        {
            CostUnavailableReason = monthToDate.IsAvailable ? null : monthToDate.UnavailableReason,
            DefenderUnavailableReason = defender.IsAvailable ? null : defender.UnavailableReason,
            AlertRulesUnavailableReason = rules.IsAvailable ? null : rules.UnavailableReason,
            TopCostItems = top.TryGet(out var items) ? items : null,
            TopCostItemsUnavailableReason = top.IsAvailable ? null : top.UnavailableReason,
            ForeignGroupsUnavailableReason = foreign.IsAvailable ? null : foreign.UnavailableReason,
            RunningLabsUnknownReason = groupsUnavailable,
            HeartbeatsUnavailableReason = beatsUnavailable,
            Notes = notes,
        };
    }

    /// <summary>Whether the lab was started with <c>--manual</c>. A note store that cannot be read is a line in the summary, not a guess.</summary>
    private async Task<bool> IsUnestimatedAsync(string group, List<string> notes, CancellationToken cancellationToken)
    {
        if (_labNotes is null)
        {
            return false;
        }

        try
        {
            return await _labNotes.IsUnestimatedAsync(group, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var note = "The notes about labs started without an estimate could not be read: " + LogRedaction.Describe(ex);
            if (!notes.Contains(note))
            {
                notes.Add(note);
                _log.Error(note);
            }

            return false;
        }
    }

    /// <summary>Runs one read; a failure becomes an "unavailable" reason (redacted) and a log line, never an exception.</summary>
    private async Task<(T? Value, string? UnavailableReason)> ReadAsync<T>(Func<Task<T>> read, string what)
        where T : class
    {
        try
        {
            return (await read(), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var reason = $"{what} could not be read: {LogRedaction.Describe(ex)}";
            _log.Error(reason);
            return (null, reason);
        }
    }

    /// <summary>Runs one <see cref="Reading{T}"/> read; an exception becomes an unavailable reading with a redacted reason.</summary>
    private async Task<Reading<T>> ReadingAsync<T>(Func<Task<Reading<T>>> read, string what)
    {
        try
        {
            return await read();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var reason = $"{what} failed: {LogRedaction.Describe(ex)}";
            _log.Error(reason);
            return Reading<T>.Unavailable(reason);
        }
    }
}
