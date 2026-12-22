using Azure;
using Azure.Core;
using Azure.ResourceManager;
using Azure.ResourceManager.Resources;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// The Azure Resource Manager calls under <see cref="ResourceGroupService"/>: one call each, no decisions. Not unit-tested
/// (it needs Azure); it is exercised by the opt-in live tests.
/// </summary>
public sealed class ArmResourceGroupApi : IResourceGroupApi
{
    private readonly ArmClient _client;
    private readonly string _subscriptionId;
    private readonly SubscriptionResource _subscription;

    public ArmResourceGroupApi(ArmClient client, string subscriptionId)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionId);
        _client = client;
        _subscriptionId = subscriptionId;
        _subscription = client.GetSubscriptionResource(SubscriptionResource.CreateResourceIdentifier(subscriptionId));
    }

    public async Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken)
    {
        var all = new List<ResourceGroupInfo>();
        await foreach (var group in _subscription.GetResourceGroups().GetAllAsync(cancellationToken: cancellationToken))
        {
            all.Add(ToInfo(group.Data));
        }

        return all;
    }

    public async Task<ResourceGroupInfo?> GetAsync(string name, CancellationToken cancellationToken)
    {
        var group = await _subscription.GetResourceGroups().GetIfExistsAsync(name, cancellationToken);
        return group.HasValue ? ToInfo(group.Value!.Data) : null;
    }

    public async Task BeginDeleteAsync(string name, CancellationToken cancellationToken)
    {
        var group = _client.GetResourceGroupResource(ResourceGroupResource.CreateResourceIdentifier(_subscriptionId, name));
        await group.DeleteAsync(WaitUntil.Started, cancellationToken: cancellationToken);
    }

    public async Task<ResourceGroupInfo> CreateOrUpdateAsync(
        string name, string location, IReadOnlyDictionary<string, string> tags, CancellationToken cancellationToken)
    {
        var data = new ResourceGroupData(new AzureLocation(location));
        foreach (var tag in tags)
        {
            data.Tags[tag.Key] = tag.Value;
        }

        var operation = await _subscription.GetResourceGroups().CreateOrUpdateAsync(WaitUntil.Completed, name, data, cancellationToken);
        return ToInfo(operation.Value.Data);
    }

    private static ResourceGroupInfo ToInfo(ResourceGroupData data) =>
        new(
            data.Name,
            new Dictionary<string, string>(data.Tags ?? new Dictionary<string, string>(), StringComparer.Ordinal),
            data.ResourceGroupProvisioningState);
}
