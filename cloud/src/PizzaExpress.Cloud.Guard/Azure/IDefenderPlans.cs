namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>One Microsoft Defender for Cloud plan as Azure reports it: its name, its tier (Free or Standard) and any sub plan.</summary>
public sealed record DefenderPricing(string Name, string? PricingTier, string? SubPlan);

public interface IDefenderPlans
{
    /// <summary>
    /// The Defender for Cloud plans that are not on the Free tier (named like <c>VirtualMachines (P2)</c>), which cost money.
    /// An empty list means "checked: none are on". When the check could not be made it is unavailable, never an empty list.
    /// </summary>
    Task<Reading<IReadOnlyList<string>>> PaidPlansOnAsync(CancellationToken cancellationToken = default);
}

/// <summary>The thin, SDK-bound layer under <see cref="IDefenderPlans"/>: lists the subscription's Defender pricing rows.</summary>
public interface IDefenderPricingApi
{
    Task<IReadOnlyList<DefenderPricing>> ListPricingsAsync(CancellationToken cancellationToken);
}
