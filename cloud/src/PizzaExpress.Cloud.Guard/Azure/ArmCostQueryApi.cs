using System.Text.Json;
using Azure;
using Azure.Core;
using Azure.ResourceManager;
using Azure.ResourceManager.CostManagement;
using Azure.ResourceManager.CostManagement.Models;
using Azure.ResourceManager.Resources;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// One Cost Management query: this month's ACTUAL cost for the subscription, in its billing currency, optionally grouped by
/// resource group. Not unit-tested (it needs Azure); see the opt-in live tests.
/// </summary>
public sealed class ArmCostQueryApi : ICostQueryApi
{
    /// <summary>
    /// The cost column is called PreTaxCost on some offers and Cost on others. The first name is tried; if Azure rejects it
    /// as a bad request the second is tried, so one wrong guess cannot leave cost data permanently unavailable.
    /// </summary>
    private static readonly string[] CostColumnNames = { "PreTaxCost", "Cost" };

    private readonly ArmClient _client;
    private readonly ResourceIdentifier _scope;

    public ArmCostQueryApi(ArmClient client, string subscriptionId)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionId);
        _client = client;
        _scope = SubscriptionResource.CreateResourceIdentifier(subscriptionId);
    }

    public Task<CostTable> QueryMonthToDateAsync(bool groupByResourceGroup, CancellationToken cancellationToken) =>
        QueryAsync(groupByResourceGroup ? new[] { "ResourceGroup" } : Array.Empty<string>(), cancellationToken);

    /// <summary>Grouped by service and meter, so the daily summary can show the month's biggest cost meters (ruling R-C10).</summary>
    public Task<CostTable> QueryMonthToDateByMeterAsync(CancellationToken cancellationToken) =>
        QueryAsync(new[] { "ServiceName", "Meter" }, cancellationToken);

    private async Task<CostTable> QueryAsync(IReadOnlyList<string> groupings, CancellationToken cancellationToken)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                return await RunAsync(CostColumnNames[i], groupings, cancellationToken);
            }
            catch (RequestFailedException ex) when (ex.Status == 400 && i < CostColumnNames.Length - 1)
            {
                // try the other cost column name
            }
        }
    }

    private async Task<CostTable> RunAsync(string costColumn, IReadOnlyList<string> groupings, CancellationToken cancellationToken)
    {
        var dataset = new QueryDataset();
        dataset.Aggregation["totalCost"] = new QueryAggregation(costColumn, FunctionType.Sum);
        foreach (var dimension in groupings)
        {
            dataset.Grouping.Add(new QueryGrouping(QueryColumnType.Dimension, dimension));
        }

        var definition = new QueryDefinition(ExportType.ActualCost, TimeframeType.MonthToDate, dataset);
        var response = await _client.UsageQueryAsync(_scope, definition, cancellationToken);
        var result = response.Value;

        var columns = result.Columns.Select(c => c.Name).ToList();
        var rows = result.Rows.Select(row => (IReadOnlyList<object?>)row.Select(ToCell).ToList()).ToList();
        return new CostTable(columns, rows, !string.IsNullOrWhiteSpace(result.NextLink));
    }

    /// <summary>JSON numbers become decimal, text stays text, null stays null; anything else is kept as text so it fails parsing visibly.</summary>
    private static object? ToCell(BinaryData cell)
    {
        using var json = JsonDocument.Parse(cell.ToMemory());
        var element = json.RootElement;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDecimal(out var number) ? number : element.GetRawText(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Null => null,
            _ => element.GetRawText(),
        };
    }
}
