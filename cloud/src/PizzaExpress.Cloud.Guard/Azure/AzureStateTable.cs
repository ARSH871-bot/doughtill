using Azure;
using Azure.Data.Tables;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// The guard's state table in Azure Table storage. The table itself is created by the infrastructure template, not here,
/// and the identity needs the "Storage Table Data Contributor" role on the guard storage account (assigned in Task 4).
/// Not unit-tested (it needs Azure); the rules on top of it are tested against an in-memory copy of its behaviour.
/// </summary>
public sealed class AzureStateTable : IStateTable
{
    private readonly TableClient _table;

    public AzureStateTable(TableClient table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
    }

    public async Task<StateRow?> GetAsync(string partition, string row, CancellationToken cancellationToken)
    {
        var found = await _table.GetEntityIfExistsAsync<TableEntity>(partition, row, cancellationToken: cancellationToken);
        return found.HasValue ? ToRow(found.Value!) : null;
    }

    public async Task<string?> TryAddAsync(StateRow row, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _table.AddEntityAsync(ToEntity(row), cancellationToken);
            return response.Headers.ETag?.ToString();
        }
        catch (RequestFailedException ex) when (ex.Status == 409)
        {
            return null; // the row already exists
        }
    }

    public async Task<string?> TryReplaceAsync(StateRow row, string eTag, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _table.UpdateEntityAsync(ToEntity(row), new ETag(eTag), TableUpdateMode.Replace, cancellationToken);
            return response.Headers.ETag?.ToString();
        }
        catch (RequestFailedException ex) when (ex.Status is 412 or 404)
        {
            return null; // somebody changed or removed it first
        }
    }

    public async Task UpsertAsync(StateRow row, CancellationToken cancellationToken) =>
        await _table.UpsertEntityAsync(ToEntity(row), TableUpdateMode.Replace, cancellationToken);

    public async Task<bool> TryDeleteAsync(string partition, string row, string eTag, CancellationToken cancellationToken)
    {
        try
        {
            await _table.DeleteEntityAsync(partition, row, new ETag(eTag), cancellationToken);
            return true;
        }
        catch (RequestFailedException ex) when (ex.Status is 412 or 404)
        {
            return false;
        }
    }

    private static TableEntity ToEntity(StateRow row)
    {
        var entity = new TableEntity(row.Partition, row.Row);
        foreach (var value in row.Values)
        {
            entity[value.Key] = value.Value;
        }

        return entity;
    }

    private static StateRow ToRow(TableEntity entity)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in entity)
        {
            if (property.Value is string text && property.Key is not ("PartitionKey" or "RowKey"))
            {
                values[property.Key] = text;
            }
        }

        return new StateRow(entity.PartitionKey, entity.RowKey, values, entity.ETag.ToString());
    }
}
