using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>Lets a problem be reported once per New Zealand day instead of every 15 minutes.</summary>
public interface IAlertGate
{
    /// <summary>
    /// True when this caller may send the alert: it is the first today (the claim is written PENDING), or the existing claim is PENDING
    /// and older than <see cref="GuardSettings.AlertClaimWindow"/> (the run that took it was killed, so it is taken over). False when a
    /// claim is DELIVERED (once per New Zealand day) or still fresh. When it cannot tell, it says true.
    /// </summary>
    Task<bool> ClaimAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Marks today's claim for the key as DELIVERED (a channel reached the owner): from now on it blocks repeats for the rest of the New Zealand day. Never throws for a storage problem.</summary>
    Task ConfirmAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Gives today's claim for the key back (nothing was delivered, so the next run must try again). Never throws for a storage problem.</summary>
    Task ReleaseAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>
/// A claim is a table row, written with a conditional "create only if absent" write, so two runs racing for the same alert cannot both
/// win. It is TWO-PHASE: <c>pending</c> (with a time) when a run takes it, <c>delivered</c> once a channel reached the owner. A run that
/// is killed between the two (a Flex scale-in, a crash) leaves a pending claim; once it is older than the window the next run takes it
/// over (a conditional replace on the ETag, so only one run does) and sends, so a hard kill can never silence an alert for the day.
/// The row key is the New Zealand date plus a hash of the key (a group name or a message may hold characters a table key forbids).
/// When the table cannot be read or written the answer is "yes, send": a repeated email is far better than a silent safety net.
/// A row with no state (written by the earlier one-phase version) counts as delivered.
/// </summary>
public sealed class AlertGate : IAlertGate
{
    internal const string Partition = "alert";
    internal const string StateKey = "state";
    internal const string ClaimedKey = "claimedUtc";
    internal const string Pending = "pending";
    internal const string Delivered = "delivered";

    private readonly IStateTable _table;
    private readonly TimeProvider _time;

    public AlertGate(IStateTable table, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
        _time = timeProvider ?? TimeProvider.System;
    }

    public async Task<bool> ClaimAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var now = _time.GetUtcNow();
        var rowKey = RowKey(key, now);
        var pending = new StateRow(Partition, rowKey, Values(Pending, now));

        try
        {
            if (await _table.TryAddAsync(pending, cancellationToken) is not null)
            {
                return true;
            }

            var existing = await _table.GetAsync(Partition, rowKey, cancellationToken);
            if (existing is null)
            {
                // Released between our two calls: one more try to take it.
                return await _table.TryAddAsync(pending, cancellationToken) is not null;
            }

            if (!IsStalePending(existing, now) || existing.ETag is not { } eTag)
            {
                return false; // delivered, or somebody is sending it right now
            }

            // The run that took it never confirmed: take it over, but only if nobody else did first (the ETag decides).
            return await _table.TryReplaceAsync(pending, eTag, cancellationToken) is not null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
    }

    public async Task ConfirmAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        try
        {
            var now = _time.GetUtcNow();
            var rowKey = RowKey(key, now);
            var existing = await _table.GetAsync(Partition, rowKey, cancellationToken);
            if (existing?.ETag is { } eTag)
            {
                await _table.TryReplaceAsync(new StateRow(Partition, rowKey, Values(Delivered, now)), eTag, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Best effort: a claim left pending is only free again after the window, which at worst sends the alert once more.
        }
    }

    public async Task ReleaseAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        try
        {
            var rowKey = RowKey(key, _time.GetUtcNow());
            var row = await _table.GetAsync(Partition, rowKey, cancellationToken);
            if (row?.ETag is { } eTag)
            {
                await _table.TryDeleteAsync(Partition, rowKey, eTag, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Best effort: a claim that cannot be released only means the problem is reported again tomorrow instead of next run.
        }
    }

    /// <summary>A pending claim is stale once it is a full window old, or when its stamp is unreadable (a damaged claim must never silence an alert).</summary>
    private static bool IsStalePending(StateRow row, DateTimeOffset now)
    {
        if (!row.Values.TryGetValue(StateKey, out var state))
        {
            return false; // a claim from the earlier one-phase version: counts as delivered
        }

        if (!string.Equals(state, Pending, StringComparison.Ordinal))
        {
            return false;
        }

        return !row.Values.TryGetValue(ClaimedKey, out var text) || !StateText.TryInstant(text, out var claimed) || now - claimed >= GuardSettings.AlertClaimWindow || claimed > now;
    }

    private static Dictionary<string, string> Values(string state, DateTimeOffset now) =>
        new(StringComparer.Ordinal) { [StateKey] = state, [ClaimedKey] = StateText.FromInstant(now) };

    /// <summary>The New Zealand date plus a hash of the key (a group name or a message may hold characters a table key forbids).</summary>
    private static string RowKey(string key, DateTimeOffset now)
    {
        var day = Summary.NzDateOf(now).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..40].ToLowerInvariant();
        return day + "-" + hash;
    }
}
