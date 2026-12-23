using System.Text;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

public enum EmergencyLevel
{
    /// <summary>Delete every lab now.</summary>
    Labs,

    /// <summary>Delete every lab and also stop the core apps.</summary>
    Core,
}

/// <summary>What one emergency run did. <see cref="Skipped"/> means another run held the lease and this one did nothing.</summary>
public sealed record EmergencyResult(
    EmergencyLevel Level,
    bool Skipped,
    IReadOnlyList<string> Deleted,
    IReadOnlyList<(string Name, string Reason)> Failed,
    CoreAppsResult? Core,
    string? LeaseError,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> AlertsRaised)
{
    public bool HasProblems => Failed.Count > 0 || Errors.Count > 0 || LeaseError is not null || Core is { Failed.Count: > 0 };
}

/// <summary>
/// The budget backstop: delete every lab now (labs-off), and at the higher level also stop the core apps (core-off). It runs when
/// the budget alert reaches the function, when the owner calls it, and when a reaper's own hourly cost check crosses 60% or 80%.
/// <list type="bullet">
/// <item>Idempotent: a lease PER LEVEL means two calls for the same level at once do one run (the other does nothing and sends
/// nothing), while a core-off can never be swallowed by a labs-off that is already running. A lease that cannot be TAKEN (a throw)
/// never blocks the stop; it runs anyway and says so. A long stop renews its lease before each delete.</item>
/// <item>Deletes every group that passes the lab IDENTITY (valid name, project and tier tags) whatever its <c>expires</c> says,
/// and never one that fails it. The delete adapter checks the identity again.</item>
/// <item>Never throws for a failure: it is returned in the result and reported once per group per New Zealand day. A CANCELLED stop
/// (the host is shutting down) is told to the owner (what was and was not deleted) and then the cancellation propagates.</item>
/// <item>The HTTP caller writes the request down first (<see cref="IEmergencyRequests"/>) and the reaper finishes any request that is
/// still pending, so a stop that dies half way is completed on the next run.</item>
/// </list>
/// </summary>
public sealed class EmergencyStopper
{
    private readonly IResourceGroups _groups;
    private readonly ICoreApps _coreApps;
    private readonly ILeases _leases;
    private readonly IEmergencyRequests _requests;
    private readonly AlertCenter _alerts;
    private readonly TimeProvider _time;
    private readonly IGuardLog _log;

