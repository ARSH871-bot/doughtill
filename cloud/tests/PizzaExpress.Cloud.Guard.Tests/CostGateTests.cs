using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PizzaExpress.Cloud.Guard.Tests;

[TestClass]
public class CostGateTests
{
    private static LabCostEstimate Estimate(decimal total) => new(total, Array.Empty<string>());

    [TestMethod]
    public void CostGate_FitsAllowance_Allowed()
    {
        var decision = CostGate.Check(Estimate(1.00m), monthToDateNzd: 2.00m, labSpentThisMonthNzd: 1.00m);

        Assert.AreEqual(CostOutcome.Allowed, decision.Outcome);
        Assert.IsTrue(decision.IsAllowed);
        Assert.IsFalse(string.IsNullOrWhiteSpace(decision.Message));
    }

    [TestMethod]
    public void CostGate_ExactlyAtAllowanceAndBudget_Allowed()
    {
        // 4.00 + 1.00 = 5.00 (the lab allowance); 9.00 + 1.00 = 10.00 (the monthly budget). Equal is not over.
        var decision = CostGate.Check(Estimate(1.00m), monthToDateNzd: 9.00m, labSpentThisMonthNzd: 4.00m);

        Assert.AreEqual(CostOutcome.Allowed, decision.Outcome);
    }

    [TestMethod]
    public void CostGate_OverAllowance_Refused()
    {
        var decision = CostGate.Check(Estimate(1.00m), monthToDateNzd: 4.20m, labSpentThisMonthNzd: 4.20m);

        Assert.AreEqual(CostOutcome.RefusedOverAllowance, decision.Outcome);
        Assert.IsFalse(decision.IsAllowed);
        StringAssert.Contains(decision.Message, "NZ$5.00");
    }

    [TestMethod]
    public void CostGate_MonthToDatePlusEstimateOver10_Refused()
    {
        // Labs are within their own allowance, but the whole month (core + labs + everything) would pass NZ$10.
        var decision = CostGate.Check(Estimate(1.00m), monthToDateNzd: 9.50m, labSpentThisMonthNzd: 0.50m);

        Assert.AreEqual(CostOutcome.RefusedOverAllowance, decision.Outcome);
        StringAssert.Contains(decision.Message, "NZ$10.00");
    }

    [TestMethod]
    public void CostGate_MissingPrice_Refused()
    {
        var estimate = new LabCostEstimate(0.10m, new[] { "Standard_B1s (Virtual Machines, Linux)" });

        var decision = CostGate.Check(estimate, monthToDateNzd: 0m, labSpentThisMonthNzd: 0m);

        Assert.AreEqual(CostOutcome.RefusedMissingPrice, decision.Outcome);
        Assert.IsFalse(decision.IsAllowed);
        StringAssert.Contains(decision.Message, "Standard_B1s");
    }

    [TestMethod]
    public void CostGate_MissingPriceWinsOverEverythingElse()
    {
        var estimate = new LabCostEstimate(50m, new[] { "unknown meter" });

        Assert.AreEqual(CostOutcome.RefusedMissingPrice, CostGate.Check(estimate, 99m, 99m).Outcome);
    }

    [TestMethod]
    public void CostGate_ZeroCostLab_Allowed()
    {
        Assert.AreEqual(CostOutcome.Allowed, CostGate.Check(Estimate(0m), 0m, 0m).Outcome);
    }

    [TestMethod]
    public void CostGate_AlreadyOverBeforeStarting_Refused()
    {
        Assert.AreEqual(CostOutcome.RefusedOverAllowance, CostGate.Check(Estimate(0.01m), 10.50m, 0m).Outcome);
    }

    [TestMethod]
    public void CostGate_NegativeInputs_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CostGate.Check(Estimate(-1m), 0m, 0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => CostGate.Check(Estimate(1m), -1m, 0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => CostGate.Check(Estimate(1m), 0m, -1m));
    }
}
