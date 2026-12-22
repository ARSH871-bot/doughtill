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
/// <item>Idempotent: a lease means two calls at once do one run; the other does nothing and sends nothing. A lease that cannot be
/// TAKEN (a throw) never blocks the stop; it runs anyway and says so.</item>
/// <item>Deletes every group that passes the lab IDENTITY (valid name, project and tier tags) whatever its <c>expires</c> says,
/// and never one that fails it. The delete adapter checks the identity again.</item>
/// <item>Never throws for a failure: it is returned in the result and reported once per group per New Zealand day.</item>
/// </list>
/// </summary>
public sealed class EmergencyStopper
{
    private readonly IResourceGroups _groups;
    private readonly ICoreApps _coreApps;
    private readonly ILeases _leases;
    private readonly AlertCenter _alerts;
    private readonly TimeProvider _time;
    private readonly IGuardLog _log;

    public EmergencyStopper(IResourceGroups groups, ICoreApps coreApps, ILeases leases, AlertCenter alerts, TimeProvider time, IGuardLog log)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(coreApps);
        ArgumentNullException.ThrowIfNull(leases);
        ArgumentNullException.ThrowIfNull(alerts);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _groups = groups;
        _coreApps = coreApps;
        _leases = leases;
        _alerts = alerts;
        _time = time;
        _log = log;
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
            lease = await _leases.TryAcquireAsync(GuardSettings.EmergencyLeaseName, GuardSettings.EmergencyLeaseDuration, cancellationToken);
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
            return await RunLockedAsync(level, levelName, trigger, leaseError, cancellationToken);
        }
    }

    private async Task<EmergencyResult> RunLockedAsync(
        EmergencyLevel level, string levelName, string trigger, string? leaseError, CancellationToken cancellationToken)
    {
        var deleted = new List<string>();
        var failed = new List<(string Name, string Reason)>();
        var errors = new List<string>();
        var raised = new List<string>();
        CoreAppsResult? core = null;

        _log.Warning($"Emergency {levelName} started: {LogRedaction.Redact(trigger)}");

        IReadOnlyList<ResourceGroupInfo>? groups = null;
        try
        {
            groups = await _groups.ListAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            errors.Add("The resource groups could not be listed, so no lab was deleted: " + LogRedaction.Describe(ex));
        }

        if (groups is not null)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in groups.Where(LabRules.HasLabIdentity))
            {
                if (!seen.Add(group.Name))
                {
                    continue;
                }

                var outcome = await DeleteAsync(group.Name, cancellationToken);
                if (outcome.Deleted)
                {
                    deleted.Add(group.Name);
                    _log.Warning($"Emergency {levelName}: deleted {group.Name}.");
                }
                else
                {
                    failed.Add((group.Name, outcome.Reason));
                    _log.Error($"Emergency {levelName}: could not delete {group.Name}: {outcome.Reason}");
                }
            }
        }

        if (level == EmergencyLevel.Core)
        {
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

        // ---- tell the owner: failures once per group per day, then one summary of what the run did
        foreach (var (name, reason) in failed)
        {
            var outcome = await _alerts.RaiseAsync(
                AlertKeys.DeleteFailed(name), $"Lab delete failed: {name}", $"Emergency {levelName} could not delete {name}: {reason}", cancellationToken);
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
                AlertKeys.EmergencyError(levelName), $"Emergency {levelName} had a problem", string.Join(Environment.NewLine, problems), cancellationToken);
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
                cancellationToken);
            if (outcome.Raised)
            {
                raised.Add($"EMERGENCY {levelName}");
            }

            // The "nothing to delete" notice of the same day would only be noise after this one.
            await _alerts.ConsumeAsync(AlertKeys.EmergencyToday(levelName), cancellationToken);
        }
        else if (failed.Count == 0 && problems.Count == 0)
        {
            var outcome = await _alerts.RaiseAsync(
                AlertKeys.EmergencyToday(levelName),
                $"Emergency {levelName} ran: nothing to delete",
                Report(levelName, trigger, deleted, failed, core),
                cancellationToken);
            if (outcome.Raised)
            {
                raised.Add($"Emergency {levelName} ran: nothing to delete");
            }
        }

        _log.Warning($"Emergency {levelName} finished: {deleted.Count} deleted, {failed.Count} failed.");
        return new EmergencyResult(level, false, deleted, failed, core, leaseError, errors, raised);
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
