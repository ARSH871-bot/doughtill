using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>What one reaper pass did. Nothing in it is a secret: names, reasons (already redacted) and counts.</summary>
public sealed record ReaperRunResult(
    string Reaper,
    bool DryRun,
    bool Healthy,
    IReadOnlyList<string> Deleted,
    IReadOnlyList<string> WouldDelete,
    IReadOnlyList<(string Name, string Reason)> DeleteFailures,
    IReadOnlyList<(string Name, string Reason)> Reported,
    IReadOnlyList<string> Failures,
    IReadOnlyList<string> AlertsRaised,
    CostWatchResult? Cost)
{
    /// <summary>Emergency stop requests this run found pending and finished (or tried to).</summary>
    public IReadOnlyList<EmergencyResult> Emergencies { get; init; } = Array.Empty<EmergencyResult>();

    /// <summary>
    /// True when the run could not do its job (it did not record a healthy heartbeat) or raised a NEW alert. The GitHub command
    /// exits non-zero then, so GitHub emails the owner about the failed run; a problem already reported today does not fail again.
    /// </summary>
    public bool NeedsAttention => !Healthy || AlertsRaised.Count > 0;
}

/// <summary>
/// One reaper pass, used by Reaper A (the Functions timer) and Reaper B (<c>pe-lab reap --once</c>):
/// <list type="number">
/// <item>list the groups and delete the expired labs (<see cref="LabRules.Plan"/> decides; only provable, expired labs are deleted);</item>
/// <item>report look-alikes and failed deletes, each once per group per New Zealand day;</item>
/// <item>report the OTHER reaper when its heartbeat is stale or missing;</item>
/// <item>read the month's cost once an hour and run the emergency stop at 60% / 80% (ruling R-C6);</item>
/// <item>record its own heartbeat, but only when the pass really ran (a run that could not list the groups is NOT healthy).</item>
/// </list>
/// A failure in one step never stops the next, nothing but a cancellation is thrown, and everything printed is redacted.
/// A dry run changes nothing and sends nothing: it only says what it would do.
/// </summary>
public sealed class ReaperRunner
{
    private readonly string _reaperName;
    private readonly IResourceGroups _groups;
    private readonly IHeartbeats _heartbeats;
    private readonly AlertCenter _alerts;
    private readonly EmergencyStopper _emergency;
    private readonly CostWatch? _costWatch;
    private readonly TimeProvider _time;
    private readonly IGuardLog _log;

    public ReaperRunner(
        string reaperName, IResourceGroups groups, IHeartbeats heartbeats, AlertCenter alerts, EmergencyStopper emergency, CostWatch? costWatch,
        TimeProvider time, IGuardLog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reaperName);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(heartbeats);
        ArgumentNullException.ThrowIfNull(alerts);
        ArgumentNullException.ThrowIfNull(emergency);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        if (!GuardSettings.ExpectedReapers.Contains(reaperName, StringComparer.Ordinal))
        {
            throw new ArgumentException($"'{reaperName}' is not an expected reaper ({string.Join(", ", GuardSettings.ExpectedReapers)}).", nameof(reaperName));
        }

