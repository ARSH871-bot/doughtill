using Azure;
using Azure.Data.Tables;
using Azure.Data.Tables.Models;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// The guard's state table in Azure Table storage. The table itself is created by the infrastructure template, not here,
/// and the identity needs the "Storage Table Data Contributor" role on the guard storage account (assigned in Task 4).
/// Only a few exact answers mean "somebody else got there first" (decided by status AND Table service error code, see the
/// filters below); every other outcome, including a missing or deleting table, an unlabelled 404/409, and a successful write
/// that comes back without an ETag, is an error and is thrown, never turned into "held by someone else": the emergency stop
/// must not be silently skipped. Tested with a substituted TableClient.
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
            return RequireETag(response, "create");
        }
        catch (RequestFailedException ex) when (RowAlreadyExists(ex))
        {
            return null; // another run created the lease row first
        }
    }

    public async Task<string?> TryReplaceAsync(StateRow row, string eTag, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _table.UpdateEntityAsync(ToEntity(row), new ETag(eTag), TableUpdateMode.Replace, cancellationToken);
            return RequireETag(response, "replace");
        }
        catch (RequestFailedException ex) when (ETagNoLongerMatches(ex) || RowDeletedUnderUs(ex))
        {
            return null; // somebody changed or released the row between our read and our write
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
        catch (RequestFailedException ex) when (ETagNoLongerMatches(ex) || RowDeletedUnderUs(ex) || RowNotFoundOnRelease(ex))
        {
            return false;
        }
    }

    /// <summary>
    /// Create lost the race: 409 with code EntityAlreadyExists, the one answer that says the lease row exists. Other 409s
    /// (TableBeingDeleted, TableAlreadyExists, no code) say nothing about another run holding the lease.
    /// </summary>
    private static bool RowAlreadyExists(RequestFailedException ex) =>
        ex.Status == 409 && IsCode(ex, TableErrorCode.EntityAlreadyExists);

    /// <summary>
    /// A conditional replace or delete failed its precondition: 412 is by definition "the ETag no longer matches" (the Table
    /// service labels it UpdateConditionNotSatisfied), whatever the code says.
    /// </summary>
    private static bool ETagNoLongerMatches(RequestFailedException ex) => ex.Status == 412;

    /// <summary>
    /// We read the row a moment ago and it is gone now: 404 with code EntityNotFound, and a concurrent release or clean-up is the
    /// only explanation. TableNotFound, the general ResourceNotFound and an unlabelled 404 are NOT accepted here, because they
    /// can mean the whole table is missing, and that must reach the caller as an error.
    /// </summary>
    private static bool RowDeletedUnderUs(RequestFailedException ex) =>
        ex.Status == 404 && IsCode(ex, TableErrorCode.EntityNotFound);

    /// <summary>
    /// Releasing a lease whose row is already gone: 404 ResourceNotFound is the Table service's usual answer for a missing
    /// ROW on delete, and the release has nothing left to do. Accepting it only on release is safe because a "false" from a
    /// release never decides whether work runs (an acquire does, and it does not accept this code); a missing table
    /// (TableNotFound) still throws.
    /// </summary>
    private static bool RowNotFoundOnRelease(RequestFailedException ex) =>
        ex.Status == 404 && IsCode(ex, TableErrorCode.ResourceNotFound);

    private static bool IsCode(RequestFailedException ex, TableErrorCode code) =>
        string.Equals(ex.ErrorCode, code.ToString(), StringComparison.Ordinal);


    /// <summary>A write that succeeded but gave no ETag cannot be told apart from a lost race, so it must not look like one.</summary>
    private static string RequireETag(Response response, string action) =>
        response.Headers.ETag?.ToString() is { Length: > 0 } eTag
            ? eTag
            : throw new InvalidOperationException(
                $"Table storage accepted the {action} but returned no ETag, so the lease cannot be tracked. "
                + "This is an error, not 'held by someone else'; the caller must still run and report it.");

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
