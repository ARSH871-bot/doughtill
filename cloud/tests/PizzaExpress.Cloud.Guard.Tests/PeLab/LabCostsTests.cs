using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.PeLab;

namespace PizzaExpress.Cloud.Guard.Tests.PeLab;

[TestClass]
public class LabCostsTests
{
    private sealed class FakePrices : IPriceList
    {
        public Dictionary<string, PriceLine?> ByMeterId { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, PriceLine?> ByName { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Asked { get; } = new();

        public Exception? Failure { get; set; }

        public Task<PriceLine?> PriceAsync(
            string serviceName, string armSkuName, string meterName, string region, string? excludeProductNameContaining = null,
            CancellationToken cancellationToken = default)
        {
            var key = $"{serviceName}|{armSkuName}|{meterName}|{region}|{excludeProductNameContaining}";
            Asked.Add(key);
            return Failure is not null ? throw Failure : Task.FromResult(ByName.GetValueOrDefault(key));
        }

        public Task<PriceLine?> PriceByMeterIdAsync(string meterId, string region, CancellationToken cancellationToken = default)
        {
            Asked.Add("id:" + meterId + "|" + region);
            return Failure is not null ? throw Failure : Task.FromResult(ByMeterId.GetValueOrDefault(meterId));
        }
    }

    // ---- the file ----

    [TestMethod]
    public void Parse_ByMeterIdAndByName()
    {
        var file = LabCostsFile.Parse(
            """
            { "region": "australiaeast", "items": [
              { "name": "VM B1s", "meterId": "abc", "perHour": 1 },
              { "name": "Static IP", "service": "Virtual Network", "sku": "Standard", "meter": "Standard IPv4 Static Public IP", "excludeProductName": "Windows", "perHour": 1, "once": 0.5 }
            ] }
            """);

        Assert.AreEqual("australiaeast", file.Region);
        Assert.AreEqual(2, file.Items.Count);
        Assert.AreEqual("abc", file.Items[0].MeterId);
        Assert.AreEqual(1m, file.Items[0].PerHour);
        Assert.AreEqual("Virtual Network", file.Items[1].Service);
        Assert.AreEqual("Windows", file.Items[1].ExcludeProductName);
        Assert.AreEqual(0.5m, file.Items[1].Once);
    }

    [TestMethod]
    public void Parse_RegionDefaultsToTheGuardRegion()
    {
        var file = LabCostsFile.Parse("{ \"items\": [ { \"name\": \"x\", \"meterId\": \"m\", \"perHour\": 1 } ] }");

        Assert.AreEqual(GuardSettings.Region, file.Region);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("{ \"items\": [] }")]
    [DataRow("{ \"items\": \"nope\" }")]
    [DataRow("{ \"items\": [ { \"meterId\": \"m\", \"perHour\": 1 } ] }")]                                           // no name
    [DataRow("{ \"items\": [ { \"name\": \"x\", \"perHour\": 1 } ] }")]                                              // no way to find the price
    [DataRow("{ \"items\": [ { \"name\": \"x\", \"service\": \"s\", \"sku\": \"k\", \"perHour\": 1 } ] }")]          // name lookup missing the meter
    [DataRow("{ \"items\": [ { \"name\": \"x\", \"meterId\": \"m\" } ] }")]                                          // no quantity at all
    [DataRow("{ \"items\": [ { \"name\": \"x\", \"meterId\": \"m\", \"perHour\": 0, \"once\": 0 } ] }")]
    [DataRow("{ \"items\": [ { \"name\": \"x\", \"meterId\": \"m\", \"perHour\": -1 } ] }")]
    [DataRow("{ \"items\": [ { \"name\": \"x\", \"meterId\": \"m\", \"perHour\": \"one\" } ] }")]
    [DataRow("{ \"items\": [ { \"name\": \"x\", \"meterId\": \"m\", \"once\": -0.01 } ] }")]
    [DataRow("{ \"items\": [ { \"name\": \"x\", \"meterId\": \"m\", \"perHour\": 1 }, { \"name\": \"X\", \"meterId\": \"n\", \"perHour\": 1 } ] }")] // duplicate name
    public void Parse_BadFile_IsRejected_WithAClearError(string json)
    {
        var ex = Assert.ThrowsExactly<LabCostsException>(() => LabCostsFile.Parse(json));

        Assert.IsFalse(string.IsNullOrWhiteSpace(ex.Message));
    }

    [TestMethod]
    public void Parse_TooManyItems_IsRejected()
    {
        var items = string.Join(",", Enumerable.Range(0, 201).Select(i => "{ \"name\": \"i" + i + "\", \"meterId\": \"m" + i + "\", \"perHour\": 1 }"));

        Assert.ThrowsExactly<LabCostsException>(() => LabCostsFile.Parse("{ \"items\": [" + items + "] }"));
    }

    // ---- the estimate ----

    [TestMethod]
    public async Task Estimate_AddsPerHourTimesLength_AndOnce()
    {
        var prices = new FakePrices();
        prices.ByMeterId["vm"] = new PriceLine("vm", "B1s", "1 Hour", 0.0241m);
        prices.ByMeterId["disk"] = new PriceLine("disk", "E1", "1/Month", 0.7446m);
        var file = LabCostsFile.Parse(
            "{ \"items\": [ { \"name\": \"VM\", \"meterId\": \"vm\", \"perHour\": 2 }, { \"name\": \"Disk\", \"meterId\": \"disk\", \"once\": 0.1 } ] }");

        var estimate = await LabEstimator.EstimateAsync(file, TimeSpan.FromHours(3), prices);

        Assert.AreEqual(0.0241m * 2 * 3 + 0.7446m * 0.1m, estimate.Estimate.TotalNzd);
        Assert.AreEqual(0, estimate.Estimate.Missing.Count);
        Assert.IsTrue(estimate.Lines.Any(l => l.Contains("VM", StringComparison.Ordinal) && l.Contains("1 Hour", StringComparison.Ordinal)), "the unit is shown");
    }

    [TestMethod]
    public async Task Estimate_LooksUpByNameWhenThereIsNoMeterId_InTheFilesRegion()
    {
        var prices = new FakePrices();
        prices.ByName["Virtual Network|Standard|Standard IPv4 Static Public IP|australiaeast|Windows"] = new PriceLine("ip", "Standard", "1 Hour", 0.0091m);
        var file = LabCostsFile.Parse(
            "{ \"items\": [ { \"name\": \"IP\", \"service\": \"Virtual Network\", \"sku\": \"Standard\", \"meter\": \"Standard IPv4 Static Public IP\", \"excludeProductName\": \"Windows\", \"perHour\": 1 } ] }");

        var estimate = await LabEstimator.EstimateAsync(file, TimeSpan.FromHours(2), prices);

        Assert.AreEqual(0.0182m, estimate.Estimate.TotalNzd);
    }

    [TestMethod]
    public async Task Estimate_MissingPrice_IsNamed_NeverTreatedAsFree()
    {
        var prices = new FakePrices();
        prices.ByMeterId["vm"] = new PriceLine("vm", "B1s", "1 Hour", 0.0241m);
        var file = LabCostsFile.Parse(
            "{ \"items\": [ { \"name\": \"VM\", \"meterId\": \"vm\", \"perHour\": 1 }, { \"name\": \"Mystery\", \"meterId\": \"nope\", \"perHour\": 1 } ] }");

        var estimate = await LabEstimator.EstimateAsync(file, TimeSpan.FromHours(1), prices);

        CollectionAssert.AreEqual(new[] { "Mystery" }, estimate.Estimate.Missing.ToList());
        Assert.IsFalse(CostGate.Check(estimate.Estimate, 0m, 0m).IsAllowed);
    }

    [TestMethod]
    public async Task Estimate_PriceListFailure_CountsAsMissing_NotAnException()
    {
        var prices = new FakePrices { Failure = new HttpRequestException("offline") };
        var file = LabCostsFile.Parse("{ \"items\": [ { \"name\": \"VM\", \"meterId\": \"vm\", \"perHour\": 1 } ] }");

        var estimate = await LabEstimator.EstimateAsync(file, TimeSpan.FromHours(1), prices);

        Assert.AreEqual(1, estimate.Estimate.Missing.Count);
        StringAssert.Contains(estimate.Estimate.Missing[0], "VM", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Estimate_ZeroPriceMeter_IsFree_NotMissing()
    {
        var prices = new FakePrices();
        prices.ByMeterId["free"] = new PriceLine("free", "Free", "1 Hour", 0m);
        var file = LabCostsFile.Parse("{ \"items\": [ { \"name\": \"Free thing\", \"meterId\": \"free\", \"perHour\": 1 } ] }");

        var estimate = await LabEstimator.EstimateAsync(file, TimeSpan.FromHours(2), prices);

        Assert.AreEqual(0m, estimate.Estimate.TotalNzd);
        Assert.AreEqual(0, estimate.Estimate.Missing.Count);
    }
}