        _reaperName = reaperName;
        _groups = groups;
        _heartbeats = heartbeats;
        _alerts = alerts;
        _emergency = emergency;
        _costWatch = costWatch;
        _time = time;
        _log = log;
    }

    public async Task<ReaperRunResult> RunOnceAsync(bool dryRun = false, CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        var healthy = true;
        var deleted = new List<string>();
        var wouldDelete = new List<string>();
        var deleteFailures = new List<(string Name, string Reason)>();
        var reported = new List<(string Name, string Reason)>();
        var failures = new List<string>();
        var raised = new List<string>();
        CostWatchResult? cost = null;
        var emergencies = new List<EmergencyResult>();

        _log.Info($"{_reaperName} started{(dryRun ? " (DRY RUN: nothing will be changed or sent)" : string.Empty)}.");

        async Task AlertAsync(string key, string subject, string text)
        {
            if (dryRun)
            {
                _log.Info($"DRY RUN: would report: {subject}");
                return;
            }

            var outcome = await _alerts.RaiseAsync(key, subject, text, cancellationToken);
            if (outcome.Raised)
            {
                raised.Add(subject);
            }
        }

        // ---- 1. list, plan, delete
        IReadOnlyList<ResourceGroupInfo>? groups = null;
        try
        {
            groups = await _groups.ListAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            healthy = false;
            var why = "The resource groups could not be listed: " + LogRedaction.Describe(ex);
            failures.Add(why);
            _log.Error(why);
            await AlertAsync(AlertKeys.RunFailed(_reaperName, "list"), $"{_reaperName} could not list resource groups", why);
        }

        if (groups is not null)
        {
            var plan = LabRules.Plan(groups, now);

            foreach (var name in plan.Delete)
            {
                if (dryRun)
                {
                    wouldDelete.Add(name);
                    _log.Info($"DRY RUN: would delete expired lab {name}.");
                    continue;
                }

                var (isDeleted, reason, permission) = await DeleteAsync(name, cancellationToken);
                if (isDeleted)
                {
                    deleted.Add(name);
                    _log.Info($"Deleted expired lab {name} (verified gone).");
                }
                else
                {
                    deleteFailures.Add((name, reason));
                    failures.Add($"{name}: {reason}");
                    if (permission)
                    {
                        // A reaper that can list but is not allowed to delete protects nothing, so it must not look alive.
                        healthy = false;
                    }

                    _log.Error($"Could not delete expired lab {name}: {reason}");
                    await AlertAsync(
                        AlertKeys.DeleteFailed(name),
                        $"Lab delete failed: {name}",
                        $"The expired lab {name} could not be deleted by {_reaperName}: {reason}{Environment.NewLine}"
                        + "It will be tried again on every run; this message is sent once per day per lab.");
                }
            }

            foreach (var (name, why) in plan.Report)
            {
                reported.Add((name, why));
                _log.Warning($"Not deleted, reported: {name}: {why}");
                await AlertAsync(
                    AlertKeys.Malformed(name),
                    $"Resource group looks like a lab but fails a check: {name}",
                    $"{name}: {why}{Environment.NewLine}It is never deleted automatically. Look at it by hand (portal or `pe-lab status`).");
            }
        }

        // ---- 2. the other reaper's heartbeat
        try
        {
            var beats = await _heartbeats.ReadAllAsync(cancellationToken);
            foreach (var other in GuardSettings.ExpectedReapers.Where(r => !string.Equals(r, _reaperName, StringComparison.Ordinal)))
            {
                var last = beats.FirstOrDefault(b => string.Equals(b.Name, other, StringComparison.Ordinal))?.LastRunUtc;
                string? problem = null;
                if (last is null)
                {
                    problem = $"{other} has never reported in.";
                }
                else if (now - last.Value >= GuardSettings.HeartbeatStaleAfter)
                {
                    problem = $"{other} has not run for {Summary.Span(now - last.Value)} (limit {Summary.Span(GuardSettings.HeartbeatStaleAfter)}).";
                }

                if (problem is not null)
                {
                    _log.Warning(problem);
                    failures.Add(problem);
                    await AlertAsync(
                        AlertKeys.StaleHeartbeat(other),
                        $"{other} is not running",
                        problem + Environment.NewLine
                        + "Time-based deletion of expired labs depends on at least one reaper running. Check the Functions app (Reaper A) "
                        + "or the scheduled GitHub workflow (Reaper B; GitHub switches scheduled workflows off after 60 days of no repository activity).");
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var why = "The heartbeats could not be read: " + LogRedaction.Describe(ex);
            failures.Add(why);
            _log.Error(why);
            await AlertAsync(AlertKeys.RunFailed(_reaperName, "heartbeat-read"), $"{_reaperName} could not read the heartbeats", why);
        }

        // ---- 3. an emergency stop that was asked for and never finished (the HTTP stop died with its host)
        if (!dryRun && groups is not null)
        {
            try
            {
                var finished = await _emergency.RunPendingAsync(cancellationToken);
                emergencies.AddRange(finished);
                foreach (var result in finished)
                {
                    raised.AddRange(result.AlertsRaised);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var why = "The pending emergency stop requests could not be checked or finished: " + LogRedaction.Describe(ex);
                failures.Add(why);
                _log.Error(why);
                await AlertAsync(AlertKeys.RunPendingFailed(_reaperName), $"{_reaperName} could not finish a pending emergency stop", why);
            }
        }

        // ---- 4. the hourly cost check (after the time-based pass, and isolated: a cost problem can never block reaping or the heartbeat)
        if (_costWatch is not null && !dryRun && groups is not null)
        {
            try
            {
                cost = await _costWatch.RunIfDueAsync(cancellationToken);
                raised.AddRange(cost.AlertsRaised);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var why = "The hourly cost check failed: " + LogRedaction.Describe(ex);
                failures.Add(why);
                _log.Error(why);
                await AlertAsync(AlertKeys.RunFailed(_reaperName, "cost-check"), $"{_reaperName}: the hourly cost check failed", why);
            }
        }

        // ---- 5. the heartbeat: only a run that really did its job counts as healthy
        if (healthy && !dryRun)
        {
            try
            {
                await _heartbeats.RecordAsync(_reaperName, now, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                healthy = false;
                var why = "The heartbeat could not be recorded: " + LogRedaction.Describe(ex);
                failures.Add(why);
                _log.Error(why);
                await AlertAsync(
                    AlertKeys.RunFailed(_reaperName, "heartbeat-write"), $"{_reaperName} could not record its heartbeat", why);
            }
        }

        _log.Info(
            $"{_reaperName} finished: {deleted.Count} deleted, {deleteFailures.Count} delete failure(s), {reported.Count} reported, "
            + $"{(healthy ? "healthy" : "NOT healthy")}.");
        return new ReaperRunResult(_reaperName, dryRun, healthy, deleted, wouldDelete, deleteFailures, reported, failures, raised, cost)
        {
            Emergencies = emergencies,
        };
    }

    /// <summary>
    /// Deletes one group. <c>Permission</c> is true when the identity may not delete (the adapter's typed failure kind, or a credential /
    /// authorization exception that did not come through an adapter result): such a reaper protects nothing.
    /// </summary>
    private async Task<(bool Deleted, string Reason, bool Permission)> DeleteAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _groups.DeleteAsync(name, cancellationToken);
            return (result.Deleted, result.FailureReason ?? "the delete did not finish", result.FailureKind == DeleteFailureKind.Permission);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, LogRedaction.Describe(ex), FailureClassifier.IsPermission(ex));
        }
    }
}
