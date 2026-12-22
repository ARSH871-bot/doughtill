using Microsoft.VisualStudio.TestTools.UnitTesting;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests;

/// <summary>Fix round 1: far-future expiry (I1), whole-name validation (M1), duplicate groups (M7) and pinned edge cases (M8).</summary>
[TestClass]
public class LabRulesHardeningTests
{
    private static readonly string Past = Utc(Now.AddMinutes(-1));

    // ---- I1: an expires time far in the future must be reported, never silently ignored ---------------

    [TestMethod]
    [DataRow("9999-12-31T23:59:59Z")]
    [DataRow("2099-01-01T00:00:00Z")]
    [DataRow("2062-12-22T03:00:00Z")]
    public void Classify_ExpiresFarInTheFuture_Malformed(string expires)
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", expires), Now, out var reason);

        Assert.AreEqual(LabVerdict.Malformed, verdict);
        StringAssert.Contains(reason, "maximum", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Classify_ExpiresMoreThanMaxPlusSkew_Malformed()
    {
        // now + 8 h + 6 min is past the 8 h maximum and the 5 minute clock-skew allowance.
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", Utc(Now.AddHours(8).AddMinutes(6))), Now, out _);

        Assert.AreEqual(LabVerdict.Malformed, verdict);
    }

    [TestMethod]
    public void Classify_ExpiresExactlyMax_Active()
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-demo", Utc(Now.AddHours(8))), Now, out _);

        Assert.AreEqual(LabVerdict.LabActive, verdict);
    }

