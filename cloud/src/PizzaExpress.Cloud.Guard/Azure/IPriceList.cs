namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>Azure's public Retail Prices list in NZD (free, no sign-in). A price that cannot be found is <c>null</c>, never a guess.</summary>
public interface IPriceList
{
    /// <summary>
    /// The Consumption price of one meter, found by service, SKU and meter name. The given region is tried first and then
    /// <c>Global</c> (some meters, such as Load Balancer rules and Private Link endpoints, are only listed there).
    /// The price is a ceiling: the highest price across all tiers of the meter, so it is exact for a single-tier meter and
    /// for volume discounts and over-estimates only where a free grant comes first (0, then paid), and a lab is never priced
    /// below its real cost. Returns <c>null</c> when nothing matches, when the match is ambiguous (more than one meter in the
    /// region, for example the Linux and the Windows row of a VM size) or when the list does not price it in NZD, so the cost
    /// gate refuses. To make a lookup unique pass <paramref name="excludeProductNameContaining"/> (for example "Windows" keeps
    /// only the Linux row) or use <see cref="PriceByMeterIdAsync"/>.
    /// </summary>
    Task<PriceLine?> PriceAsync(
        string serviceName, string armSkuName, string meterName, string region, string? excludeProductNameContaining = null,
        CancellationToken cancellationToken = default);

    /// <summary>The same ceiling price, found by Azure's meter id (the most exact way; use it when the id is known).</summary>
    Task<PriceLine?> PriceByMeterIdAsync(string meterId, string region, CancellationToken cancellationToken = default);
}
