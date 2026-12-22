using Azure;
using Azure.Core;
using Azure.ResourceManager;
using Azure.ResourceManager.Resources;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Counts the subscription's alert rules (metric alerts, log-search alerts and activity-log alerts), because each one costs a little a
/// month and the daily summary shows the number. Not unit-tested (it needs Azure); Task 7 proves it live. An answer it cannot give
/// is unavailable, never a count of zero.
/// </summary>
public sealed class ArmAlertRuleCounter : IAlertRuleCounter
{
    private static readonly string[] RuleTypes =
    {
        "Microsoft.Insights/metricAlerts",
        "Microsoft.Insights/scheduledQueryRules",
        "Microsoft.Insights/activityLogAlerts",
    };

    private readonly SubscriptionResource _subscription;

    public ArmAlertRuleCounter(ArmClient client, string subscriptionId)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionId);
        _subscription = client.GetSubscriptionResource(SubscriptionResource.CreateResourceIdentifier(subscriptionId));
    }

    public async Task<Reading<int>> CountAsync(CancellationToken cancellationToken = default)
    {
        var total = 0;
        try
        {
            foreach (var type in RuleTypes)
            {
                await foreach (var _ in _subscription.GetGenericResourcesAsync($"resourceType eq '{type}'", cancellationToken: cancellationToken))
                {
                    total++;
                }
            }
        }
        catch (RequestFailedException ex)
        {
            return Reading<int>.Unavailable($"The alert rules could not be listed (HTTP {ex.Status}): {ex.Message}");
        }

        return Reading<int>.Of(total);
    }
}
