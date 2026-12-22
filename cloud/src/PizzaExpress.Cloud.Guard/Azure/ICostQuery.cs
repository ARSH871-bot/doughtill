namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// What this month has cost so far, in the billing currency (NZD), from Azure Cost Management. Cost data lags by hours
/// (a new subscription can have none for up to 48 hours, and some offers have none at all), so every answer is a
/// <see cref="Reading{T}"/>: a real number or an explicit "unavailable" with the reason. Never 0 by default.
/// </summary>
public interface ICostQuery
{
    /// <summary>Month-to-date actual cost of the whole subscription.</summary>
    Task<Reading<decimal>> MonthToDateNzdAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Month-to-date cost of lab groups (names starting <c>rg-pe-lab</c>, any letter case, so a look-alike is counted
    /// rather than missed), including labs already deleted this month.
    /// </summary>
    Task<Reading<decimal>> LabSpendThisMonthNzdAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Month-to-date cost of everything that is not this project's: resource groups without the project tag (and not named
    /// like a lab), plus cost that sits in no resource group. Largest first.
    /// </summary>
    Task<Reading<IReadOnlyList<ForeignGroup>>> NonProjectGroupCostsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Month-to-date cost of every resource group by name (letter case ignored; cost that sits in no group is under
    /// <c>(not in any resource group)</c>). For <c>pe-lab status</c> and the daily summary ("cost so far" of a lab); data lags by hours.
    /// </summary>
    Task<Reading<IReadOnlyDictionary<string, decimal>>> GroupCostsThisMonthNzdAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The month's most expensive items, largest first (at most <paramref name="count"/>, each named <c>service / meter</c>), so an
    /// unexpected meter shows in the daily summary within a day (ruling R-C10). Items that cost nothing are left out.
    /// </summary>
    Task<Reading<IReadOnlyList<CostItem>>> TopCostItemsAsync(int count, CancellationToken cancellationToken = default);
}

/// <summary>A small table as Cost Management returns it: column names, and rows whose numbers are decimals and text is string.</summary>
public sealed record CostTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, bool HasMorePages);

/// <summary>
/// The thin, SDK-bound layer under <see cref="ICostQuery"/>: runs one month-to-date actual-cost query for the subscription.
/// Errors surface as <see cref="global::Azure.RequestFailedException"/>.
/// </summary>
public interface ICostQueryApi
{
    /// <summary>One row with the total, or one row per resource group (columns include the group name).</summary>
    Task<CostTable> QueryMonthToDateAsync(bool groupByResourceGroup, CancellationToken cancellationToken);

    /// <summary>One row per service and meter (columns include the service name and the meter name).</summary>
    Task<CostTable> QueryMonthToDateByMeterAsync(CancellationToken cancellationToken);
}
