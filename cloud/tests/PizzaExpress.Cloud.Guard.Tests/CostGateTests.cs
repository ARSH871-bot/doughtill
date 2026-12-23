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
        StringAssert.Contains(decision.Message, "NZ$5.00", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CostGate_MonthToDatePlusEstimateOver10_Refused()
    {
        // Labs are within their own allowance, but the whole month (core + labs + everything) would pass NZ$10.
        var decision = CostGate.Check(Estimate(1.00m), monthToDateNzd: 9.50m, labSpentThisMonthNzd: 0.50m);

        Assert.AreEqual(CostOutcome.RefusedOverAllowance, decision.Outcome);
        StringAssert.Contains(decision.Message, "NZ$10.00", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CostGate_MissingPrice_Refused()
    {
        var estimate = new LabCostEstimate(0.10m, new[] { "Standard_B1s (Virtual Machines, Linux)" });

        var decision = CostGate.Check(estimate, monthToDateNzd: 0m, labSpentThisMonthNzd: 0m);

        Assert.AreEqual(CostOutcome.RefusedMissingPrice, decision.Outcome);
        Assert.IsFalse(decision.IsAllowed);
        StringAssert.Contains(decision.Message, "Standard_B1s", StringComparison.Ordinal);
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
    public void CostGate_NullMissingList_FailsClosed()
    {
        // An estimate that never filled in its list of missing prices (for example a half-deserialised one) is not trusted.
        var decision = CostGate.Check(new LabCostEstimate(0.10m, null!), monthToDateNzd: 0m, labSpentThisMonthNzd: 0m);

        Assert.AreEqual(CostOutcome.RefusedInvalidEstimate, decision.Outcome);
        Assert.IsFalse(decision.IsAllowed);
        Assert.IsFalse(string.IsNullOrWhiteSpace(decision.Message));
    }

    [TestMethod]
    public void CostGate_NegativeEstimate_Refused()
    {
        var decision = CostGate.Check(Estimate(-1m), monthToDateNzd: 0m, labSpentThisMonthNzd: 0m);

        Assert.AreEqual(CostOutcome.RefusedInvalidEstimate, decision.Outcome);
        Assert.IsFalse(decision.IsAllowed);
        Assert.IsFalse(string.IsNullOrWhiteSpace(decision.Message));
    }

    [TestMethod]
    public void CostGate_MonthToDateBelowLabSpend_UsesTheLargerOfTheTwo()
    {
        // Lagging or inconsistent data: month-to-date says 0 but labs already spent 3. The month cannot be less than labs.
        var decision = CostGate.Check(Estimate(1.00m), monthToDateNzd: 0m, labSpentThisMonthNzd: 3.00m);

        Assert.IsTrue(decision.IsAllowed);
        StringAssert.Contains(decision.Message, "NZ$4.00 of NZ$10.00", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CostGate_NegativeMonthToDateOrLabSpend_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CostGate.Check(Estimate(1m), -1m, 0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => CostGate.Check(Estimate(1m), 0m, -1m));
    }

    // ---- fix round 1 (M6): no new lab at or above the labs-off threshold ----

    [TestMethod]
    public void NewLab_JustBelowTheLabsOffThreshold_IsAllowed()
    {
        var decision = CostGate.CheckNewLab(Estimate(0.10m), monthToDateNzd: 5.99m, labSpentThisMonthNzd: 0m);

        Assert.AreEqual(CostOutcome.Allowed, decision.Outcome, decision.Message);
        Assert.IsTrue(decision.IsAllowed);
    }

    [TestMethod]
    [DataRow("6.00", "0")]
    [DataRow("6.01", "0")]
    [DataRow("9.00", "4.00")]   // CostGate.Check would allow this one (it lands exactly on the budget); a new lab must still be refused
    public void NewLab_AtOrAboveTheLabsOffThreshold_IsRefused_BecauseTheHourlyCheckWouldDeleteItAtOnce(string month, string labs)
    {
        var decision = CostGate.CheckNewLab(
            Estimate(0.10m),
            decimal.Parse(month, System.Globalization.CultureInfo.InvariantCulture),
            decimal.Parse(labs, System.Globalization.CultureInfo.InvariantCulture));

        Assert.AreEqual(CostOutcome.RefusedEmergencyThreshold, decision.Outcome);
        Assert.IsFalse(decision.IsAllowed);
        StringAssert.Contains(decision.Message, "60%", System.StringComparison.Ordinal);
        StringAssert.Contains(decision.Message, "delete", System.StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void NewLab_OtherRefusalsKeepTheirOwnOutcome()
    {
        Assert.AreEqual(
            CostOutcome.RefusedMissingPrice,
            CostGate.CheckNewLab(new LabCostEstimate(0m, new[] { "VM" }), 7m, 0m).Outcome);
        Assert.AreEqual(CostOutcome.RefusedOverAllowance, CostGate.CheckNewLab(Estimate(1.00m), 4.50m, 4.50m).Outcome);
        Assert.AreEqual(CostOutcome.RefusedOverAllowance, CostGate.CheckNewLab(Estimate(0.01m), 10.50m, 0m).Outcome);
    }

    [TestMethod]
    public void Check_ItselfIsUnchanged_ItStillAllowsLandingOnTheBudget()
    {
        Assert.AreEqual(CostOutcome.Allowed, CostGate.Check(Estimate(1.00m), 9.00m, 4.00m).Outcome);
    }
}
