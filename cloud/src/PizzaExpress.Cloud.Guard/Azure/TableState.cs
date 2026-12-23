using System.Globalization;
using Azure;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>Reads and writes the guard's text-only table rows: dates are ISO-8601 round-trip text, parsed back strictly.</summary>
internal static class StateText
{
    public static string FromInstant(DateTimeOffset value) => value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    public static bool TryInstant(string? text, out DateTimeOffset value) =>
        DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);

    public static IReadOnlyDictionary<string, string> Values(string key, string value) =>
        new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value };
}

/// <summary>When each reaper last ran, kept in Azure Table storage in the guard storage account.</summary>
public sealed class Heartbeats : IHeartbeats
{
    internal const string Partition = "heartbeat";
    internal const string LastRunKey = "lastRunUtc";

    private readonly IStateTable _table;

    public Heartbeats(IStateTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
    }

    public Task RecordAsync(string reaperName, DateTimeOffset whenUtc, CancellationToken cancellationToken = default)
    {
        if (!GuardSettings.ExpectedReapers.Contains(reaperName, StringComparer.Ordinal))
        {
            throw new ArgumentException(
                $"'{reaperName}' is not an expected reaper ({string.Join(", ", GuardSettings.ExpectedReapers)}); "
                + "a misspelt name would be read back as 'never ran'.",
                nameof(reaperName));
        }

        return _table.UpsertAsync(
            new StateRow(Partition, reaperName, StateText.Values(LastRunKey, StateText.FromInstant(whenUtc))),
            cancellationToken);
    }

    public async Task<IReadOnlyList<ReaperHeartbeat>> ReadAllAsync(CancellationToken cancellationToken = default)
    {
        var all = new List<ReaperHeartbeat>(GuardSettings.ExpectedReapers.Count);
        foreach (var name in GuardSettings.ExpectedReapers)
        {
            var row = await _table.GetAsync(Partition, name, cancellationToken);
            DateTimeOffset? last = row is not null
                && row.Values.TryGetValue(LastRunKey, out var text)
                && StateText.TryInstant(text, out var parsed)
                    ? parsed
                    : null;
            all.Add(new ReaperHeartbeat(name, last));
        }

        return all;
    }
}

/// <summary>
/// Leases on Azure Table rows. Taking one is a conditional write (create the row, or replace an expired row only if nobody
/// changed it), so two callers racing cannot both win. A holder that dies simply lets the lease run out.
/// </summary>
public sealed class Leases : ILeases
{
    internal const string Partition = "lease";
    internal const string HolderKey = "holder";
    internal const string ExpiresKey = "expiresUtc";

    private static readonly TimeSpan LongestLease = TimeSpan.FromDays(1);

    private readonly IStateTable _table;
    private readonly TimeProvider _time;

    public Leases(IStateTable table, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
        _time = timeProvider ?? TimeProvider.System;
    }

    public async Task<ILease?> TryAcquireAsync(string name, TimeSpan duration, CancellationToken cancellationToken = default)
    {
        // Table row keys may not contain / \ # ? or control characters; keep lease names to a plain safe set.
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            throw new ArgumentException("A lease name is 1 to 100 letters, digits, dashes or underscores.", nameof(name));
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(duration, LongestLease);

        var now = _time.GetUtcNow();
        var expires = now + duration;
        var row = new StateRow(
            Partition,
            name,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [HolderKey] = Guid.NewGuid().ToString("N"),
                [ExpiresKey] = StateText.FromInstant(expires),
            });

        var existing = await _table.GetAsync(Partition, name, cancellationToken);
        string? eTag;
        if (existing is null)
        {
            eTag = await _table.TryAddAsync(row, cancellationToken);
        }
        else
        {
            // Held while the recorded expiry is still in the future. An unreadable expiry counts as expired: a damaged row must
            // never lock the emergency stop out forever.
            if (existing.Values.TryGetValue(ExpiresKey, out var text) && StateText.TryInstant(text, out var heldUntil) && heldUntil > now)
            {
                return null;
            }

            var current = existing.ETag ?? throw new InvalidOperationException("The state table returned a row without an ETag.");
            eTag = await _table.TryReplaceAsync(row, current, cancellationToken);
        }

        return eTag is null ? null : new Handle(_table, _time, name, row.Values[HolderKey], eTag, expires);
    }

    private sealed class Handle : ILease
    {
        private readonly IStateTable _table;
        private readonly TimeProvider _time;
        private readonly string _holder;
        private string _eTag;
        private int _released;

        public Handle(IStateTable table, TimeProvider time, string name, string holder, string eTag, DateTimeOffset expiresUtc)
        {
            _table = table;
            _time = time;
            _holder = holder;
            Name = name;
            _eTag = eTag;
            ExpiresUtc = expiresUtc;
        }

        public string Name { get; }

        public DateTimeOffset ExpiresUtc { get; private set; }

        public async Task<bool> RenewAsync(TimeSpan duration, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(duration, LongestLease);

            if (Volatile.Read(ref _released) != 0)
            {
                return false;
            }

            var expires = _time.GetUtcNow() + duration;
            var row = new StateRow(
                Partition,
                Name,
                new Dictionary<string, string>(StringComparer.Ordinal) { [HolderKey] = _holder, [ExpiresKey] = StateText.FromInstant(expires) });

            // Conditional on OUR ETag: if the lease expired and somebody else took it, this changes nothing and says so.
            var next = await _table.TryReplaceAsync(row, _eTag, cancellationToken);
            if (next is null)
            {
                return false;
            }

            _eTag = next;
            ExpiresUtc = expires;
            return true;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            try
            {
                // Conditional on OUR (latest) ETag: if the lease expired and somebody else took it, this deletes nothing.
                await _table.TryDeleteAsync(Partition, Name, _eTag, CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Best effort: an unreleased lease expires by itself, and a release problem must not hide the real result.
            }
        }
    }
}

/// <summary>The New Zealand date of the last daily summary sent, in the guard's table.</summary>
public sealed class SummaryLog : ISummaryLog
{
    internal const string Partition = "summary";
    internal const string RowKey = "last-sent";
    internal const string DateKey = "nzDate";
    private const string DateFormat = "yyyy-MM-dd";

    private readonly IStateTable _table;

    public SummaryLog(IStateTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
    }

    public async Task<DateOnly?> LastSentNzDateAsync(CancellationToken cancellationToken = default)
    {
        var row = await _table.GetAsync(Partition, RowKey, cancellationToken);
        return row is not null
            && row.Values.TryGetValue(DateKey, out var text)
            && DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : null;
    }

    public Task RecordSentAsync(DateOnly nzDate, CancellationToken cancellationToken = default) =>
        _table.UpsertAsync(
            new StateRow(Partition, RowKey, StateText.Values(DateKey, nzDate.ToString(DateFormat, CultureInfo.InvariantCulture))),
            cancellationToken);
}
