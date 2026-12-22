using System.Globalization;
using Azure;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Finds the Microsoft Defender for Cloud plans that cost money. A plan counts as paid unless Azure says it is on the Free
/// tier, so an unknown or missing tier is flagged rather than assumed free; a check that could not be made is unavailable,
/// never "none".
/// </summary>
public sealed class DefenderPlans : IDefenderPlans
{
    private const string FreeTier = "Free";

    private readonly IDefenderPricingApi _api;

    public DefenderPlans(IDefenderPricingApi api)
    {
        ArgumentNullException.ThrowIfNull(api);
        _api = api;
    }

    public async Task<Reading<IReadOnlyList<string>>> PaidPlansOnAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DefenderPricing> pricings;
        try
        {
            pricings = await _api.ListPricingsAsync(cancellationToken);
        }
        catch (RequestFailedException ex)
        {
            return Reading<IReadOnlyList<string>>.Unavailable(
                $"Could not read the Defender for Cloud plans (HTTP {ex.Status.ToString(CultureInfo.InvariantCulture)}): {ex.Message}");
        }

        if (pricings.Count == 0)
        {
            return Reading<IReadOnlyList<string>>.Unavailable(
                "Azure returned no Defender for Cloud plans at all (provider not registered, or no access), so 'none are on' cannot be claimed.");
        }

        IReadOnlyList<string> paid = pricings
            .Where(p => !string.Equals(p.PricingTier, FreeTier, StringComparison.OrdinalIgnoreCase))
            .Select(Label)
            .OrderBy(label => label, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Reading<IReadOnlyList<string>>.Of(paid);
    }

    private static string Label(DefenderPricing plan)
    {
        var name = string.IsNullOrWhiteSpace(plan.SubPlan) ? plan.Name : $"{plan.Name} ({plan.SubPlan})";
        return string.IsNullOrWhiteSpace(plan.PricingTier)
            ? name + " (tier unknown)"
            : string.Equals(plan.PricingTier, "Standard", StringComparison.OrdinalIgnoreCase) ? name : $"{name} (tier {plan.PricingTier})";
    }
}
