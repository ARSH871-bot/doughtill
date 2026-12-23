namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>One row of the guard's state table: all values are text (dates are ISO-8601, round-trip format).</summary>
public sealed record StateRow(string Partition, string Row, IReadOnlyDictionary<string, string> Values, string? ETag = null);

/// <summary>
/// The thin, SDK-bound layer under heartbeats, leases and the summary log: Azure Table storage in the guard storage
/// account. The "Try" methods are conditional (they use the row's ETag) so two callers racing cannot both win.
/// </summary>
public interface IStateTable
{
    /// <summary>The row, or <c>null</c> when it does not exist.</summary>
    Task<StateRow?> GetAsync(string partition, string row, CancellationToken cancellationToken);

    /// <summary>Creates the row; returns its new ETag, or <c>null</c> when a row with that key already exists.</summary>
    Task<string?> TryAddAsync(StateRow row, CancellationToken cancellationToken);

    /// <summary>Replaces the row only if its ETag is still <paramref name="eTag"/>; returns the new ETag, or <c>null</c> when it changed or is gone.</summary>
    Task<string?> TryReplaceAsync(StateRow row, string eTag, CancellationToken cancellationToken);

    /// <summary>Creates or replaces the row whatever is there.</summary>
    Task UpsertAsync(StateRow row, CancellationToken cancellationToken);

    /// <summary>Deletes the row only if its ETag is still <paramref name="eTag"/>; returns whether it was deleted.</summary>
    Task<bool> TryDeleteAsync(string partition, string row, string eTag, CancellationToken cancellationToken);
}

/// <summary>When each reaper last ran. Reaper names are the <see cref="GuardSettings.ExpectedReapers"/> constants.</summary>
public interface IHeartbeats
{
    /// <summary>Records that the reaper ran at <paramref name="whenUtc"/>. Throws <see cref="ArgumentException"/> for a name that is not an expected reaper (a typo would otherwise read as "never ran").</summary>
    Task RecordAsync(string reaperName, DateTimeOffset whenUtc, CancellationToken cancellationToken = default);

    /// <summary>One entry per expected reaper, in order; <c>LastRunUtc</c> is <c>null</c> for one that never reported. A failed read throws.</summary>
    Task<IReadOnlyList<ReaperHeartbeat>> ReadAllAsync(CancellationToken cancellationToken = default);
}

/// <summary>A held lease. Disposing releases it (best effort: an unreleased lease simply expires).</summary>
public interface ILease : IAsyncDisposable
{
    string Name { get; }

    /// <summary>When the lease runs out unless it is renewed (it moves forward with each successful <see cref="RenewAsync"/>).</summary>
    DateTimeOffset ExpiresUtc { get; }

    /// <summary>
    /// Pushes the expiry to now plus <paramref name="duration"/>, so a long job keeps its lease. Returns false when the lease is no longer
    /// ours (it expired and somebody else took it, or it was released); a storage failure throws, and the caller decides (the emergency
    /// stop carries on: the stop is idempotent and must not be abandoned because a lease could not be extended).
    /// </summary>
    Task<bool> RenewAsync(TimeSpan duration, CancellationToken cancellationToken = default);
}

/// <summary>Named, time-limited locks, so two callers (for example two emergency stops at once) do one run, not two.</summary>
public interface ILeases
{
    /// <summary>
    /// The lease, or <c>null</c> when another run holds an unexpired one (or won the race to take it): only then skip. A throw means
    /// the lease could not be taken (the table is missing or being deleted, no permission, throttling, an unexpected answer):
    /// still run the stop and report the error, because nothing is known to hold the lease and the stop is idempotent. If the
    /// lease row was written but its ETag could not be read back, the throw can leave a lease behind that blocks other runs until
    /// it expires; the run that got the throw is the one that must do the work.
    /// </summary>
    Task<ILease?> TryAcquireAsync(string name, TimeSpan duration, CancellationToken cancellationToken = default);
}

/// <summary>The New Zealand date of the last daily summary that was sent (what <see cref="Summary.IsDue"/> needs).</summary>
public interface ISummaryLog
{
    /// <summary>The recorded date, or <c>null</c> when none is recorded or the record is unreadable (so the summary is sent again, never silenced).</summary>
    Task<DateOnly?> LastSentNzDateAsync(CancellationToken cancellationToken = default);

    Task RecordSentAsync(DateOnly nzDate, CancellationToken cancellationToken = default);
}
