using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

[TestClass]
public class DefenderPlansTests
{
    private sealed class FakePricingApi : IDefenderPricingApi
    {
        public List<DefenderPricing> Rows { get; } = new();

        public Exception? Failure { get; set; }

        public Task<IReadOnlyList<DefenderPricing>> ListPricingsAsync(CancellationToken cancellationToken) =>
            Failure is not null ? throw Failure : Task.FromResult<IReadOnlyList<DefenderPricing>>(Rows);
    }

    [TestMethod]
    public async Task PaidPlans_ReportsStandardTierOnly_WithSubPlan_Sorted()
    {
        var api = new FakePricingApi();
        api.Rows.Add(new DefenderPricing("VirtualMachines", "Standard", "P2"));
        api.Rows.Add(new DefenderPricing("CloudPosture", "Free", null));
        api.Rows.Add(new DefenderPricing("Arm", "standard", null));
        api.Rows.Add(new DefenderPricing("SqlServers", "Free", null));

        var reading = await new DefenderPlans(api).PaidPlansOnAsync();

        Assert.IsTrue(reading.IsAvailable);
        CollectionAssert.AreEqual(new[] { "Arm", "VirtualMachines (P2)" }, reading.Value.ToArray());
    }

    [TestMethod]
    public async Task PaidPlans_AllFree_IsAnAvailableEmptyList()
    {
        var api = new FakePricingApi();
        api.Rows.Add(new DefenderPricing("CloudPosture", "Free", null));
        api.Rows.Add(new DefenderPricing("VirtualMachines", "FREE", null));

        var reading = await new DefenderPlans(api).PaidPlansOnAsync();

        Assert.IsTrue(reading.IsAvailable);
        Assert.AreEqual(0, reading.Value.Count);
    }

    [TestMethod]
    public async Task PaidPlans_UnknownOrMissingTier_IsFlaggedNotAssumedFree()
    {
        var api = new FakePricingApi();
        api.Rows.Add(new DefenderPricing("Containers", null, null));
        api.Rows.Add(new DefenderPricing("KeyVaults", "Premium", null));

        var reading = await new DefenderPlans(api).PaidPlansOnAsync();

        Assert.AreEqual(2, reading.Value.Count);
        StringAssert.Contains(reading.Value[0], "Containers", StringComparison.Ordinal);
        StringAssert.Contains(reading.Value[0], "tier unknown", StringComparison.Ordinal);
        StringAssert.Contains(reading.Value[1], "Premium", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task PaidPlans_NoRowsAtAll_IsUnavailable_NotNonePaid()
    {
        var reading = await new DefenderPlans(new FakePricingApi()).PaidPlansOnAsync();

        Assert.IsFalse(reading.IsAvailable);
    }

    [TestMethod]
    public async Task PaidPlans_AzureRefuses_IsUnavailableWithStatus()
    {
        var api = new FakePricingApi { Failure = new RequestFailedException(403, "no access") };

        var reading = await new DefenderPlans(api).PaidPlansOnAsync();

        Assert.IsFalse(reading.IsAvailable);
        StringAssert.Contains(reading.UnavailableReason!, "403", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Constructor_NullApi_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new DefenderPlans(null!));
}
