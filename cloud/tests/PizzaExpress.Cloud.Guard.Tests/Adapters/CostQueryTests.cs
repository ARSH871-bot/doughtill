using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

[TestClass]
public class CostQueryTests
{
    private sealed class FakeCostApi : ICostQueryApi
    {
        public CostTable? Table { get; set; }

        public Exception? Failure { get; set; }

        public CostTable? MeterTable { get; set; }

        public int MeterRequests { get; private set; }

        public List<bool> Requests { get; } = new();

        public Task<CostTable> QueryMonthToDateAsync(bool groupByResourceGroup, CancellationToken cancellationToken)
        {
            Requests.Add(groupByResourceGroup);
            return Failure is not null ? throw Failure : Task.FromResult(Table!);
        }

        public Task<CostTable> QueryMonthToDateByMeterAsync(CancellationToken cancellationToken)
        {
            MeterRequests++;
            return Failure is not null ? throw Failure : Task.FromResult(MeterTable!);
        }
    }

    private sealed class FakeGroups : IResourceGroups
    {
        public List<ResourceGroupInfo> Groups { get; } = new();

        public Exception? Failure { get; set; }

        public Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken = default) =>
            Failure is not null ? throw Failure : Task.FromResult<IReadOnlyList<ResourceGroupInfo>>(Groups);

        public Task<DeleteResult> DeleteAsync(string name, CancellationToken cancellationToken = default) => throw new InvalidOperationException();

        public Task<ResourceGroupInfo> CreateLabAsync(string name, DateTimeOffset expiresUtc, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException();
    }

    private static CostTable Total(params object?[] row) => new(new[] { "PreTaxCost", "Currency" }, new[] { (IReadOnlyList<object?>)row }, false);

    private static CostTable ByGroup(params (string Group, decimal Cost)[] rows) =>
        new(
            new[] { "PreTaxCost", "ResourceGroup", "Currency" },
            rows.Select(r => (IReadOnlyList<object?>)new object?[] { r.Cost, r.Group, "NZD" }).ToList(),
            false);

    private static (CostQuery Query, FakeCostApi Api, FakeGroups Groups) Make(CostTable? table = null)
    {
        var api = new FakeCostApi { Table = table };
        var groups = new FakeGroups();
        return (new CostQuery(api, groups), api, groups);
    }

    // ---- month to date ----

    [TestMethod]
    public async Task MonthToDate_OneRow_IsTheAmount()
    {
        var (query, api, _) = Make(Total(2.34m, "NZD"));

        var reading = await query.MonthToDateNzdAsync();

        Assert.IsTrue(reading.IsAvailable);
        Assert.AreEqual(2.34m, reading.Value);
        CollectionAssert.AreEqual(new[] { false }, api.Requests, "one ungrouped query");
    }

    [TestMethod]
    public async Task MonthToDate_CostColumnCalledCost_IsAccepted()
    {
        var table = new CostTable(new[] { "Cost", "Currency" }, new[] { (IReadOnlyList<object?>)new object?[] { 0.07m, "nzd" } }, false);
        var (query, _, _) = Make(table);

        Assert.AreEqual(0.07m, (await query.MonthToDateNzdAsync()).Value);
    }

    [TestMethod]
    public async Task MonthToDate_NoRowsYet_IsUnavailable_NotZero()
    {
        var (query, _, _) = Make(new CostTable(new[] { "PreTaxCost", "Currency" }, Array.Empty<IReadOnlyList<object?>>(), false));

        var reading = await query.MonthToDateNzdAsync();

        Assert.IsFalse(reading.IsAvailable);
        StringAssert.Contains(reading.UnavailableReason!, "no cost", StringComparison.OrdinalIgnoreCase);
        Assert.ThrowsExactly<InvalidOperationException>(() => reading.Value);
    }

