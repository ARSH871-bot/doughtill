using System.Globalization;
using Azure;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Month-to-date cost from Azure Cost Management, interpreted strictly: the numbers must be in NZD, complete (one page) and
/// non-negative, and "no data yet" is reported as unavailable, never as 0. Lab spend is found by resource group name
/// (<c>rg-pe-lab...</c>, any letter case) rather than by resource tags, because a resource does not carry its group's tags
/// unless a policy copies them; a name is always there, and counting a look-alike group as lab spend only errs on the safe side.
/// </summary>
public sealed class CostQuery : ICostQuery
{
    internal const string NoGroupName = "(not in any resource group)";

    private static readonly string[] CostColumns = { "Cost", "PreTaxCost" };
    private static readonly string[] GroupColumns = { "ResourceGroupName", "ResourceGroup" };
    private static readonly string[] ServiceColumns = { "ServiceName", "MeterCategory" };
    private static readonly string[] MeterColumns = { "Meter", "MeterName", "MeterSubCategory" };

    private readonly ICostQueryApi _api;
    private readonly IResourceGroups _groups;

    public CostQuery(ICostQueryApi api, IResourceGroups groups)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(groups);
        _api = api;
        _groups = groups;
    }

    public async Task<Reading<decimal>> MonthToDateNzdAsync(CancellationToken cancellationToken = default)
    {
        var rows = await ReadRowsAsync(groupByResourceGroup: false, cancellationToken);
        return rows.TryGet(out var costs) ? NonNegativeTotal(costs.Select(c => c.Cost)) : Reading<decimal>.Unavailable(rows.UnavailableReason!);
    }

    public async Task<Reading<decimal>> LabSpendThisMonthNzdAsync(CancellationToken cancellationToken = default)
    {
        var rows = await ReadRowsAsync(groupByResourceGroup: true, cancellationToken);
        return rows.TryGet(out var costs)
            ? NonNegativeTotal(costs.Where(c => IsLabNamed(c.Group)).Select(c => c.Cost))
            : Reading<decimal>.Unavailable(rows.UnavailableReason!);
    }

    public async Task<Reading<IReadOnlyList<ForeignGroup>>> NonProjectGroupCostsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await ReadRowsAsync(groupByResourceGroup: true, cancellationToken);
        if (!rows.TryGet(out var costs))
        {
            return Reading<IReadOnlyList<ForeignGroup>>.Unavailable(rows.UnavailableReason!);
        }

        IReadOnlyList<ResourceGroupInfo> existing;
        try
        {
            existing = await _groups.ListAsync(cancellationToken);
        }
        catch (RequestFailedException ex)
        {
            return Reading<IReadOnlyList<ForeignGroup>>.Unavailable(
                "Could not list the resource groups to tell the project's apart from others: " + Describe("Azure", ex));
        }

        // A group is the project's when it carries the project tag (in any letter case, so a look-alike is not blamed on
        // somebody else) or is named like a lab (a lab deleted earlier this month still has cost rows).
        var projectNames = new HashSet<string>(
            existing.Where(LabRules.IsLookAlike).Select(g => g.Name),
            StringComparer.OrdinalIgnoreCase);

        var foreign = new Dictionary<string, (string Name, decimal Cost)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (group, cost) in costs)
        {
            var name = string.IsNullOrWhiteSpace(group) ? NoGroupName : group.Trim();
            if (name != NoGroupName && (IsLabNamed(name) || projectNames.Contains(name)))
            {
                continue;
            }

            foreign[name] = foreign.TryGetValue(name, out var seen) ? (seen.Name, seen.Cost + cost) : (name, cost);
        }

        IReadOnlyList<ForeignGroup> result = foreign.Values
            .OrderByDescending(v => v.Cost)
            .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Select(v => new ForeignGroup(v.Name, v.Cost))
            .ToList();
        return Reading<IReadOnlyList<ForeignGroup>>.Of(result);
    }

    public async Task<Reading<IReadOnlyDictionary<string, decimal>>> GroupCostsThisMonthNzdAsync(CancellationToken cancellationToken = default)
    {
        var rows = await ReadRowsAsync(groupByResourceGroup: true, cancellationToken);
        if (!rows.TryGet(out var costs))
        {
            return Reading<IReadOnlyDictionary<string, decimal>>.Unavailable(rows.UnavailableReason!);
        }

        var byName = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var (group, cost) in costs)
        {
            var name = string.IsNullOrWhiteSpace(group) ? NoGroupName : group.Trim();
            byName[name] = byName.GetValueOrDefault(name) + cost;
        }

        return Reading<IReadOnlyDictionary<string, decimal>>.Of(byName);
    }

    public async Task<Reading<IReadOnlyList<CostItem>>> TopCostItemsAsync(int count, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        CostTable table;
        try
        {
            table = await _api.QueryMonthToDateByMeterAsync(cancellationToken);
        }
        catch (RequestFailedException ex)
        {
            return Reading<IReadOnlyList<CostItem>>.Unavailable(Describe("Cost Management", ex));
        }

        var meter = IndexOf(table.Columns, MeterColumns);
        if (meter < 0)
        {
            return Reading<IReadOnlyList<CostItem>>.Unavailable("The cost data has no meter column.");
        }

        var service = IndexOf(table.Columns, ServiceColumns);
        var parsed = ParseRows(table, new[] { service, meter }, missingLabelReason: null);
        if (!parsed.TryGet(out var rows))
        {
            return Reading<IReadOnlyList<CostItem>>.Unavailable(parsed.UnavailableReason!);
        }

        var byName = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var (labels, cost) in rows)
        {
            var name = string.Join(" / ", labels.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!.Trim()));
            name = name.Length == 0 ? "(unnamed meter)" : name;
            byName[name] = byName.GetValueOrDefault(name) + cost;
        }

        IReadOnlyList<CostItem> top = byName
            .Where(p => p.Value > 0)
            .OrderByDescending(p => p.Value)
            .ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
            .Take(count)
            .Select(p => new CostItem(p.Key, p.Value))
            .ToList();
        return Reading<IReadOnlyList<CostItem>>.Of(top);
    }

    private static bool IsLabNamed(string? name) =>
        !string.IsNullOrWhiteSpace(name) && LabRules.IsLookAlike(new ResourceGroupInfo(name, new Dictionary<string, string>(), null));

    private static Reading<decimal> NonNegativeTotal(IEnumerable<decimal> amounts)
    {
        var total = amounts.Sum();
        return total < 0
            ? Reading<decimal>.Unavailable("Cost Management returned a negative total, which cannot be trusted as a spend figure.")
            : Reading<decimal>.Of(total);
    }

    private async Task<Reading<List<(string? Group, decimal Cost)>>> ReadRowsAsync(bool groupByResourceGroup, CancellationToken cancellationToken)
    {
        CostTable table;
        try
        {
            table = await _api.QueryMonthToDateAsync(groupByResourceGroup, cancellationToken);
        }
        catch (RequestFailedException ex)
        {
            return Reading<List<(string?, decimal)>>.Unavailable(Describe("Cost Management", ex));
        }

        var group = IndexOf(table.Columns, GroupColumns);
        var parsed = ParseRows(table, new[] { group }, groupByResourceGroup ? "The cost data has no resource group column." : null);
        return parsed.TryGet(out var rows)
            ? Reading<List<(string?, decimal)>>.Of(rows.Select(r => (r.Labels[0], r.Cost)).ToList())
            : Reading<List<(string?, decimal)>>.Unavailable(parsed.UnavailableReason!);
    }

    /// <summary>
    /// Reads the table strictly (a cost column, a currency column that is NZD on every row, one complete page, at least one
    /// row, numbers that are numbers). <paramref name="labelColumns"/> are the indexes of the text columns to carry along; an
    /// index below 0 is a column that is not there, which is only an error when <paramref name="missingLabelReason"/> says so.
    /// </summary>
    private static Reading<List<(string?[] Labels, decimal Cost)>> ParseRows(CostTable table, int[] labelColumns, string? missingLabelReason)
    {
        static Reading<List<(string?[], decimal)>> No(string reason) => Reading<List<(string?[], decimal)>>.Unavailable(reason);

        var columns = table.Columns;
        var cost = IndexOf(columns, CostColumns);
        var currency = IndexOf(columns, new[] { "Currency" });

        if (cost < 0)
        {
            return No("The cost data has no cost column.");
        }

        if (currency < 0)
        {
            return No("The cost data has no currency column, so NZD cannot be confirmed.");
        }

        if (missingLabelReason is not null && labelColumns.Any(i => i < 0))
        {
            return No(missingLabelReason);
        }

        if (table.HasMorePages)
        {
            return No("The cost data is incomplete (Cost Management returned a further page that was not read).");
        }

        if (table.Rows.Count == 0)
        {
            return No("Cost Management has no cost rows yet (a new subscription can take up to 48 hours, and some offers have none).");
        }

        var parsed = new List<(string?[] Labels, decimal Cost)>(table.Rows.Count);
        var widest = Math.Max(cost, Math.Max(currency, labelColumns.Max()));
        foreach (var row in table.Rows)
        {
            if (row.Count <= widest)
            {
                return No("The cost data has a row shorter than its columns.");
            }

            var code = row[currency] as string;
            if (!string.Equals(code, GuardSettings.Currency, StringComparison.OrdinalIgnoreCase))
            {
                return No($"The cost data is in '{code}', not {GuardSettings.Currency}; it is not used.");
            }

            if (!TryNumber(row[cost], out var amount))
            {
                return No("The cost data has a cost that is not a number.");
            }

            parsed.Add((labelColumns.Select(i => i >= 0 ? row[i] as string : null).ToArray(), amount));
        }

        return Reading<List<(string?[], decimal)>>.Of(parsed);
    }

    private static int IndexOf(IReadOnlyList<string> columns, string[] names)
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (names.Any(n => string.Equals(n, columns[i], StringComparison.OrdinalIgnoreCase)))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool TryNumber(object? value, out decimal number)
    {
        switch (value)
        {
            case decimal d:
                number = d;
                return true;
            case double x when double.IsFinite(x):
                number = (decimal)x;
                return true;
            case long l:
                number = l;
                return true;
            case int i:
                number = i;
                return true;
            default:
                number = 0;
                return false;
        }
    }

    private static string Describe(string source, RequestFailedException ex)
    {
        var status = ex.Status.ToString(CultureInfo.InvariantCulture);
        return ex.Status switch
        {
            429 => $"{source} throttled the request (HTTP {status}); try again later.",
            401 or 403 => $"No permission to read cost data (HTTP {status}); the identity needs the Cost Management Reader role.",
            404 => $"Cost data is not available for this subscription (HTTP {status}); a new subscription can take up to 48 hours, and some offers have none.",
            _ => $"{source} failed (HTTP {status}): {ex.Message}",
        };
    }
}
