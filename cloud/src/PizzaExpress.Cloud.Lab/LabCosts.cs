using System.Globalization;
using System.Text.Json;
using PizzaExpress.Cloud.Guard;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.PeLab;

/// <summary>A lab-costs file that cannot be used; the message says which item and what is wrong.</summary>
public sealed class LabCostsException : Exception
{
    public LabCostsException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// One priced thing a lab creates. The price is found by <see cref="MeterId"/> (the exact way) or by <see cref="Service"/>,
/// <see cref="Sku"/> and <see cref="Meter"/>. <see cref="PerHour"/> is how many of the price's own unit are used for each hour the lab
/// runs (a VM: 1 of "1 Hour"), <see cref="Once"/> how many are used regardless of the hours (a 30 GB disk billed per GB-month: the
/// fraction of a month, written out).
/// </summary>
public sealed record LabCostItem(
    string Name, string? MeterId, string? Service, string? Sku, string? Meter, string? ExcludeProductName, decimal PerHour, decimal Once);

/// <summary>The contents of a <c>lab-costs.json</c>: what a lab creates, so its cost can be estimated before it starts.</summary>
public sealed record LabCostsFile(string Region, IReadOnlyList<LabCostItem> Items)
{
    private const int MaxItems = 200;
    private const int MaxNameLength = 100;

    public static LabCostsFile Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new LabCostsException("The lab-costs file is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException)
        {
            throw new LabCostsException("The lab-costs file is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                throw new LabCostsException("The lab-costs file must be a JSON object with an \"items\" list.");
            }

            var count = items.GetArrayLength();
            if (count == 0)
            {
                throw new LabCostsException("The lab-costs file has no items; a lab with nothing priced has no estimate (leave out --estimate instead).");
            }

            if (count > MaxItems)
            {
                throw new LabCostsException(string.Create(CultureInfo.InvariantCulture, $"The lab-costs file has more than {MaxItems} items."));
            }

            var region = GuardSettings.Region;
            if (root.TryGetProperty("region", out var regionNode))
            {
                region = regionNode.ValueKind == JsonValueKind.String && IsRegionName(regionNode.GetString())
                    ? regionNode.GetString()!
                    : throw new LabCostsException("\"region\" must be a region name such as australiaeast.");
            }

            var parsed = new List<LabCostItem>(count);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var position = 0;
            foreach (var node in items.EnumerateArray())
            {
                position++;
                var item = ParseItem(node, position);
                if (!names.Add(item.Name))
                {
                    throw new LabCostsException($"Two items are called '{item.Name}'; each needs its own name.");
                }

                parsed.Add(item);
            }

            return new LabCostsFile(region, parsed);
        }
    }

    private static LabCostItem ParseItem(JsonElement node, int position)
    {
        var where = string.Create(CultureInfo.InvariantCulture, $"Item {position}");
        if (node.ValueKind != JsonValueKind.Object)
        {
            throw new LabCostsException($"{where} must be an object.");
        }

        var name = Text(node, "name");
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength)
        {
            throw new LabCostsException($"{where} needs a \"name\" (1 to {MaxNameLength.ToString(CultureInfo.InvariantCulture)} characters).");
        }

        where = $"Item '{name}'";
        var meterId = Text(node, "meterId");
        var service = Text(node, "service");
        var sku = Text(node, "sku");
        var meter = Text(node, "meter");
        var hasName = !string.IsNullOrWhiteSpace(service) && !string.IsNullOrWhiteSpace(sku) && !string.IsNullOrWhiteSpace(meter);
        if (string.IsNullOrWhiteSpace(meterId) && !hasName)
        {
            throw new LabCostsException($"{where} needs a \"meterId\", or all of \"service\", \"sku\" and \"meter\", so its price can be found.");
        }

        var perHour = Number(node, "perHour", where);
        var once = Number(node, "once", where);
        if (perHour == 0 && once == 0)
        {
            throw new LabCostsException($"{where} needs a quantity: \"perHour\" and/or \"once\" above zero.");
        }

        return new LabCostItem(
            name.Trim(),
            string.IsNullOrWhiteSpace(meterId) ? null : meterId.Trim(),
            string.IsNullOrWhiteSpace(service) ? null : service.Trim(),
            string.IsNullOrWhiteSpace(sku) ? null : sku.Trim(),
            string.IsNullOrWhiteSpace(meter) ? null : meter.Trim(),
            Text(node, "excludeProductName") is { Length: > 0 } exclude ? exclude.Trim() : null,
            perHour,
            once);
    }

    private static string? Text(JsonElement node, string property) =>
        node.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static decimal Number(JsonElement node, string property, string where)
    {
        if (!node.TryGetProperty(property, out var value))
        {
            return 0m;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number) || number < 0)
        {
            throw new LabCostsException($"{where}: \"{property}\" must be a number, zero or more.");
        }

        return number;
    }

    private static bool IsRegionName(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= 40 && text.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}

/// <summary>The estimated cost of a lab and the lines that show how it was worked out (each with the price's own unit).</summary>
public sealed record LabEstimate(LabCostEstimate Estimate, IReadOnlyList<string> Lines);

public static class LabEstimator
{
    /// <summary>
    /// Prices every item from the public price list (NZD) for a lab that runs for <paramref name="length"/>. An item whose price cannot
    /// be found, or whose lookup fails, is named in <c>Missing</c> and the cost gate then refuses the lab; it is never counted as free.
    /// </summary>
    public static async Task<LabEstimate> EstimateAsync(
        LabCostsFile file, TimeSpan length, IPriceList prices, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(prices);

        var hours = (decimal)length.TotalHours;
        var total = 0m;
        var missing = new List<string>();
        var lines = new List<string>();

        foreach (var item in file.Items)
        {
            PriceLine? price;
            try
            {
                price = item.MeterId is not null
                    ? await prices.PriceByMeterIdAsync(item.MeterId, file.Region, cancellationToken)
                    : await prices.PriceAsync(item.Service!, item.Sku!, item.Meter!, file.Region, item.ExcludeProductName, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                missing.Add(item.Name + " (the price list could not be read: " + LogRedaction.Describe(ex) + ")");
                continue;
            }

            if (price is null)
            {
                missing.Add(item.Name);
                continue;
            }

            var quantity = (item.PerHour * hours) + item.Once;
            var cost = price.UnitPriceNzd * quantity;
            total += cost;
            lines.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"  {item.Name}: NZ${price.UnitPriceNzd:0.00##} per {price.Unit} x {quantity:0.####} = NZ${cost:0.00##}"));
        }

        return new LabEstimate(new LabCostEstimate(total, missing), lines);
    }
}
