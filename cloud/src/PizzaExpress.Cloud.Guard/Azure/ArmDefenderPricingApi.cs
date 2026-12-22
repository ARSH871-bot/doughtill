using Azure.ResourceManager;
using Azure.ResourceManager.Resources;
using Azure.ResourceManager.SecurityCenter;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>Lists the subscription's Microsoft Defender for Cloud pricing rows. Not unit-tested (it needs Azure); see the live tests.</summary>
public sealed class ArmDefenderPricingApi : IDefenderPricingApi
{
    private readonly SubscriptionResource _subscription;

    public ArmDefenderPricingApi(ArmClient client, string subscriptionId)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionId);
        _subscription = client.GetSubscriptionResource(SubscriptionResource.CreateResourceIdentifier(subscriptionId));
    }

    public async Task<IReadOnlyList<DefenderPricing>> ListPricingsAsync(CancellationToken cancellationToken)
    {
        var all = new List<DefenderPricing>();
        await foreach (var pricing in _subscription.GetSecurityCenterPricings().GetAllAsync(cancellationToken))
        {
            all.Add(new DefenderPricing(pricing.Data.Name, pricing.Data.PricingTier?.ToString(), pricing.Data.SubPlan));
        }

        return all;
    }
}
