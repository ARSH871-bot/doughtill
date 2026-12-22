using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

[TestClass]
public class RetailPriceListTests
{
    private const string Page2Url = "https://prices.azure.com/api/retail/prices?currencyCode='NZD'&$filter=x&$skip=100";

    private static string Item(string meterId, string meter, decimal price, string currency = "NZD", string type = "Consumption",
        string sku = "B1s", string unit = "1 Hour", decimal tier = 0m, string region = "australiaeast") =>
        "{\"currencyCode\":\"" + currency + "\",\"tierMinimumUnits\":" + tier.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + ",\"retailPrice\":" + price.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + ",\"unitPrice\":" + price.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + ",\"armRegionName\":\"" + region + "\",\"meterId\":\"" + meterId + "\",\"meterName\":\"" + meter
        + "\",\"skuName\":\"" + sku + "\",\"unitOfMeasure\":\"" + unit + "\",\"type\":\"" + type + "\"}";

    private static string Page(string items, string? next = null) =>
        "{\"BillingCurrency\":\"NZD\",\"Items\":[" + items + "],\"NextPageLink\":" + (next is null ? "null" : "\"" + next + "\"") + ",\"Count\":1}";

    private static (RetailPriceList List, FakeHttpHandler Handler) Make(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new FakeHttpHandler(respond);
        return (new RetailPriceList(new HttpClient(handler)), handler);
    }

    [TestMethod]
    public async Task PriceList_RequestsNzdAndFollowsPaging()
    {
        var (list, handler) = Make(request =>
            request.RequestUri!.ToString().Contains("$skip=100", StringComparison.Ordinal)
                ? FakeHttpHandler.Json(Page(Item("meter-b1s", "B1s", 0.0241m)))
                : FakeHttpHandler.Json(Page(Item("meter-other", "B1ls", 0.012m, sku: "B1ls"), Page2Url)));

        var price = await list.PriceAsync("Virtual Machines", "Standard_B1s", "B1s", "australiaeast");

        Assert.IsNotNull(price);
        Assert.AreEqual("meter-b1s", price.MeterId);
        Assert.AreEqual(0.0241m, price.UnitPriceNzd);
        Assert.AreEqual("1 Hour", price.Unit);
        Assert.AreEqual(2, handler.Requests.Count, "page 1, then the NextPageLink page");

        var first = handler.Requests[0];
        Assert.AreEqual("prices.azure.com", first.Host);
        StringAssert.Contains(first.ToString(), "currencyCode='NZD'", StringComparison.Ordinal);
        var filter = Uri.UnescapeDataString(first.Query);
        StringAssert.Contains(filter, "serviceName eq 'Virtual Machines'", StringComparison.Ordinal);
        StringAssert.Contains(filter, "armSkuName eq 'Standard_B1s'", StringComparison.Ordinal);
        StringAssert.Contains(filter, "meterName eq 'B1s'", StringComparison.Ordinal);
        StringAssert.Contains(filter, "armRegionName eq 'australiaeast'", StringComparison.Ordinal);
        StringAssert.Contains(filter, "priceType eq 'Consumption'", StringComparison.Ordinal);
        Assert.AreEqual(Page2Url, handler.Requests[1].ToString().Replace("%27", "'", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task PriceList_Missing_ReturnsNull()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(string.Empty)));

        var price = await list.PriceAsync("Virtual Machines", "Standard_Nope", "Nope", "australiaeast");

        Assert.IsNull(price);
        Assert.AreEqual(2, handler.Requests.Count, "the lab region, then Global");
    }

