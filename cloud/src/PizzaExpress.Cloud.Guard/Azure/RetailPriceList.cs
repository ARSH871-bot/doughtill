using System.Text.Json;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Reads Azure's public Retail Prices API (<c>https://prices.azure.com/api/retail/prices?currencyCode='NZD'&amp;$filter=...</c>):
/// free, no sign-in. Prices are requested in NZD, every page is followed, and anything that cannot be proven (no match,
/// more than one meter, wrong currency) is <c>null</c> so the cost gate refuses the lab.
/// </summary>
public sealed class RetailPriceList : IPriceList
{
    public const string DefaultBaseAddress = "https://prices.azure.com/api/retail/prices";

    /// <summary>A filtered query has a handful of rows; this many pages means something is wrong, not that there is more to read.</summary>
    private const int MaxPages = 20;

    /// <summary>The region name the list uses for meters that are not tied to one region.</summary>
    private const string GlobalRegion = "Global";

    private readonly HttpClient _http;
    private readonly Uri _baseAddress;

    public RetailPriceList(HttpClient http, string baseAddress = DefaultBaseAddress)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseAddress);
        _http = http;
        _baseAddress = new Uri(baseAddress, UriKind.Absolute);
        if (_baseAddress.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The price list must be read over https.", nameof(baseAddress));
        }
    }

    public Task<PriceLine?> PriceAsync(
        string serviceName, string armSkuName, string meterName, string region, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(armSkuName);
        ArgumentException.ThrowIfNullOrWhiteSpace(meterName);
        ArgumentException.ThrowIfNullOrWhiteSpace(region);

        return FindAsync(
            region,
            where => $"serviceName eq '{Quote(serviceName)}' and armSkuName eq '{Quote(armSkuName)}' and meterName eq '{Quote(meterName)}' "
                + $"and armRegionName eq '{Quote(where)}' and priceType eq 'Consumption'",
            (row, where) => Same(row.MeterName, meterName) && Same(row.Region, where),
            cancellationToken);
    }

    public Task<PriceLine?> PriceByMeterIdAsync(string meterId, string region, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(meterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(region);

        return FindAsync(
            region,
            where => $"meterId eq '{Quote(meterId)}' and armRegionName eq '{Quote(where)}' and priceType eq 'Consumption'",
            (row, where) => Same(row.MeterId, meterId) && Same(row.Region, where),
            cancellationToken);
    }

    /// <summary>
    /// Some meters (Load Balancer rules, Private Link endpoints) are listed under the region name "Global", not under the
    /// lab's region, so the lab's region is tried first and then Global. A region that gives two different meters is
    /// ambiguous and is refused outright; it is not a reason to look somewhere else.
    /// </summary>
    private async Task<PriceLine?> FindAsync(
        string region, Func<string, string> filterFor, Func<Row, string, bool> matches, CancellationToken cancellationToken)
    {
        var places = string.Equals(region, GlobalRegion, StringComparison.OrdinalIgnoreCase) ? new[] { region } : new[] { region, GlobalRegion };
        foreach (var place in places)
        {
            var rows = await ReadMatchingAsync(filterFor(place), row => matches(row, place), cancellationToken);
            if (rows.Count > 0)
            {
                return PickOne(rows);
            }
        }

        return null;
    }

    /// <summary>OData escapes a single quote by doubling it, so a value can never end its own string and add a condition.</summary>
    private static string Quote(string value) => value.Replace("'", "''", StringComparison.Ordinal);

    private static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// One meter, possibly with several tiers: the first tier (<c>tierMinimumUnits</c> 0) is the price the cost gate uses;
    /// if a list has no tier 0, the lowest tier present. Two different meters for one question is not an answer.
    /// </summary>
    private static PriceLine? PickOne(List<Row> rows)
    {
        var meters = rows.Select(r => r.MeterId).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (meters != 1)
        {
            return null;
        }

        var firstTier = rows.Min(r => r.TierMinimumUnits);
        var top = rows.Where(r => r.TierMinimumUnits == firstTier).OrderByDescending(r => r.Price).First();
        return new PriceLine(top.MeterId, top.Sku, top.Unit, top.Price);
    }

    private async Task<List<Row>> ReadMatchingAsync(string filter, Func<Row, bool> matches, CancellationToken cancellationToken)
    {
        var found = new List<Row>();
        var next = new Uri($"{_baseAddress}?currencyCode='NZD'&$filter={Uri.EscapeDataString(filter)}", UriKind.Absolute);

        for (var page = 1; ; page++)
        {
            using var response = await _http.GetAsync(next, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            var root = document.RootElement;

            if (Prop(root, "Items") is { ValueKind: JsonValueKind.Array } items)
            {
                foreach (var item in items.EnumerateArray())
                {
                    if (TryReadRow(item, out var row) && matches(row))
                    {
                        found.Add(row);
                    }
                }
            }

            var link = Prop(root, "NextPageLink") is { ValueKind: JsonValueKind.String } nextLink ? nextLink.GetString() : null;
            if (string.IsNullOrWhiteSpace(link))
            {
                return found;
            }

            if (page >= MaxPages)
            {
                throw new InvalidOperationException($"The price list kept returning another page after {MaxPages} pages; refusing to read on.");
            }

            var nextUri = new Uri(link, UriKind.Absolute);
            if (nextUri.Scheme != _baseAddress.Scheme || !string.Equals(nextUri.Host, _baseAddress.Host, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"The price list pointed to another host ({nextUri.Host}) for its next page; not following it.");
            }

            next = nextUri;
        }
    }

    /// <summary>Only an NZD, Consumption row with a real, non-negative price counts; anything else is ignored.</summary>
    private static bool TryReadRow(JsonElement item, out Row row)
    {
        row = default!;
        if (item.ValueKind != JsonValueKind.Object
            || !Same(Text(item, "currencyCode"), GuardSettings.Currency)
            || !Same(Text(item, "type"), "Consumption"))
        {
            return false;
        }

        var priceElement = Prop(item, "retailPrice") ?? Prop(item, "unitPrice");
        if (priceElement is not { ValueKind: JsonValueKind.Number } number || !number.TryGetDecimal(out var price) || price < 0)
        {
            return false;
        }

        // A row with no tierMinimumUnits is a single-tier price (tier 0).
        var tier = Prop(item, "tierMinimumUnits") is { ValueKind: JsonValueKind.Number } tierNumber && tierNumber.TryGetDecimal(out var t) ? t : 0m;
        var meterId = Text(item, "meterId");
        if (string.IsNullOrWhiteSpace(meterId))
        {
            return false;
        }

        row = new Row(
            meterId,
            Text(item, "meterName"),
            Text(item, "armRegionName"),
            Text(item, "skuName") ?? string.Empty,
            Text(item, "unitOfMeasure") ?? string.Empty,
            price,
            tier);
        return true;
    }

    private static string? Text(JsonElement item, string name) =>
        Prop(item, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    /// <summary>The API capitalises some names ("Items", "NextPageLink") and not others; match without regard to case.</summary>
    private static JsonElement? Prop(JsonElement obj, string name)
    {
        foreach (var property in obj.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private sealed record Row(string MeterId, string? MeterName, string? Region, string Sku, string Unit, decimal Price, decimal TierMinimumUnits);
}