    [TestMethod]
    public void Classify_ExpiresAtMaxPlusSkewBoundary_ActiveThenMalformed()
    {
        var edge = Now.AddHours(8).AddMinutes(5);

        Assert.AreEqual(LabVerdict.LabActive, LabRules.Classify(Lab("rg-pe-lab-demo", Utc(edge)), Now, out _));
        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(Lab("rg-pe-lab-demo", Utc(edge.AddSeconds(1))), Now, out _));
    }

    [TestMethod]
    public void Plan_FarFutureExpiry_IsReportedAndNeverDeleted()
    {
        var plan = LabRules.Plan(new[] { Lab("rg-pe-lab-forever", "9999-12-31T23:59:59Z") }, Now);

        Assert.AreEqual(0, plan.Delete.Count);
        Assert.AreEqual(1, plan.Report.Count);
        Assert.AreEqual("rg-pe-lab-forever", plan.Report[0].Name);
    }

    // ---- M1: the whole name is validated, not just the prefix ------------------------------------------

    [TestMethod]
    [DataRow("rg-pe-lab-demo ")]            // trailing space
    [DataRow("rg-pe-lab- demo")]            // leading space after the prefix
    [DataRow("rg-pe-lab-de mo")]            // inner space
    [DataRow("rg-pe-lab-Demo")]             // upper case
    [DataRow("rg-pe-lab-demo-")]            // trailing dash
    [DataRow("rg-pe-lab--demo")]            // leading dash after the prefix
    [DataRow("rg-pe-lab-de_mo")]            // underscore
    [DataRow("rg-pe-lab-demo.x")]           // dot
    [DataRow("rg-pe-lab-d\u00e9mo")]        // non-ASCII letter
    [DataRow("rg-pe-lab-demo\n")]           // trailing newline
    [DataRow("rg-pe-lab-demo\0")]           // NUL
    public void Classify_BadCharactersAfterPrefix_Malformed(string name)
    {
        var verdict = LabRules.Classify(Lab(name, Past), Now, out var reason);

        Assert.AreEqual(LabVerdict.Malformed, verdict);
        Assert.IsFalse(string.IsNullOrWhiteSpace(reason));
    }

    [TestMethod]
    public void Classify_LabNameTooLong_Malformed()
    {
        var verdict = LabRules.Classify(Lab("rg-pe-lab-" + new string('a', 51), Past), Now, out _);

        Assert.AreEqual(LabVerdict.Malformed, verdict);
    }

    [TestMethod]
    [DataRow("a")]
    [DataRow("demo")]
    [DataRow("demo-2")]
    [DataRow("0")]
    [DataRow("a-b-c-1-2-3")]
    public void Classify_ValidLabNames_AreLabs(string suffix)
    {
        Assert.AreEqual(LabVerdict.LabExpired, LabRules.Classify(Lab("rg-pe-lab-" + suffix, Past), Now, out _));
    }

    [TestMethod]
    public void Classify_LabNameExactly50Characters_IsALab()
    {
        var name = "rg-pe-lab-" + new string('a', 50);

        Assert.AreEqual(LabVerdict.LabExpired, LabRules.Classify(Lab(name, Past), Now, out _));
    }

    [TestMethod]
    public void Plan_BadlyNamedGroups_NeverInDelete_ButReported()
    {
        var groups = new[]
        {
            Lab("rg-pe-lab-demo ", Past),
            Lab("rg-pe-lab-Demo", Past),
            Lab("rg-pe-lab-demo-", Past),
        };

        var plan = LabRules.Plan(groups, Now);

        Assert.AreEqual(0, plan.Delete.Count);
        Assert.AreEqual(3, plan.Report.Count);
    }

    [TestMethod]
    public void Plan_LeadingSpaceLookAlike_IsReported()
    {
        // No project tag at all, so only the name can reveal it: a leading space must not hide a lab-like group.
        var plan = LabRules.Plan(new[] { Rg(" rg-pe-lab-demo", ("tier", "lab")) }, Now);

        Assert.AreEqual(0, plan.Delete.Count);
        Assert.AreEqual(1, plan.Report.Count);
    }

    // ---- M7: one group is deleted once; conflicting duplicates are never deleted -----------------------

    [TestMethod]
    public void Plan_DuplicateExpiredLab_ListedOnce()
    {
        var plan = LabRules.Plan(new[] { Lab("rg-pe-lab-old", Past), Lab("rg-pe-lab-old", Past) }, Now);

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old" }, plan.Delete.ToArray());
    }

    [TestMethod]
    public void Plan_SameNameInAnotherCaseThatFailsACheck_IsNotDeleted()
    {
        // Azure resource group names are case-insensitive, so "rg-pe-lab-OLD" is the same group as "rg-pe-lab-old".
        // One of the two entries is Malformed (upper case), so the group fails a check and is never deleted.
        var plan = LabRules.Plan(new[] { Lab("rg-pe-lab-old", Past), Lab("rg-pe-lab-OLD", Past) }, Now);

        Assert.AreEqual(0, plan.Delete.Count);
        Assert.AreEqual(2, plan.Report.Count, "the Malformed entry and the conflict on the lower-case name are both reported");
    }

    [TestMethod]
    public void Plan_SameNameExpiredAndActive_IsNotDeleted()
    {
        // If two entries for the same name disagree, one of them fails a lab check, so the group is never deleted.
        var plan = LabRules.Plan(new[] { Lab("rg-pe-lab-x", Past), Lab("rg-pe-lab-x", Utc(Now.AddHours(1))) }, Now);

        Assert.AreEqual(0, plan.Delete.Count);
        Assert.AreEqual(1, plan.Report.Count, "the dropped delete must be reported, not silently skipped");
    }

    // ---- M8: behaviours that are correct today, pinned so they stay correct --------------------------

    [TestMethod]
    public void Classify_CaseInsensitiveTagDictionary_CannotMatchWrongCaseKey()
    {
        var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Project"] = "pizza-express",
            ["tier"] = "lab",
            ["expires"] = Past,
        };

        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(new ResourceGroupInfo("rg-pe-lab-demo", tags, "Succeeded"), Now, out _));
    }

    [TestMethod]
    [DataRow("project", "pizza-express ", "tier", "lab", "expires")]
    [DataRow("project", "pizza-express", "tier", "lab ", "expires")]
    [DataRow("project ", "pizza-express", "tier", "lab", "expires")]
    [DataRow("project", "pizza-express", "tier ", "lab", "expires")]
    [DataRow("project", "pizza-express", "tier", "lab", "expires ")]
    public void Classify_WhitespaceInTags_NeverDeleted(string projectKey, string projectValue, string tierKey, string tierValue, string expiresKey)
    {
        var rg = Rg("rg-pe-lab-demo", (projectKey, projectValue), (tierKey, tierValue), (expiresKey, Past));

        Assert.AreNotEqual(LabVerdict.LabExpired, LabRules.Classify(rg, Now, out _));
    }

    [TestMethod]
    public void Classify_NullTagsAndNullName_NeverDeleted()
    {
        Assert.AreEqual(LabVerdict.Malformed, LabRules.Classify(new ResourceGroupInfo("rg-pe-lab-demo", null!, null), Now, out _));
        Assert.AreEqual(LabVerdict.NotOurs, LabRules.Classify(new ResourceGroupInfo(null!, new Dictionary<string, string>(), null), Now, out _));
    }

    [TestMethod]
    public void Classify_UnicodeHyphenLookAlike_NotDeleted_ButReported()
    {
        var rg = Lab("rg-pe-lab\u2010demo", Past); // U+2010 HYPHEN, not the ASCII dash

        Assert.AreEqual(LabVerdict.NotOurs, LabRules.Classify(rg, Now, out _));
        var plan = LabRules.Plan(new[] { rg }, Now);
        Assert.AreEqual(0, plan.Delete.Count);
        Assert.AreEqual(1, plan.Report.Count);
    }

    [TestMethod]
    public void ExpiryFor_JustOver8h_ByOneTick_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LabRules.ExpiryFor(Now, TimeSpan.FromHours(8) + TimeSpan.FromTicks(1)));
    }

    // ---- the shared name rule that `lab up` will reuse ----------------------------------------------------

    [TestMethod]
    [DataRow("rg-pe-lab-demo", true)]
    [DataRow("rg-pe-lab-a", true)]
    [DataRow("rg-pe-lab-demo-2", true)]
    [DataRow("rg-pe-lab-demo ", false)]
    [DataRow("rg-pe-lab-Demo", false)]
    [DataRow("rg-pe-lab-demo-", false)]
    [DataRow("rg-pe-lab--demo", false)]
    [DataRow("rg-pe-lab-", false)]
    [DataRow("rg-pe-lab", false)]
    [DataRow("RG-PE-LAB-demo", false)]
    [DataRow("rg-pe-core", false)]
    [DataRow("", false)]
    public void IsValidLabName_AcceptsOnlyThePrefixPlusOneToFiftyLowercaseCharacters(string name, bool expected)
    {
        Assert.AreEqual(expected, LabRules.IsValidLabName(name));
    }

    [TestMethod]
    public void IsValidLabName_NullIsFalse_AndFiftyOneCharactersIsFalse()
    {
        Assert.IsFalse(LabRules.IsValidLabName(null));
        Assert.IsTrue(LabRules.IsValidLabName("rg-pe-lab-" + new string('a', GuardSettings.MaxLabNameSuffixLength)));
        Assert.IsFalse(LabRules.IsValidLabName("rg-pe-lab-" + new string('a', GuardSettings.MaxLabNameSuffixLength + 1)));
    }

    [TestMethod]
    public void FixRound1_Constants()
    {
        Assert.AreEqual(50, GuardSettings.MaxLabNameSuffixLength);
        Assert.AreEqual(TimeSpan.FromMinutes(5), GuardSettings.ExpiryClockSkewAllowance);
        CollectionAssert.AreEqual(new[] { "Reaper A", "Reaper B" }, GuardSettings.ExpectedReapers.ToArray());
    }

    [TestMethod]
    public void TryReadExpires_ReadsWhatFormatExpiresWrites_AndRefusesTheRest()
    {
        var moment = new DateTimeOffset(2026, 12, 22, 5, 30, 15, TimeSpan.Zero);

        Assert.IsTrue(LabRules.TryReadExpires(LabRules.FormatExpires(moment), out var read));
        Assert.AreEqual(moment, read);
        Assert.IsFalse(LabRules.TryReadExpires("2026-12-22T05:30:15+13:00", out _));
        Assert.IsFalse(LabRules.TryReadExpires("2026-12-22 05:30:15", out _));
        Assert.IsFalse(LabRules.TryReadExpires(null, out _));
        Assert.IsFalse(LabRules.TryReadExpires(string.Empty, out _));
    }
}
