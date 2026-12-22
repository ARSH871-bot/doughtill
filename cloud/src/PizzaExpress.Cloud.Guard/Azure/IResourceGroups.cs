namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>The outcome of a resource group delete: it is verified gone, or it failed with a reason a human can read.</summary>
public sealed record DeleteResult
{
    private DeleteResult(bool deleted, string? failureReason)
    {
        Deleted = deleted;
        FailureReason = failureReason;
    }

    /// <summary>True only when the group was seen to be gone (or was already gone) after the delete.</summary>
    public bool Deleted { get; }

    /// <summary>Why the delete did not finish (redacted: no GUIDs, addresses or resource ids); <c>null</c> when <see cref="Deleted"/>.</summary>
    public string? FailureReason { get; }

    public static DeleteResult Success { get; } = new(true, null);

    public static DeleteResult Failed(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new DeleteResult(false, LogRedaction.Redact(reason));
    }

    public override string ToString() => Deleted ? "Deleted" : "Failed: " + FailureReason;
}

/// <summary>The resource groups of the project's subscription, as the guardrails use them.</summary>
public interface IResourceGroups
{
    /// <summary>Every resource group in the subscription (all pages). A failed or partial listing throws; it never returns less.</summary>
    Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a lab resource group and then polls until Azure says it is gone. Throttling and transient errors are retried
    /// 3 times with backoff; a group already being deleted is not deleted again, only watched. Refuses (returns
    /// <see cref="DeleteResult.Failed"/>) any group that does not pass the lab identity checks. A failure is returned
    /// with its reason, never swallowed.
    /// </summary>
    Task<DeleteResult> DeleteAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the lab group with exactly the three tags (project, tier=lab, expires). Throws
    /// <see cref="ArgumentException"/> for a name that fails <see cref="LabRules.IsValidLabName"/>,
    /// <see cref="ArgumentOutOfRangeException"/> for an expiry that is not in the future or is further ahead than a lab
    /// may last, and <see cref="InvalidOperationException"/> when a group with that name already exists (its tags are
    /// never overwritten).
    /// </summary>
    Task<ResourceGroupInfo> CreateLabAsync(string name, DateTimeOffset expiresUtc, CancellationToken cancellationToken = default);
}

/// <summary>
/// The thin, SDK-bound layer under <see cref="IResourceGroups"/>: one Azure call per method and no decisions.
/// All the rules (retry, verify, refuse) live in <see cref="ResourceGroupService"/>, which is tested against a fake of this.
/// Azure errors surface as <see cref="global::Azure.RequestFailedException"/>.
/// </summary>
public interface IResourceGroupApi
{
    Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The group, or <c>null</c> when Azure says it does not exist.</summary>
    Task<ResourceGroupInfo?> GetAsync(string name, CancellationToken cancellationToken);

    /// <summary>Asks Azure to delete the group and returns once the request is accepted (not when the group is gone).</summary>
    Task BeginDeleteAsync(string name, CancellationToken cancellationToken);

    Task<ResourceGroupInfo> CreateOrUpdateAsync(
        string name, string location, IReadOnlyDictionary<string, string> tags, CancellationToken cancellationToken);
}
