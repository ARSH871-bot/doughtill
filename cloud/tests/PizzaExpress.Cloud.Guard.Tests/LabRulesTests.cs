using Microsoft.VisualStudio.TestTools.UnitTesting;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests;

[TestClass]
public class LabRulesTests
{
    private static readonly string Past = Utc(Now.AddMinutes(-1));
    private static readonly string Future = Utc(Now.AddHours(1));

    // ---- Classify: the exact lab -------------------------------------------------------------------

    [TestMethod]
    public void Classify_ExactLab_Expired()
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", Past), Now, out var reason);

        Assert.AreEqual(LabVerdict.LabExpired, verdict);
        Assert.IsFalse(string.IsNullOrWhiteSpace(reason));
    }

    [TestMethod]
    public void Classify_ExactLab_Active()
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", Future), Now, out var reason);

        Assert.AreEqual(LabVerdict.LabActive, verdict);
        Assert.IsFalse(string.IsNullOrWhiteSpace(reason));
    }

    [TestMethod]
    public void Classify_ExpiresExactlyNow_Expired()
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", Utc(Now)), Now, out _);

        Assert.AreEqual(LabVerdict.LabExpired, verdict);
    }

    [TestMethod]
    public void Classify_OneSecondBeforeExpiry_Active()
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", Utc(Now.AddSeconds(1))), Now, out _);

        Assert.AreEqual(LabVerdict.LabActive, verdict);
    }

    [TestMethod]
    public void Classify_ExpiresWithFractionalSeconds_Parsed()
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", "2026-12-22T02:59:59.5000000Z"), Now, out _);

        Assert.AreEqual(LabVerdict.LabExpired, verdict);
    }

    // ---- Classify: things that are not ours --------------------------------------------------------

    [TestMethod]
    [DataRow("rg-pe-lab")]
    [DataRow("rg-pe-labs-demo")]
    [DataRow("rg-pe-lab_demo")]
    [DataRow("xrg-pe-lab-demo")]
    [DataRow("rg-pe-core-lab-demo")]
    public void Classify_NoDashPrefix_NotOurs(string name)
    {
        // Full, expired lab tags - only the name is wrong, so it must never be treated as a lab.
        var verdict = LabRules.Classify(Lab(name, Past), Now, out var reason);

        Assert.AreEqual(LabVerdict.NotOurs, verdict);
        Assert.IsFalse(string.IsNullOrWhiteSpace(reason));
    }

    [TestMethod]
    public void Classify_OtherProject_NotOurs()
    {
        var other = Rg("rg-pe-lab-demo", ("project", "someone-elses"), ("tier", "lab"), ("expires", Past));

        Assert.AreEqual(LabVerdict.NotOurs, LabRules.Classify(other, Now, out _));
    }

    [TestMethod]
    public void Classify_UntaggedGroup_NotOurs()
    {
        Assert.AreEqual(LabVerdict.NotOurs, LabRules.Classify(Rg("rg-something"), Now, out _));
    }

    // ---- Classify: look-alikes that must be reported, never deleted --------------------------------

    [TestMethod]
    public void Classify_PrefixButMissingProjectTag_Malformed()
    {
        var rg = Rg("rg-pe-lab-demo", ("tier", "lab"), ("expires", Past));

        var verdict = LabRules.Classify(rg, Now, out var reason);

        Assert.AreEqual(LabVerdict.Malformed, verdict);
        StringAssert.Contains(reason, "project", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Classify_PrefixButNoTagsAtAll_Malformed()
    {
        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(Rg("rg-pe-lab-demo"), Now, out _));
    }

    [TestMethod]
    [DataRow("Project", "pizza-express", "tier", "lab", "expires")]
    [DataRow("PROJECT", "pizza-express", "tier", "lab", "expires")]
    [DataRow("project", "Pizza-Express", "tier", "lab", "expires")]
    [DataRow("project", "PIZZA-EXPRESS", "tier", "lab", "expires")]
    [DataRow("project", "pizza-express", "Tier", "lab", "expires")]
    [DataRow("project", "pizza-express", "tier", "LAB", "expires")]
    [DataRow("project", "pizza-express", "tier", "Lab", "expires")]
    [DataRow("project", "pizza-express", "tier", "lab", "Expires")]
    [DataRow("project", "pizza-express", "tier", "lab", "EXPIRES")]
    public void Classify_TagCaseDiffers_Malformed(string projectKey, string projectValue, string tierKey, string tierValue, string expiresKey)
    {
        var rg = Rg("rg-pe-lab-demo", (projectKey, projectValue), (tierKey, tierValue), (expiresKey, Past));

        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(rg, Now, out _));
    }

    [TestMethod]
    public void Classify_PrefixWithDifferentCase_Malformed()
    {
        var verdict = LabRules.Classify(Lab("RG-PE-LAB-demo", Past), Now, out _);

        Assert.AreEqual(LabVerdict.Malformed, verdict);
    }

    [TestMethod]
    public void Classify_PrefixOnlyWithNoLabName_Malformed()
    {
        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(Lab("rg-pe-lab-", Past), Now, out _));
    }

    [TestMethod]
    [DataRow("2026-12-22T01:00:00+13:00")] // New Zealand local time with an offset (already past, but not UTC)
    [DataRow("2026-12-22T01:00:00+00:00")] // UTC written as an offset, not the Z form
    [DataRow("2026-12-22T01:00:00")]       // no zone at all
    [DataRow("2026-12-22T01:00:00z")]      // lowercase z
    [DataRow("2026-12-22 01:00:00Z")]      // space instead of T
    [DataRow("2026-12-22T14:00:00+13:00Z")]
    public void Classify_ExpiresWithOffset_Malformed(string expires)
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", expires), Now, out var reason);

        Assert.AreEqual(LabVerdict.Malformed, verdict);
        StringAssert.Contains(reason, "expires", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("tomorrow")]
    [DataRow("Z")]
    [DataRow("2026-13-45T99:00:00Z")]
    [DataRow("2026-12-22Z")]
    [DataRow("1766368800")]
    public void Classify_ExpiresUnparseable_Malformed(string expires)
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", expires), Now, out _);

        Assert.AreEqual(LabVerdict.Malformed, verdict);
    }

    [TestMethod]
    public void Classify_ExpiresMissing_Malformed()
    {
        var rg = Rg("rg-pe-lab-demo", ("project", "pizza-express"), ("tier", "lab"));

        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(rg, Now, out _));
    }

    [TestMethod]
    [DataRow("core")]
    [DataRow("guard")]
    [DataRow("")]
    [DataRow("prod")]
    public void Classify_CoreTierWithLabPrefix_Malformed(string tier)
    {
        var rg = Rg("rg-pe-lab-demo", ("project", "pizza-express"), ("tier", tier), ("expires", Past));

        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(rg, Now, out _));
    }

    [TestMethod]
    public void Classify_PrefixButMissingTier_Malformed()
    {
        var rg = Rg("rg-pe-lab-demo", ("project", "pizza-express"), ("expires", Past));

        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(rg, Now, out _));
    }

    // ---- Classify: the project's own permanent groups ----------------------------------------------

    [TestMethod]
    public void Classify_CoreGroup_Core()
    {
        var rg = Rg("rg-pe-core", ("project", "pizza-express"), ("tier", "core"));

        Assert.AreEqual(LabVerdict.Core, LabRules.Classify(rg, Now, out _));
    }

    [TestMethod]
    public void Classify_GuardGroup_Guard()
    {
        var rg = Rg("rg-pe-guard", ("project", "pizza-express"), ("tier", "guard"));

        Assert.AreEqual(LabVerdict.Guard, LabRules.Classify(rg, Now, out _));
    }

    // ---- Plan ---------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_DeletesOnlyExpiredLabs_ReportsMalformed()
    {
        var groups = new[]
        {
            Lab("rg-pe-lab-old", Past),
            Lab("rg-pe-lab-new", Future),
            Rg("rg-pe-lab-notalab", ("project", "pizza-express"), ("tier", "core"), ("expires", Past)),
            Lab("rg-pe-lab", Past),                              // look-alike without the dash
            Lab("rg-pe-lab-offset", "2026-12-22T01:00:00+13:00"),
            Rg("rg-pe-core", ("project", "pizza-express"), ("tier", "core")),
            Rg("rg-pe-guard", ("project", "pizza-express"), ("tier", "guard")),
            Rg("rg-someone-else", ("project", "other")),
            Rg("rg-untagged"),
        };

        var plan = LabRules.Plan(groups, Now);

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old" }, plan.Delete.ToArray());
        CollectionAssert.AreEquivalent(
            new[] { "rg-pe-lab-notalab", "rg-pe-lab", "rg-pe-lab-offset" },
            plan.Report.Select(r => r.Name).ToArray());
        Assert.IsTrue(plan.Report.All(r => !string.IsNullOrWhiteSpace(r.Reason)));
    }

    [TestMethod]
    public void Plan_NothingToDo_IsEmpty()
    {
        var plan = LabRules.Plan(new[] { Lab("rg-pe-lab-new", Future) }, Now);

        Assert.AreEqual(0, plan.Delete.Count);
        Assert.AreEqual(0, plan.Report.Count);
    }

    [TestMethod]
    public void Plan_EmptyInput_IsEmpty()
    {
        var plan = LabRules.Plan(Array.Empty<ResourceGroupInfo>(), Now);

        Assert.AreEqual(0, plan.Delete.Count);
        Assert.AreEqual(0, plan.Report.Count);
    }

    [TestMethod]
    public void Plan_NeverDeletesAnythingWithoutLabPrefixAndProjectTag()
    {
        var groups = new[]
        {
            Rg("rg-a", ("project", "pizza-express"), ("tier", "lab"), ("expires", Past)),
            Rg("rg-pe-lab-b", ("tier", "lab"), ("expires", Past)),
            Rg("rg-pe-lab-c", ("project", "other"), ("tier", "lab"), ("expires", Past)),
        };

        Assert.AreEqual(0, LabRules.Plan(groups, Now).Delete.Count);
    }

    // ---- ExpiryFor ---------------------------------------------------------------------------------

    [TestMethod]
    public void ExpiryFor_Default2h()
    {
        var local = new DateTimeOffset(2026, 12, 22, 16, 0, 0, TimeSpan.FromHours(13));

        var expiry = LabRules.ExpiryFor(local, GuardSettings.DefaultLabLength);

        Assert.AreEqual(local.AddHours(2), expiry);
        Assert.AreEqual(TimeSpan.Zero, expiry.Offset);
    }

    [TestMethod]
    public void ExpiryFor_Exactly8h_Allowed()
    {
        Assert.AreEqual(Now.AddHours(8), LabRules.ExpiryFor(Now, TimeSpan.FromHours(8)));
    }

    [TestMethod]
    public void ExpiryFor_Over8h_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LabRules.ExpiryFor(Now, TimeSpan.FromHours(8) + TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => LabRules.ExpiryFor(Now, TimeSpan.FromHours(9)));
    }

    [TestMethod]
    public void ExpiryFor_ZeroOrNegative_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LabRules.ExpiryFor(Now, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => LabRules.ExpiryFor(Now, TimeSpan.FromMinutes(-5)));
    }

    [TestMethod]
    public void ExpiryFor_DropsSubSecondTicks_SoItRoundTripsThroughTheTag()
    {
        var withFraction = Now.AddTicks(1234567);

        var expiry = LabRules.ExpiryFor(withFraction, TimeSpan.FromHours(1));

        Assert.AreEqual(0, expiry.Ticks % TimeSpan.TicksPerSecond);
    }

    [TestMethod]
    public void FormatExpires_EndsInZ_AndRoundTripsThroughClassify()
    {
        var expiry = LabRules.ExpiryFor(Now, TimeSpan.FromHours(2));
        var tag = LabRules.FormatExpires(expiry);

        Assert.IsTrue(tag.EndsWith('Z'), tag);
        Assert.AreEqual("2026-12-22T05:00:00Z", tag);
        Assert.AreEqual(LabVerdict.LabActive, LabRules.Classify(Lab("rg-pe-lab-demo", tag), Now, out _));
        Assert.AreEqual(LabVerdict.LabExpired, LabRules.Classify(Lab("rg-pe-lab-demo", tag), Now.AddHours(2), out _));
    }

    [TestMethod]
    public void Constants_AreTheDesignValues()
    {
        Assert.AreEqual("rg-pe-lab-", GuardSettings.LabPrefix);
        Assert.AreEqual("project", GuardSettings.ProjectTagKey);
        Assert.AreEqual("pizza-express", GuardSettings.ProjectTagValue);
        Assert.AreEqual("tier", GuardSettings.TierTagKey);
        Assert.AreEqual("core", GuardSettings.TierCore);
        Assert.AreEqual("guard", GuardSettings.TierGuard);
        Assert.AreEqual("lab", GuardSettings.TierLab);
        Assert.AreEqual("expires", GuardSettings.ExpiresTagKey);
        Assert.AreEqual(TimeSpan.FromHours(2), GuardSettings.DefaultLabLength);
        Assert.AreEqual(TimeSpan.FromHours(8), GuardSettings.MaxLabLength);
        Assert.AreEqual(TimeSpan.FromMinutes(15), GuardSettings.ReaperAInterval);
        Assert.AreEqual(TimeSpan.FromHours(1), GuardSettings.ReaperBInterval);
        Assert.AreEqual(TimeSpan.FromHours(2), GuardSettings.HeartbeatStaleAfter);
        Assert.AreEqual("Pacific/Auckland", GuardSettings.SummaryTimeZoneId);
        Assert.AreEqual(20, GuardSettings.SummaryHourLocal);
        Assert.AreEqual(10m, GuardSettings.MonthlyBudgetNzd);
        CollectionAssert.AreEqual(new[] { 25, 50, 75, 90 }, GuardSettings.ActualAlertPercents.ToArray());
        Assert.AreEqual(100, GuardSettings.ForecastAlertPercent);
        Assert.AreEqual(60, GuardSettings.EmergencyLabsOffPercent);
        Assert.AreEqual(80, GuardSettings.EmergencyCoreOffPercent);
        Assert.AreEqual(5m, GuardSettings.LabAllowanceNzd);
        Assert.AreEqual("australiaeast", GuardSettings.Region);
        Assert.AreEqual("NZD", GuardSettings.Currency);
    }
}
