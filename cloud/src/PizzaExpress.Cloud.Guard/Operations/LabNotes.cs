using System.Globalization;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>A short note kept about a lab (today only: that it was started with <c>--manual</c> and its cost never estimated, ruling R-C16).</summary>
public interface ILabNotes
{
    /// <summary>Records that the lab was started without a cost estimate, so the daily summary and <c>pe-lab status</c> can say so.</summary>
    Task RecordUnestimatedAsync(string group, DateTimeOffset createdUtc, TimeSpan length, CancellationToken cancellationToken = default);

    Task<bool> IsUnestimatedAsync(string group, CancellationToken cancellationToken = default);

    /// <summary>Forgets the note (the lab was deleted, or the name is being used again with an estimate).</summary>
    Task ClearAsync(string group, CancellationToken cancellationToken = default);
}

/// <summary>Lab notes in the guard's state table (partition <c>labnote</c>, one row per lab group name).</summary>
public sealed class LabNotes : ILabNotes
{
    internal const string Partition = "labnote";
    internal const string KindKey = "kind";
    internal const string Unestimated = "unestimated";

    private readonly IStateTable _table;

    public LabNotes(IStateTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
    }

    public Task RecordUnestimatedAsync(string group, DateTimeOffset createdUtc, TimeSpan length, CancellationToken cancellationToken = default)
    {
        var row = new StateRow(
            Partition,
            Key(group),
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [KindKey] = Unestimated,
                ["createdUtc"] = StateText.FromInstant(createdUtc),
                ["hours"] = length.TotalHours.ToString("0.##", CultureInfo.InvariantCulture),
            });
        return _table.UpsertAsync(row, cancellationToken);
    }

    public async Task<bool> IsUnestimatedAsync(string group, CancellationToken cancellationToken = default)
    {
        var row = await _table.GetAsync(Partition, Key(group), cancellationToken);
        return row is not null && row.Values.TryGetValue(KindKey, out var kind) && string.Equals(kind, Unestimated, StringComparison.Ordinal);
    }

    public async Task ClearAsync(string group, CancellationToken cancellationToken = default)
    {
        var key = Key(group);
        var row = await _table.GetAsync(Partition, key, cancellationToken);
        if (row?.ETag is { } eTag)
        {
            await _table.TryDeleteAsync(Partition, key, eTag, cancellationToken);
        }
    }

    /// <summary>Lab group names are lower-case letters, digits and dashes (<see cref="LabRules.IsValidLabName"/>), which are always safe table keys.</summary>
    private static string Key(string group) =>
        LabRules.IsValidLabName(group)
            ? group
            : throw new ArgumentException($"'{group}' is not a valid lab group name.", nameof(group));
}