    [TestMethod]
    public async Task MonthToDate_NotNzd_IsUnavailable()
    {
        var (query, _, _) = Make(Total(1.00m, "USD"));

        var reading = await query.MonthToDateNzdAsync();

        Assert.IsFalse(reading.IsAvailable);
        StringAssert.Contains(reading.UnavailableReason!, "USD", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task MonthToDate_OneRowInAnotherCurrency_PoisonsTheTotal()
    {
        var table = new CostTable(
            new[] { "PreTaxCost", "Currency" },
            new[] { (IReadOnlyList<object?>)new object?[] { 1m, "NZD" }, new object?[] { 1m, "AUD" } },
            false);
        var (query, _, _) = Make(table);

        Assert.IsFalse((await query.MonthToDateNzdAsync()).IsAvailable);
    }

    [TestMethod]
    public async Task MonthToDate_NoCurrencyColumn_IsUnavailable()
    {
        var (query, _, _) = Make(new CostTable(new[] { "PreTaxCost" }, new[] { (IReadOnlyList<object?>)new object?[] { 1m } }, false));

        Assert.IsFalse((await query.MonthToDateNzdAsync()).IsAvailable);
    }

    [TestMethod]
    public async Task MonthToDate_NoCostColumn_IsUnavailable()
    {
        var (query, _, _) = Make(new CostTable(new[] { "Foo", "Currency" }, new[] { (IReadOnlyList<object?>)new object?[] { 1m, "NZD" } }, false));

        Assert.IsFalse((await query.MonthToDateNzdAsync()).IsAvailable);
    }

    [TestMethod]
    public async Task MonthToDate_CostNotANumber_IsUnavailable()
    {
        var (query, _, _) = Make(Total("lots", "NZD"));

        Assert.IsFalse((await query.MonthToDateNzdAsync()).IsAvailable);
    }

    [TestMethod]
    public async Task MonthToDate_MorePagesThanFetched_IsUnavailable()
    {
        var (query, _, _) = Make(new CostTable(new[] { "PreTaxCost", "Currency" }, new[] { (IReadOnlyList<object?>)new object?[] { 1m, "NZD" } }, true));

        var reading = await query.MonthToDateNzdAsync();

        Assert.IsFalse(reading.IsAvailable);
        StringAssert.Contains(reading.UnavailableReason!, "incomplete", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task MonthToDate_NegativeTotal_IsUnavailable()
    {
        var (query, _, _) = Make(Total(-1.00m, "NZD"));

        Assert.IsFalse((await query.MonthToDateNzdAsync()).IsAvailable, "the cost gate rejects negative months, so a negative reading must not reach it");
    }

    [TestMethod]
    [DataRow(429, "throttl")]
    [DataRow(403, "permission")]
    [DataRow(401, "permission")]
    [DataRow(404, "not available")]
    [DataRow(500, "500")]
    public async Task MonthToDate_AzureError_IsUnavailableWithReason(int status, string expectedWord)
    {
        var (query, api, _) = Make();
        api.Failure = new RequestFailedException(status, "from azure");

        var reading = await query.MonthToDateNzdAsync();

        Assert.IsFalse(reading.IsAvailable);
        StringAssert.Contains(reading.UnavailableReason!, expectedWord, StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(reading.UnavailableReason!, status.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task MonthToDate_Cancellation_Propagates()
    {
        var (query, api, _) = Make();
        api.Failure = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(() => query.MonthToDateNzdAsync());
    }

    // ---- lab spend ----

    [TestMethod]
    public async Task LabSpend_SumsLabNamedGroups_IncludingDeletedLabsAndLookAlikes()
    {
        var (query, api, _) = Make(ByGroup(
            ("rg-pe-lab-a", 1.50m), ("RG-PE-LAB-b", 0.50m), ("rg-pe-lab", 0.25m), ("rg-pe-core", 3m), ("rg-other", 9m)));

        var reading = await query.LabSpendThisMonthNzdAsync();

        Assert.AreEqual(2.25m, reading.Value);
        CollectionAssert.AreEqual(new[] { true }, api.Requests, "grouped by resource group");
    }

    [TestMethod]
    public async Task LabSpend_DataPresentButNoLabRows_IsRealZero()
    {
        var (query, _, _) = Make(ByGroup(("rg-pe-core", 3m)));

        var reading = await query.LabSpendThisMonthNzdAsync();

        Assert.IsTrue(reading.IsAvailable);
        Assert.AreEqual(0m, reading.Value);
    }

    [TestMethod]
    public async Task LabSpend_NoRowsAtAll_IsUnavailable()
    {
        var (query, _, _) = Make(ByGroup());

        Assert.IsFalse((await query.LabSpendThisMonthNzdAsync()).IsAvailable);
    }

    [TestMethod]
    public async Task LabSpend_NoGroupColumn_IsUnavailable()
    {
        var (query, _, _) = Make(Total(1m, "NZD"));

        var reading = await query.LabSpendThisMonthNzdAsync();

        Assert.IsFalse(reading.IsAvailable);
        StringAssert.Contains(reading.UnavailableReason!, "resource group", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task LabSpend_AzureThrottles_IsUnavailable()
    {
        var (query, api, _) = Make();
        api.Failure = new RequestFailedException(429, "slow down");

        Assert.IsFalse((await query.LabSpendThisMonthNzdAsync()).IsAvailable);
    }

    // ---- non-project groups ----

    [TestMethod]
    public async Task NonProject_ListsOnlyOthers_LargestFirst_AndNamesNoGroupCost()
    {
        var (query, _, groups) = Make(new CostTable(
            new[] { "PreTaxCost", "ResourceGroup", "Currency" },
            new[]
            {
                (IReadOnlyList<object?>)new object?[] { 3m, "rg-pe-core", "NZD" },
                new object?[] { 1m, "rg-pe-lab-gone", "NZD" },
                new object?[] { 9m, "rg-other", "NZD" },
                new object?[] { 0.50m, string.Empty, "NZD" },
                new object?[] { 2m, "RG-OTHER2", "NZD" },
                new object?[] { 4m, "rg-guard-lowercased", "NZD" },
            },
            false));
        groups.Groups.Add(TestData.Rg("rg-PE-Core", ("project", "pizza-express"), ("tier", "core")));
        groups.Groups.Add(TestData.Rg("rg-Guard-Lowercased", ("project", "pizza-express"), ("tier", "guard")));
        groups.Groups.Add(TestData.Rg("rg-other"));
        groups.Groups.Add(TestData.Rg("rg-other2", ("project", "someone-else")));

        var reading = await query.NonProjectGroupCostsAsync();

        Assert.IsTrue(reading.IsAvailable);
        CollectionAssert.AreEqual(
            new[] { "rg-other", "RG-OTHER2", "(not in any resource group)" },
            reading.Value.Select(g => g.Name).ToArray());
        CollectionAssert.AreEqual(new[] { 9m, 2m, 0.50m }, reading.Value.Select(g => g.CostNzd).ToArray());
    }

    [TestMethod]
    public async Task NonProject_SameGroupInSeveralRows_IsSummed_NamesComparedWithoutCase()
    {
        var (query, _, _) = Make(ByGroup(("rg-other", 1m), ("RG-Other", 2m)));

        var reading = await query.NonProjectGroupCostsAsync();

        Assert.AreEqual(1, reading.Value.Count);
        Assert.AreEqual(3m, reading.Value[0].CostNzd);
    }

    [TestMethod]
    public async Task NonProject_ProjectTagInAnyCase_CountsAsProject()
    {
        var (query, _, groups) = Make(ByGroup(("rg-typo", 5m)));
        groups.Groups.Add(TestData.Rg("rg-typo", ("Project", "Pizza-Express")));

        var reading = await query.NonProjectGroupCostsAsync();

        Assert.AreEqual(0, reading.Value.Count, "a look-alike is reported by the reaper plan as malformed, not as somebody else's cost");
    }

    [TestMethod]
    public async Task NonProject_NothingForeign_IsAnAvailableEmptyList()
    {
        var (query, _, _) = Make(ByGroup(("rg-pe-lab-a", 1m)));

        var reading = await query.NonProjectGroupCostsAsync();

        Assert.IsTrue(reading.IsAvailable);
        Assert.AreEqual(0, reading.Value.Count);
    }

    [TestMethod]
    public async Task NonProject_GroupListingFails_IsUnavailable_NotAnEmptyList()
    {
        var (query, _, groups) = Make(ByGroup(("rg-other", 1m)));
        groups.Failure = new RequestFailedException(403, "no access");

        var reading = await query.NonProjectGroupCostsAsync();

        Assert.IsFalse(reading.IsAvailable);
        StringAssert.Contains(reading.UnavailableReason!, "403", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task NonProject_NoCostRows_IsUnavailable()
    {
        var (query, _, _) = Make(ByGroup());

        Assert.IsFalse((await query.NonProjectGroupCostsAsync()).IsAvailable);
    }

    [TestMethod]
    public async Task NonProject_CostInAnotherCurrency_IsUnavailable()
    {
        var table = new CostTable(
            new[] { "PreTaxCost", "ResourceGroup", "Currency" },
            new[] { (IReadOnlyList<object?>)new object?[] { 1m, "rg-other", "USD" } },
            false);
        var (query, _, _) = Make(table);

        Assert.IsFalse((await query.NonProjectGroupCostsAsync()).IsAvailable);
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new CostQuery(null!, new FakeGroups()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CostQuery(new FakeCostApi(), null!));
    }

    // ---- per-group costs (for `status` and the daily summary) ----

    [TestMethod]
    public async Task GroupCosts_SumsPerGroup_IgnoringCase_AndNamesTheUngroupedCost()
    {
        var (query, api, _) = Make(ByGroup(("rg-pe-lab-a", 0.50m), ("RG-PE-LAB-A", 0.25m), ("rg-pe-core", 0.10m), ("", 0.05m)));

        var reading = await query.GroupCostsThisMonthNzdAsync();

        Assert.IsTrue(reading.IsAvailable);
        Assert.AreEqual(0.75m, reading.Value["rg-pe-lab-a"]);
        Assert.AreEqual(0.10m, reading.Value["rg-pe-core"]);
        Assert.AreEqual(0.05m, reading.Value["(not in any resource group)"]);
        CollectionAssert.AreEqual(new[] { true }, api.Requests, "one query grouped by resource group");
    }

    [TestMethod]
    public async Task GroupCosts_NoRowsYet_IsUnavailable_NotAnEmptyDictionary()
    {
        var (query, _, _) = Make(new CostTable(new[] { "PreTaxCost", "ResourceGroup", "Currency" }, Array.Empty<IReadOnlyList<object?>>(), false));

        var reading = await query.GroupCostsThisMonthNzdAsync();

        Assert.IsFalse(reading.IsAvailable);
    }

    // ---- top cost items (daily summary, ruling R-C10) ----

    private static CostTable ByMeter(params (string Service, string Meter, decimal Cost, string Currency)[] rows) =>
        new(
            new[] { "PreTaxCost", "ServiceName", "Meter", "Currency" },
            rows.Select(r => (IReadOnlyList<object?>)new object?[] { r.Cost, r.Service, r.Meter, r.Currency }).ToList(),
            false);

    [TestMethod]
    public async Task TopCostItems_LargestFirst_LimitedToTheCount_AndSummedByName()
    {
        var api = new FakeCostApi
        {
            MeterTable = ByMeter(
                ("Storage", "LRS Data Stored", 0.10m, "NZD"),
                ("Log Analytics", "Data Ingestion", 1.00m, "NZD"),
                ("Log Analytics", "Data Ingestion", 0.25m, "NZD"),
                ("Functions", "Execution Time", 0.60m, "NZD"),
                ("Key Vault", "Operations", 0.02m, "NZD")),
        };
        var query = new CostQuery(api, new FakeGroups());

        var reading = await query.TopCostItemsAsync(3);

        Assert.IsTrue(reading.IsAvailable);
        CollectionAssert.AreEqual(
            new[] { "Log Analytics / Data Ingestion", "Functions / Execution Time", "Storage / LRS Data Stored" },
            reading.Value.Select(i => i.Name).ToList());
        Assert.AreEqual(1.25m, reading.Value[0].CostNzd);
        Assert.AreEqual(1, api.MeterRequests);
    }

    [TestMethod]
    public async Task TopCostItems_ZeroCostItems_AreDropped()
    {
        var api = new FakeCostApi { MeterTable = ByMeter(("Functions", "Executions", 0m, "NZD")) };
        var query = new CostQuery(api, new FakeGroups());

        var reading = await query.TopCostItemsAsync(5);

        Assert.IsTrue(reading.IsAvailable);
        Assert.IsEmpty(reading.Value, "a free meter is not a 'biggest cost'");
    }

    [TestMethod]
    public async Task TopCostItems_NotNzd_NoRows_OrNoMeterColumn_AreUnavailable()
    {
        var notNzd = new CostQuery(new FakeCostApi { MeterTable = ByMeter(("Storage", "LRS", 1m, "USD")) }, new FakeGroups());
        var noRows = new CostQuery(
            new FakeCostApi { MeterTable = new CostTable(new[] { "PreTaxCost", "ServiceName", "Meter", "Currency" }, Array.Empty<IReadOnlyList<object?>>(), false) },
            new FakeGroups());
        var noMeter = new CostQuery(
            new FakeCostApi { MeterTable = new CostTable(new[] { "PreTaxCost", "Currency" }, new[] { (IReadOnlyList<object?>)new object?[] { 1m, "NZD" } }, false) },
            new FakeGroups());

        Assert.IsFalse((await notNzd.TopCostItemsAsync(5)).IsAvailable);
        Assert.IsFalse((await noRows.TopCostItemsAsync(5)).IsAvailable);
        Assert.IsFalse((await noMeter.TopCostItemsAsync(5)).IsAvailable);
    }

    [TestMethod]
    public async Task TopCostItems_AzureFailure_IsUnavailable_AndRedacted()
    {
        var api = new FakeCostApi { Failure = new RequestFailedException(403, "AuthorizationFailed for 11111111-2222-3333-4444-555555555555") };
        var query = new CostQuery(api, new FakeGroups());

        var reading = await query.TopCostItemsAsync(5);

        Assert.IsFalse(reading.IsAvailable);
        Assert.DoesNotContain("11111111-2222-3333-4444-555555555555", reading.UnavailableReason!, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task TopCostItems_CountMustBePositive()
    {
        var query = new CostQuery(new FakeCostApi { MeterTable = ByMeter(("A", "B", 1m, "NZD")) }, new FakeGroups());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => query.TopCostItemsAsync(0));
    }
}
