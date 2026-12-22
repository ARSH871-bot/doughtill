using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>Lets a problem be reported once per New Zealand day instead of every 15 minutes.</summary>
public interface IAlertGate
{
    /// <summary>True for the first caller today (New Zealand date) with this key, false for everyone after. When it cannot tell, it says true.</summary>
    Task<bool> ClaimAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>
/// A claim is a table row created with a conditional "create only if absent" write, so two runs racing for the same alert
/// cannot both win. The row key is the New Zealand date plus a hash of the key (a group name or a message may hold characters a
/// table key forbids). When the table cannot be read or written the answer is "yes, send": a repeated email is far better than a
/// silent safety net.
/// </summary>
public sealed class AlertGate : IAlertGate
{
    internal const string Partition = "alert";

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
        var day = Summary.NzDateOf(now).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..40].ToLowerInvariant();
        var row = new StateRow(
            Partition,
            day + "-" + hash,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["claimedUtc"] = StateText.FromInstant(now) });

        try
        {
            return await _table.TryAddAsync(row, cancellationToken) is not null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
    }
}
