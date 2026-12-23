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
        IReadOnlyList<string>? notes = null,
        string? topUnavailable = null,
        string? foreignUnavailable = null,
        string? labsUnknown = null,
        string? heartbeatsUnavailable = null,
        IReadOnlyList<RunningLab>? labs = null,
        IReadOnlyList<ForeignGroup>? foreign = null) =>
        new(
            NowUtc: NzLocal(2026, 12, 22, 20, 0),
            RunningLabs: labs ?? Array.Empty<RunningLab>(),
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
            ForeignGroups: foreign ?? Array.Empty<ForeignGroup>())
        {
            TopCostItemsUnavailableReason = topUnavailable,
            ForeignGroupsUnavailableReason = foreignUnavailable,
            RunningLabsUnknownReason = labsUnknown,
            HeartbeatsUnavailableReason = heartbeatsUnavailable,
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

    // ---- fix round 1 (I3): every source that could not be read says so; "none" is only for a source that was read and is empty ----

    [TestMethod]
    public void Summary_TopCostItemsUnavailable_SaysUnavailable_WithTheReason_AndAnAttentionLine()
    {
        var text = Summary.Build(Input(topUnavailable: "The cost data has no meter column."));

        StringAssert.Contains(text, "Biggest costs this month: UNAVAILABLE - The cost data has no meter column.", StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
        Assert.DoesNotContain("nothing billed yet", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_ForeignGroupsUnavailable_SaysNotChecked_NotSilence()
    {
        var text = Summary.Build(Input(foreignUnavailable: "No permission to list the groups"));

        StringAssert.Contains(text, "Other resource groups: NOT CHECKED - No permission to list the groups", StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_ForeignGroupsRead_AndNone_StaysQuiet()
    {
        var text = Summary.Build(Input());

        Assert.DoesNotContain("Other resource groups", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_RunningLabsUnknown_IsNotSaidToBeNoLabs()
    {
        var text = Summary.Build(Input(labsUnknown: "The resource group list could not be read: HTTP 403"));

        StringAssert.Contains(text, "Running labs: UNKNOWN - The resource group list could not be read: HTTP 403", StringComparison.Ordinal);
        Assert.DoesNotContain("No labs are running", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Running labs: 0", text, StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_HeartbeatsUnavailable_IsNotReportedAsNeverRun()
    {
        var text = Summary.Build(Input(heartbeatsUnavailable: "The table could not be read"));

        StringAssert.Contains(text, "Reaper heartbeats: NOT CHECKED - The table could not be read", StringComparison.Ordinal);
        Assert.DoesNotContain("NO HEARTBEAT RECORD", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NEVER RUN", text, StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_RunningLab_WithUnknownCost_SaysUnknown_AndAnUnestimatedLabIsMarked()
    {
        var labs = new[]
        {
            new RunningLab("rg-pe-lab-a", NzLocal(2026, 12, 22, 21, 0), null),
            new RunningLab("rg-pe-lab-b", NzLocal(2026, 12, 22, 21, 0), 0.10m) { Unestimated = true },
        };

        var text = Summary.Build(Input(labs: labs));

        StringAssert.Contains(text, "rg-pe-lab-a expires", StringComparison.Ordinal);
        StringAssert.Contains(text, "cost so far unknown", StringComparison.Ordinal);
        StringAssert.Contains(text, "UNESTIMATED", StringComparison.Ordinal);
        Assert.AreEqual(1, text.Split("UNESTIMATED").Length - 1, "only the lab started with --manual is marked");
    }

    [TestMethod]
    public void Summary_UnavailableReasons_AreRedacted()
    {
        var text = Summary.Build(Input(
            topUnavailable: "denied for someone@example.com",
            foreignUnavailable: "denied for someone@example.com",
            labsUnknown: "denied for someone@example.com",
            heartbeatsUnavailable: "denied for someone@example.com"));

        Assert.DoesNotContain("someone@example.com", text, StringComparison.Ordinal);
    }
}
