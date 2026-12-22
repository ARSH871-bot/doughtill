namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>Azure's public Retail Prices list in NZD (free, no sign-in). A price that cannot be found is <c>null</c>, never a guess.</summary>
public interface IPriceList
{
    /// <summary>
    /// The Consumption price of one meter, found by service, SKU and meter name. The given region is tried first and then
    /// <c>Global</c> (some meters, such as Load Balancer rules and Private Link endpoints, are only listed there). Returns
    /// <c>null</c> when nothing matches, when the match is ambiguous (more than one meter in the region) or when the list does
    /// not price it in NZD, so the cost gate fails closed. For a tiered meter the first tier (<c>tierMinimumUnits</c> 0) is
    /// returned; note that a first tier can be a free grant, so a very large usage can cost more than the estimate.
    /// </summary>
    Task<PriceLine?> PriceAsync(
        string serviceName, string armSkuName, string meterName, string region, CancellationToken cancellationToken = default);

    /// <summary>The same, found by Azure's meter id (the most exact way; use it when the id is known).</summary>
    Task<PriceLine?> PriceByMeterIdAsync(string meterId, string region, CancellationToken cancellationToken = default);
}