    [TestMethod]
    public async Task PriceList_QuoteInValue_IsEscapedNotInjected()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(string.Empty)));

        await list.PriceAsync("Bad' or serviceName ne 'x", "sku", "meter", "australiaeast");

        var filter = Uri.UnescapeDataString(handler.Requests[0].Query);
        StringAssert.Contains(filter, "serviceName eq 'Bad'' or serviceName ne ''x'", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task PriceList_ByMeterId_FiltersOnMeterId()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(Item("0000-meter", "E1 LRS Disk", 0.7446m, unit: "1/Month"))));

        var price = await list.PriceByMeterIdAsync("0000-meter", "australiaeast");

        Assert.IsNotNull(price);
        Assert.AreEqual(0.7446m, price.UnitPriceNzd);
        var filter = Uri.UnescapeDataString(handler.Requests[0].Query);
        StringAssert.Contains(filter, "meterId eq '0000-meter'", StringComparison.Ordinal);
        StringAssert.Contains(filter, "armRegionName eq 'australiaeast'", StringComparison.Ordinal);
        StringAssert.Contains(handler.Requests[0].ToString(), "currencyCode='NZD'", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task PriceList_ItemNotInNzd_IsNotUsed()
    {
        var (list, _) = Make(_ => FakeHttpHandler.Json(Page(Item("m1", "B1s", 0.0160m, currency: "USD"))));

        Assert.IsNull(await list.PriceAsync("Virtual Machines", "Standard_B1s", "B1s", "australiaeast"));
    }

    [TestMethod]
    public async Task PriceList_OnlyConsumptionRowsCount()
    {
        var (list, _) = Make(_ => FakeHttpHandler.Json(Page(
            Item("m1", "B1s", 0.0100m, type: "DevTestConsumption") + "," + Item("m2", "B1s", 0.0200m, type: "Reservation"))));

        Assert.IsNull(await list.PriceAsync("Virtual Machines", "Standard_B1s", "B1s", "australiaeast"));
    }

    [TestMethod]
    public async Task PriceList_TieredMeter_ReturnsTheFirstTier_TierMinimumUnitsZero()
    {
        // The controller's rule for the cost gate: the row whose tierMinimumUnits is 0, wherever it sits in the list.
        var (list, _) = Make(_ => FakeHttpHandler.Json(Page(
            Item("m1", "Standard Memory Duration", 0.0005m, tier: 100000m) + ","
            + Item("m1", "Standard Memory Duration", 0.0002m, tier: 0m) + ","
            + Item("m1", "Standard Memory Duration", 0.0003m, tier: 50000m))));

        var price = await list.PriceAsync("Functions", "Flex", "Standard Memory Duration", "australiaeast");

        Assert.IsNotNull(price);
        Assert.AreEqual(0.0002m, price.UnitPriceNzd);
        Assert.AreEqual("m1", price.MeterId);
    }

    [TestMethod]
    public async Task PriceList_TieredMeter_NoTierZeroRow_UsesTheLowestTierPresent()
    {
        var (list, _) = Make(_ => FakeHttpHandler.Json(Page(
            Item("m1", "Meter", 0.0900m, tier: 1000m) + "," + Item("m1", "Meter", 0.0500m, tier: 10m) + "," + Item("m1", "Meter", 0.0100m, tier: 5000m))));

        var price = await list.PriceAsync("Svc", "Sku", "Meter", "australiaeast");

        Assert.IsNotNull(price);
        Assert.AreEqual(0.0500m, price.UnitPriceNzd);
    }

    [TestMethod]
    public async Task PriceList_PriceOnlyAsAGlobalRow_IsFoundByTryingTheRegionThenGlobal()
    {
        // Load Balancer and Private Link meters are listed under armRegionName 'Global', not under the lab's region.
        var (list, handler) = Make(request =>
            Uri.UnescapeDataString(request.RequestUri!.Query).Contains("armRegionName eq 'Global'", StringComparison.Ordinal)
                ? FakeHttpHandler.Json(Page(Item("27827eb0-7f60-4928-940b-f5fe15e7a4cb", "Standard Included LB Rules and Outbound Rules", 0.0456m, region: "Global")))
                : FakeHttpHandler.Json(Page(string.Empty)));

        var price = await list.PriceAsync("Load Balancer", "Standard", "Standard Included LB Rules and Outbound Rules", "australiaeast");

        Assert.IsNotNull(price);
        Assert.AreEqual(0.0456m, price.UnitPriceNzd);
        Assert.AreEqual(2, handler.Requests.Count, "the region first, then Global");
        StringAssert.Contains(Uri.UnescapeDataString(handler.Requests[0].Query), "armRegionName eq 'australiaeast'", StringComparison.Ordinal);
        StringAssert.Contains(Uri.UnescapeDataString(handler.Requests[1].Query), "armRegionName eq 'Global'", StringComparison.Ordinal);
        StringAssert.Contains(handler.Requests[1].ToString(), "currencyCode='NZD'", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task PriceList_ByMeterId_GlobalOnlyRow_IsFoundToo()
    {
        var (list, handler) = Make(request =>
            Uri.UnescapeDataString(request.RequestUri!.Query).Contains("armRegionName eq 'Global'", StringComparison.Ordinal)
                ? FakeHttpHandler.Json(Page(Item("e6ab7238-e433-4fe0-a2b2-2b2564df2cdb", "Standard Private Endpoint", 0.0182m, region: "Global")))
                : FakeHttpHandler.Json(Page(string.Empty)));

        var price = await list.PriceByMeterIdAsync("e6ab7238-e433-4fe0-a2b2-2b2564df2cdb", "australiaeast");

        Assert.IsNotNull(price);
        Assert.AreEqual(0.0182m, price.UnitPriceNzd);
        Assert.AreEqual(2, handler.Requests.Count);
    }

    [TestMethod]
    public async Task PriceList_RegionRowExists_GlobalIsNeverAsked()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(Item("m1", "B1s", 0.0241m))));

        Assert.IsNotNull(await list.PriceAsync("Virtual Machines", "Standard_B1s", "B1s", "australiaeast"));

        Assert.AreEqual(1, handler.Requests.Count);
    }

    [TestMethod]
    public async Task PriceList_AmbiguousInTheRegion_DoesNotFallBackToGlobal()
    {
        var (list, handler) = Make(request =>
            Uri.UnescapeDataString(request.RequestUri!.Query).Contains("armRegionName eq 'Global'", StringComparison.Ordinal)
                ? FakeHttpHandler.Json(Page(Item("m3", "E1 LRS Disk", 0.01m, region: "Global")))
                : FakeHttpHandler.Json(Page(Item("m1", "E1 LRS Disk", 0.7446m) + "," + Item("m2", "E1 LRS Disk", 0.0794m))));

        Assert.IsNull(await list.PriceAsync("Storage", "E1 LRS", "E1 LRS Disk", "australiaeast"));
        Assert.AreEqual(1, handler.Requests.Count, "two meters in the region is a refusal, not a reason to look elsewhere");
    }

    [TestMethod]
    public async Task PriceList_NotInTheRegionNorGlobal_IsNull_AfterBothAreAsked()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(string.Empty)));

        Assert.IsNull(await list.PriceAsync("Load Balancer", "Standard", "Nope", "australiaeast"));
        Assert.AreEqual(2, handler.Requests.Count);
    }

    [TestMethod]
    public async Task PriceList_AskingForGlobalItself_AsksOnce()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(string.Empty)));

        Assert.IsNull(await list.PriceAsync("Load Balancer", "Standard", "Nope", "Global"));
        Assert.AreEqual(1, handler.Requests.Count);
    }

    [TestMethod]
    public async Task PriceList_MoreThanOneMeter_IsAmbiguousSoNull()
    {
        var (list, _) = Make(_ => FakeHttpHandler.Json(Page(Item("m1", "E1 LRS Disk", 0.7446m) + "," + Item("m2", "E1 LRS Disk", 0.0794m))));

        Assert.IsNull(await list.PriceAsync("Storage", "E1 LRS", "E1 LRS Disk", "australiaeast"));
    }

    [TestMethod]
    public async Task PriceList_ServerError_Throws_NotNull()
    {
        var (list, _) = Make(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        // An outage is not "no such price" (null); it throws, and the caller treats both as "refuse the lab".
        await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => list.PriceAsync("Virtual Machines", "Standard_B1s", "B1s", "australiaeast"));
    }

    [TestMethod]
    public async Task PriceList_NextPageOnAnotherHost_IsNotFollowed()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(string.Empty, "https://evil.example.com/api/retail/prices?x=1")));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => list.PriceAsync("Virtual Machines", "Standard_B1s", "B1s", "australiaeast"));
        Assert.AreEqual(1, handler.Requests.Count);
    }

    [TestMethod]
    public async Task PriceList_EndlessPaging_StopsWithAnError()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(string.Empty, Page2Url)));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => list.PriceAsync("Virtual Machines", "Standard_B1s", "B1s", "australiaeast"));
        Assert.IsTrue(handler.Requests.Count <= 50);
    }

    [TestMethod]
    public async Task PriceList_BlankArguments_Refused()
    {
        var (list, handler) = Make(_ => FakeHttpHandler.Json(Page(string.Empty)));

        await Assert.ThrowsAsync<ArgumentException>(() => list.PriceAsync(" ", "sku", "meter", "australiaeast"));
        await Assert.ThrowsAsync<ArgumentException>(() => list.PriceByMeterIdAsync(string.Empty, "australiaeast"));
        Assert.AreEqual(0, handler.Requests.Count);
    }
}
