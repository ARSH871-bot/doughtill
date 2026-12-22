using Microsoft.VisualStudio.TestTools.UnitTesting;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests;

/// <summary>
/// The daily summary must say "not known" when a source could not be read, never print 0 or "none" (ruling R-C7/R-C10):
/// an outage in cost data, in the Defender check or in the alert-rule count is itself something the owner must see.
/// </summary>
[TestClass]
public class SummaryDataGapTests
{
    private static SummaryInput Input(
        decimal monthToDate = 2.10m,
        decimal forecast = 6.00m,
        string? costUnavailable = null,
        string? defenderUnavailable = null,
        string? alertRulesUnavailable = null,
        IReadOnlyList<CostItem>? top = null,
        IReadOnlyList<string>? notes = null) =>
        new(
            NowUtc: NzLocal(2026, 12, 22, 20, 0),
            RunningLabs: Array.Empty<RunningLab>(),
            MonthToDateNzd: monthToDate,
            ForecastNzd: forecast,
            Heartbeats: new[]
            {
                new ReaperHeartbeat("Reaper A", NzLocal(2026, 12, 22, 19, 50)),
                new ReaperHeartbeat("Reaper B", NzLocal(2026, 12, 22, 19, 5)),
            },
            PaidDefenderPlans: Array.Empty<string>(),
            AlertRuleCount: 7,
            MalformedGroups: Array.Empty<(string Name, string Reason)>(),
            ForeignGroups: Array.Empty<ForeignGroup>())
        {
            CostUnavailableReason = costUnavailable,
            DefenderUnavailableReason = defenderUnavailable,
            AlertRulesUnavailableReason = alertRulesUnavailable,
            TopCostItems = top,
            Notes = notes,
        };

    [TestMethod]
    public void Summary_CostUnavailable_SaysUnavailable_NotZero()
    {
        var text = Summary.Build(Input(monthToDate: 0m, forecast: 0m, costUnavailable: "Cost Management has no cost rows yet"));

        StringAssert.Contains(text, "Month to date: UNAVAILABLE", StringComparison.Ordinal);
        StringAssert.Contains(text, "Cost Management has no cost rows yet", StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
        Assert.DoesNotContain("NZ$0.00 of", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Forecast for the month: NZ$0.00", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_CostAvailable_HasNoUnavailableWording()
    {
        var text = Summary.Build(Input());

        Assert.DoesNotContain("UNAVAILABLE", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ATTENTION", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_DefenderUnavailable_IsNotReportedAsNoPaidPlans()
    {
        var text = Summary.Build(Input(defenderUnavailable: "No permission to read Defender pricing"));

        StringAssert.Contains(text, "Defender for Cloud: NOT CHECKED", StringComparison.Ordinal);
        Assert.DoesNotContain("no paid plans on", text, StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_AlertRulesUnavailable_IsNotReportedAsACount()
    {
        var text = Summary.Build(Input(alertRulesUnavailable: "could not list alert rules"));

        StringAssert.Contains(text, "Alert rules: NOT COUNTED", StringComparison.Ordinal);
        Assert.DoesNotContain("Alert rules: 7", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_TopCostItems_AreListedLargestFirst()
    {
        var text = Summary.Build(Input(top: new[]
        {
            new CostItem("Log Analytics / Data Ingestion", 1.25m),
            new CostItem("Storage / LRS Data Stored", 0.10m),
        }));

        StringAssert.Contains(text, "Biggest costs this month", StringComparison.Ordinal);
        StringAssert.Contains(text, "Log Analytics / Data Ingestion: NZ$1.25", StringComparison.Ordinal);
        StringAssert.Contains(text, "Storage / LRS Data Stored: NZ$0.10", StringComparison.Ordinal);
        Assert.IsLessThan(
            text.IndexOf("Storage / LRS", StringComparison.Ordinal),
            text.IndexOf("Log Analytics / Data", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Summary_TopCostItemsEmpty_SaysNothingBilledYet()
    {
        var text = Summary.Build(Input(top: Array.Empty<CostItem>()));

        StringAssert.Contains(text, "Biggest costs this month", StringComparison.Ordinal);
        StringAssert.Contains(text, "nothing billed yet", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_TopCostItemsNotRead_HasNoSection()
    {
        var text = Summary.Build(Input(top: null));

        Assert.DoesNotContain("Biggest costs", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_Notes_AppearAsAttention_AndAreRedacted()
    {
        var text = Summary.Build(Input(notes: new[] { "The resource group list could not be read: AuthorizationFailed for someone@example.com" }));

        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
        StringAssert.Contains(text, "could not be read", StringComparison.Ordinal);
        Assert.DoesNotContain("someone@example.com", text, StringComparison.Ordinal);
    }
}