    public EmergencyStopper(
        IResourceGroups groups, ICoreApps coreApps, ILeases leases, IEmergencyRequests requests, AlertCenter alerts, TimeProvider time, IGuardLog log)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(coreApps);
        ArgumentNullException.ThrowIfNull(leases);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(alerts);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _groups = groups;
        _coreApps = coreApps;
        _leases = leases;
        _requests = requests;
        _alerts = alerts;
        _time = time;
        _log = log;
    }

    /// <summary>The lease for one level: <c>emergency-stop-labs-off</c> or <c>emergency-stop-core-off</c>.</summary>
    public static string LeaseNameFor(EmergencyLevel level) => GuardSettings.EmergencyLeaseName + "-" + LevelName(level);

    /// <summary>Writes the request down, so the reaper finishes it if the stop dies.</summary>
    public Task RequestAsync(EmergencyLevel level, CancellationToken cancellationToken = default) =>
        _requests.RequestAsync(level, _time.GetUtcNow(), cancellationToken);

    /// <summary>
    /// Runs a stop that was asked for (and written down with <see cref="RequestAsync"/>), then crosses the request off, but only when
    /// the run really finished its job (not skipped, nothing failed). Otherwise the request stays and the reaper retries it.
    /// </summary>
    public async Task<EmergencyResult> RunRequestedAsync(EmergencyLevel level, string trigger, CancellationToken cancellationToken = default)
    {
        var started = _time.GetUtcNow();
        var result = await RunAsync(level, trigger, cancellationToken);
        if (!result.Skipped && result.Failed.Count == 0 && result.Errors.Count == 0 && result.Core is not { Failed.Count: > 0 })
        {
            try
            {
                await _requests.CompleteAsync(level, started, CancellationToken.None);
                if (level == EmergencyLevel.Core)
                {
                    await _requests.CompleteAsync(EmergencyLevel.Labs, started, CancellationToken.None); // core-off includes labs-off
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.Warning("The finished emergency request could not be crossed off (it may run once more): " + LogRedaction.Describe(ex));
            }
        }

        return result;
    }

    /// <summary>Finishes every emergency request still pending (core-off first, which also covers labs-off). A reader that fails throws.</summary>
    public async Task<IReadOnlyList<EmergencyResult>> RunPendingAsync(CancellationToken cancellationToken = default)
    {
        var pending = await _requests.PendingAsync(_time.GetUtcNow(), cancellationToken);
        var results = new List<EmergencyResult>();
        var coreFinished = false;
        foreach (var request in pending.OrderByDescending(p => p.Level == EmergencyLevel.Core))
        {
            if (request.Level == EmergencyLevel.Labs && coreFinished)
            {
                continue;
            }

            var trigger = "an emergency stop requested at " + LabRules.FormatExpires(request.RequestedUtc) + " (UTC) was not finished; the reaper is finishing it";
            var result = await RunRequestedAsync(request.Level, trigger, cancellationToken);
            results.Add(result);
            if (request.Level == EmergencyLevel.Core && !result.Skipped && !result.HasProblems)
            {
                coreFinished = true;
            }
        }

        return results;
    }

    /// <param name="level">Labs only, or labs and core apps.</param>
    /// <param name="trigger">Why it runs, in words for the email (for example the month's spend); never request content.</param>
    public async Task<EmergencyResult> RunAsync(EmergencyLevel level, string trigger, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trigger);
        var levelName = LevelName(level);

        ILease? lease = null;
        string? leaseError = null;
        try
        {
            lease = await _leases.TryAcquireAsync(LeaseNameFor(level), GuardSettings.EmergencyLeaseDuration, cancellationToken);
            if (lease is null)
            {
                _log.Info($"Emergency {levelName}: another run holds the lease; this call does nothing.");
                return new EmergencyResult(level, true, Array.Empty<string>(), Array.Empty<(string, string)>(), null, null, Array.Empty<string>(), Array.Empty<string>());
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Nothing is known to hold the lease and the stop is idempotent: run it anyway, and say the lease failed.
            leaseError = LogRedaction.Describe(ex);
            _log.Error($"Emergency {levelName}: the lease could not be taken, running the stop anyway: {leaseError}");
        }

        await using (lease)
        {
            return await RunLockedAsync(level, levelName, trigger, lease, leaseError, cancellationToken);
        }
    }

    private async Task<EmergencyResult> RunLockedAsync(
        EmergencyLevel level, string levelName, string trigger, ILease? lease, string? leaseError, CancellationToken cancellationToken)
    {
        var deleted = new List<string>();
        var failed = new List<(string Name, string Reason)>();
        var errors = new List<string>();
        var raised = new List<string>();
        var targets = new List<string>();
        var listed = false;
        CoreAppsResult? core = null;

        _log.Warning($"Emergency {levelName} started: {LogRedaction.Redact(trigger)}");

        try
        {
            IReadOnlyList<ResourceGroupInfo>? groups = null;
            try
            {
                groups = await _groups.ListAsync(cancellationToken);
                listed = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add("The resource groups could not be listed, so no lab was deleted: " + LogRedaction.Describe(ex));
            }

            if (groups is not null)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                targets.AddRange(groups.Where(LabRules.HasLabIdentity).Select(g => g.Name).Where(seen.Add));

                foreach (var name in targets)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await RenewAsync(lease, levelName, cancellationToken);

                    var outcome = await DeleteAsync(name, cancellationToken);
                    if (outcome.Deleted)
                    {
                        deleted.Add(name);
                        _log.Warning($"Emergency {levelName}: deleted {name}.");
                    }
                    else
                    {
                        failed.Add((name, outcome.Reason));
                        _log.Error($"Emergency {levelName}: could not delete {name}: {outcome.Reason}");
                    }
                }
            }

            if (level == EmergencyLevel.Core)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await RenewAsync(lease, levelName, cancellationToken);
                try
                {
                    core = await _coreApps.StopAsync(cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    core = new CoreAppsResult(Array.Empty<string>(), new[] { "all" }, "Stopping the core apps failed: " + LogRedaction.Describe(ex));
                    errors.Add(core.Note);
                }

                foreach (var line in core.Failed)
                {
                    _log.Error($"Emergency {levelName}: could not stop core app '{line}'.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The host is shutting down (or the caller gave up). Say what was and was not done, then let the cancellation through:
            // the request stays written down and the next reaper run finishes the job.
            await TellInterruptedAsync(levelName, deleted, failed, targets, listed);
            throw;
        }

        // ---- tell the owner: failures once per group per day, then one summary of what the run did.
        // The emails use a token of their own: a shutdown that interrupts the stop must not also cancel the message about it.
        using var alertWindow = new CancellationTokenSource(GuardSettings.EmergencyAlertWindow);
        var alertToken = alertWindow.Token;
        foreach (var (name, reason) in failed)
        {
            var outcome = await _alerts.RaiseAsync(
                AlertKeys.DeleteFailed(name), $"Lab delete failed: {name}", $"Emergency {levelName} could not delete {name}: {reason}", alertToken);
            if (outcome.Raised)
            {
                raised.Add($"Lab delete failed: {name}");
            }
        }

        var problems = new List<string>(errors);
        if (leaseError is not null)
        {
            problems.Add("The emergency lease could not be taken (the stop ran anyway): " + leaseError);
        }

        if (core is { Failed.Count: > 0 } && errors.Count == 0)
        {
            problems.Add("Core apps that could not be stopped: " + string.Join(", ", core.Failed));
        }

        if (problems.Count > 0)
        {
            var outcome = await _alerts.RaiseAsync(
                AlertKeys.EmergencyError(levelName), $"Emergency {levelName} had a problem", string.Join(Environment.NewLine, problems), alertToken);
            if (outcome.Raised)
            {
                raised.Add($"Emergency {levelName} had a problem");
            }
        }

        var acted = deleted.Count > 0 || core is { Stopped.Count: > 0 };
        if (acted)
        {
            var what = string.Join(",", deleted.Concat(core?.Stopped ?? Array.Empty<string>()).Select(n => n.ToLowerInvariant()).Order(StringComparer.Ordinal));
            var outcome = await _alerts.RaiseAsync(
                AlertKeys.EmergencyActed(levelName, what),
                $"EMERGENCY {levelName}: {deleted.Count} lab(s) deleted" + (core is { Stopped.Count: > 0 } ? $", {core.Stopped.Count} core app(s) stopped" : string.Empty),
                Report(levelName, trigger, deleted, failed, core),
                alertToken);
            if (outcome.Raised)
            {
                raised.Add($"EMERGENCY {levelName}");
            }

            // The "nothing to delete" notice of the same day would only be noise after this one.
            await _alerts.ConsumeAsync(AlertKeys.EmergencyToday(levelName), alertToken);
        }
        else if (failed.Count == 0 && problems.Count == 0)
        {
            var outcome = await _alerts.RaiseAsync(
                AlertKeys.EmergencyToday(levelName),
                $"Emergency {levelName} ran: nothing to delete",
                Report(levelName, trigger, deleted, failed, core),
                alertToken);
            if (outcome.Raised)
            {
                raised.Add($"Emergency {levelName} ran: nothing to delete");
            }
        }

        _log.Warning($"Emergency {levelName} finished: {deleted.Count} deleted, {failed.Count} failed.");
        return new EmergencyResult(level, false, deleted, failed, core, leaseError, errors, raised);
    }

    /// <summary>Extends the lease before the next delete. A lease that was lost or cannot be renewed is logged and the stop carries on (it is idempotent).</summary>
    private async Task RenewAsync(ILease? lease, string levelName, CancellationToken cancellationToken)
    {
        if (lease is null)
        {
            return;
        }

        try
        {
            if (!await lease.RenewAsync(GuardSettings.EmergencyLeaseDuration, cancellationToken))
            {
                _log.Warning($"Emergency {levelName}: the lease could not be renewed (it is no longer ours); carrying on, the stop is idempotent.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.Warning($"Emergency {levelName}: the lease could not be renewed ({LogRedaction.Describe(ex)}); carrying on.");
        }
    }

    private async Task TellInterruptedAsync(
        string levelName, List<string> deleted, List<(string Name, string Reason)> failed, List<string> targets, bool listed)
    {
        var attempted = new HashSet<string>(deleted.Concat(failed.Select(f => f.Name)), StringComparer.OrdinalIgnoreCase);
        var notAttempted = targets.Where(t => !attempted.Contains(t)).ToList();

        var text = new StringBuilder();
        text.AppendLine(Text.Inv($"Emergency {levelName} was interrupted (the host was shutting down or the call was cancelled) before it finished."));
        var deletedNames = deleted.Count > 0 ? " (" + string.Join(", ", deleted) + ")" : string.Empty;
        text.AppendLine(Text.Inv($"Labs deleted before it stopped: {deleted.Count}{deletedNames}"));
        if (!listed)
        {
            text.AppendLine("The list of resource groups had not been read yet, so no lab was deleted.");
        }
        else
        {
            var notNames = notAttempted.Count > 0 ? " (" + string.Join(", ", notAttempted) + ")" : string.Empty;
            text.AppendLine(Text.Inv($"Labs NOT deleted (not reached): {notAttempted.Count}{notNames}"));
        }

        text.AppendLine("The request is still written down: the next reaper run (within 15 minutes) finishes the stop.");

        try
        {
            using var alertWindow = new CancellationTokenSource(GuardSettings.EmergencyAlertWindow);
            await _alerts.RaiseAsync(AlertKeys.EmergencyInterrupted(levelName), $"Emergency {levelName} was interrupted", text.ToString().TrimEnd(), alertWindow.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.Error("The 'emergency interrupted' alert could not be raised: " + LogRedaction.Describe(ex));
        }
    }

    private async Task<(bool Deleted, string Reason)> DeleteAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _groups.DeleteAsync(name, cancellationToken);
            return (result.Deleted, result.FailureReason ?? "the delete did not finish");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, LogRedaction.Describe(ex));
        }
    }

    private string Report(
        string levelName, string trigger, IReadOnlyList<string> deleted, IReadOnlyList<(string Name, string Reason)> failed, CoreAppsResult? core)
    {
        var text = new StringBuilder();
        text.AppendLine(Text.Inv($"Emergency {levelName} ran at {LabRules.FormatExpires(_time.GetUtcNow())} (UTC)."));
        text.AppendLine(Text.Inv($"Why: {trigger}."));
        text.AppendLine();
        text.AppendLine(Text.Inv($"Labs deleted: {deleted.Count}"));
        foreach (var name in deleted)
        {
            text.AppendLine("  - " + name);
        }

        if (failed.Count > 0)
        {
            text.AppendLine(Text.Inv($"Labs that could NOT be deleted: {failed.Count}"));
            foreach (var (name, reason) in failed)
            {
                text.AppendLine(Text.Inv($"  - {name}: {reason}"));
            }
        }

        if (core is not null)
        {
            var names = core.Stopped.Count > 0 ? " (" + string.Join(", ", core.Stopped) + ")" : string.Empty;
            text.AppendLine(Text.Inv($"Core apps stopped: {core.Stopped.Count}{names}"));
            text.AppendLine(core.Note);
        }

        return text.ToString().TrimEnd();
    }

    private static string LevelName(EmergencyLevel level) => level == EmergencyLevel.Core ? "core-off" : "labs-off";
}
