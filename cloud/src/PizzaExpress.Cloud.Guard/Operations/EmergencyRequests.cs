using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>An emergency stop that was asked for and has not been seen to finish.</summary>
public sealed record PendingEmergency(EmergencyLevel Level, DateTimeOffset RequestedUtc);

/// <summary>
/// Emergency stop requests written down before the stop starts, and crossed off when it has finished. The HTTP call returns at once and
/// the stop runs in the background; if the host dies half way, the request is still here, and the next reaper run finishes the job.
/// </summary>
public interface IEmergencyRequests
{
    /// <summary>Writes the request down (a newer request for the same level replaces the older one).</summary>
    Task RequestAsync(EmergencyLevel level, DateTimeOffset requestedUtc, CancellationToken cancellationToken = default);

    /// <summary>The requests not yet finished. A request older than a day is dropped (and removed): a stop that cannot finish in a day is for the owner, not for retrying forever.</summary>
    Task<IReadOnlyList<PendingEmergency>> PendingAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Crosses off the request for the level when it was made no later than <paramref name="coveredUpToUtc"/> (the time the finished run STARTED, so a request that came in during the run is kept).</summary>
    Task CompleteAsync(EmergencyLevel level, DateTimeOffset coveredUpToUtc, CancellationToken cancellationToken = default);
}

public sealed class EmergencyRequests : IEmergencyRequests
{
    internal const string Partition = "emergency-request";
    internal const string RequestedKey = "requestedUtc";

    /// <summary>How long a request is retried by the reaper before it is given up on.</summary>
    internal static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    private readonly IStateTable _table;

    public EmergencyRequests(IStateTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
    }

    public Task RequestAsync(EmergencyLevel level, DateTimeOffset requestedUtc, CancellationToken cancellationToken = default) =>
        _table.UpsertAsync(new StateRow(Partition, RowKey(level), StateText.Values(RequestedKey, StateText.FromInstant(requestedUtc))), cancellationToken);

    public async Task<IReadOnlyList<PendingEmergency>> PendingAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default)
    {
        var pending = new List<PendingEmergency>();
        foreach (var level in new[] { EmergencyLevel.Core, EmergencyLevel.Labs })
        {
            var row = await _table.GetAsync(Partition, RowKey(level), cancellationToken);
            if (row is null)
            {
                continue;
            }

            // An unreadable time still counts as a request (never silently lost); it is treated as made just now.
            var requested = row.Values.TryGetValue(RequestedKey, out var text) && StateText.TryInstant(text, out var parsed) ? parsed : nowUtc;
            if (nowUtc - requested >= MaxAge)
            {
                if (row.ETag is { } eTag)
                {
                    await _table.TryDeleteAsync(Partition, RowKey(level), eTag, cancellationToken);
                }

                continue;
            }

            pending.Add(new PendingEmergency(level, requested));
        }

        return pending;
    }

    public async Task CompleteAsync(EmergencyLevel level, DateTimeOffset coveredUpToUtc, CancellationToken cancellationToken = default)
    {
        var row = await _table.GetAsync(Partition, RowKey(level), cancellationToken);
        if (row?.ETag is not { } eTag)
        {
            return;
        }

        var requested = row.Values.TryGetValue(RequestedKey, out var text) && StateText.TryInstant(text, out var parsed) ? parsed : DateTimeOffset.MinValue;
        if (requested <= coveredUpToUtc)
        {
            // Conditional on the ETag we read: a request that arrives between the read and the delete is not lost.
            await _table.TryDeleteAsync(Partition, RowKey(level), eTag, cancellationToken);
        }
    }

    private static string RowKey(EmergencyLevel level) => level == EmergencyLevel.Core ? "core-off" : "labs-off";
}
