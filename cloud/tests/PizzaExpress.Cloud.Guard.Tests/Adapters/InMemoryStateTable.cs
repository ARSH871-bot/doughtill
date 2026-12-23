using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>An in-memory table with the same conditional (ETag) behaviour as Azure Table storage. Safe to race.</summary>
internal sealed class InMemoryStateTable : IStateTable
{
    private readonly object _gate = new();
    private readonly Dictionary<(string, string), StateRow> _rows = new();
    private int _version;

    public Exception? Failure { get; set; }

    public int WriteCount { get; private set; }

    public StateRow? Peek(string partition, string row)
    {
        lock (_gate)
        {
            return _rows.GetValueOrDefault((partition, row));
        }
    }

    public IReadOnlyList<(string Partition, string Row)> PeekAll(string partition)
    {
        lock (_gate)
        {
            return _rows.Keys.Where(k => k.Item1 == partition).Select(k => (k.Item1, k.Item2)).ToList();
        }
    }

    public void Plant(string partition, string row, params (string Key, string Value)[] values)
    {
        lock (_gate)
        {
            _rows[(partition, row)] = new StateRow(partition, row, values.ToDictionary(v => v.Key, v => v.Value), "etag-" + ++_version);
        }
    }

    public Task<StateRow?> GetAsync(string partition, string row, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        lock (_gate)
        {
            return Task.FromResult(_rows.GetValueOrDefault((partition, row)));
        }
    }

    public Task<string?> TryAddAsync(StateRow row, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        lock (_gate)
        {
            if (_rows.ContainsKey((row.Partition, row.Row)))
            {
                return Task.FromResult<string?>(null);
            }

            WriteCount++;
            var stored = row with { ETag = "etag-" + ++_version };
            _rows[(row.Partition, row.Row)] = stored;
            return Task.FromResult<string?>(stored.ETag);
        }
    }

    public Task<string?> TryReplaceAsync(StateRow row, string eTag, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        lock (_gate)
        {
            if (!_rows.TryGetValue((row.Partition, row.Row), out var current) || current.ETag != eTag)
            {
                return Task.FromResult<string?>(null);
            }

            WriteCount++;
            var stored = row with { ETag = "etag-" + ++_version };
            _rows[(row.Partition, row.Row)] = stored;
            return Task.FromResult<string?>(stored.ETag);
        }
    }

    public Task UpsertAsync(StateRow row, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        lock (_gate)
        {
            WriteCount++;
            _rows[(row.Partition, row.Row)] = row with { ETag = "etag-" + ++_version };
            return Task.CompletedTask;
        }
    }

    public Task<bool> TryDeleteAsync(string partition, string row, string eTag, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        lock (_gate)
        {
            if (_rows.TryGetValue((partition, row), out var current) && current.ETag == eTag)
            {
                _rows.Remove((partition, row));
                return Task.FromResult(true);
            }

            return Task.FromResult(false);
        }
    }

    private void ThrowIfFailing()
    {
        if (Failure is not null)
        {
            throw Failure;
        }
    }
}
