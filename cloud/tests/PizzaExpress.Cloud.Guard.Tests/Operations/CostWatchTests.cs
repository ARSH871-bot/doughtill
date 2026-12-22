using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

/// <summary>Ruling R-C6: a reaper reads month-to-date cost itself once an hour and acts at 60% and 80%, with no help from a budget alert.</summary>
[TestClass]
public class CostWatchTests
{
    private static CostWatch Watch(Rig rig, string reaper = GuardSettings.ReaperAName) =>
        new(rig.Costs, rig.Schedule, rig.Emergency, rig.Alerts, rig.Time, rig.Log, reaper);

    // ---- when it is due ----

    [TestMethod]
    public async Task Schedule_FirstCheckIsDue_ThenNotForAnHour_ThenDueAgain()
    {
        var table = new InMemoryStateTable();
        var schedule = new CostCheckSchedule(table);

        Assert.IsTrue(await schedule.TryStartAsync("Reaper A", Now));
        Assert.IsFalse(await schedule.TryStartAsync("Reaper A", Now.AddMinutes(15)));
        Assert.IsFalse(await schedule.TryStartAsync("Reaper A", Now.AddMinutes(30)));
        Assert.IsFalse(await schedule.TryStartAsync("Reaper A", Now.AddMinutes(45)));
        Assert.IsTrue(await schedule.TryStartAsync("Reaper A", Now.AddMinutes(60)), "an hour later it is due again");
    }

    [TestMethod]
    public async Task Schedule_AnHourLessAFewMinutes_StillCounts_BecauseRunsStartAtSlightlyDifferentTimes()
    {
        var schedule = new CostCheckSchedule(new InMemoryStateTable());

        Assert.IsTrue(await schedule.TryStartAsync("Reaper A", Now));
        Assert.IsTrue(await schedule.TryStartAsync("Reaper A", Now.AddMinutes(56)));
    }

    [TestMethod]
    public async Task Schedule_EachReaperHasItsOwnClock()
    {
        var schedule = new CostCheckSchedule(new InMemoryStateTable());

        Assert.IsTrue(await schedule.TryStartAsync("Reaper A", Now));
        Assert.IsTrue(await schedule.TryStartAsync("Reaper B", Now));
        Assert.IsFalse(await schedule.TryStartAsync("Reaper A", Now.AddMinutes(10)));
    }

    [TestMethod]
    public async Task Schedule_TableFailure_MeansDue_NeverSilentlySkipped()
    {
        var table = new InMemoryStateTable { Failure = new RequestFailedException(503, "down") };
        var schedule = new CostCheckSchedule(table);

        Assert.IsTrue(await schedule.TryStartAsync("Reaper A", Now));
    }

    [TestMethod]
    public async Task Schedule_ClockStepBack_MeansDue()
    {
        var schedule = new CostCheckSchedule(new InMemoryStateTable());

        Assert.IsTrue(await schedule.TryStartAsync("Reaper A", Now));
        Assert.IsTrue(await schedule.TryStartAsync("Reaper A", Now.AddHours(-3)), "a recorded time in the future must not silence the check");
    }

    [TestMethod]
    public async Task Watch_OnlyReadsCostOncePerHour()
    {
        var rig = new Rig();
        var watch = Watch(rig);

        var first = await watch.RunIfDueAsync();
        rig.Time.Now = Now.AddMinutes(15);
        var second = await watch.RunIfDueAsync();
        rig.Time.Now = Now.AddMinutes(30);
        await watch.RunIfDueAsync();
        rig.Time.Now = Now.AddMinutes(60);
        var fourth = await watch.RunIfDueAsync();

        Assert.IsTrue(first.Checked);
        Assert.IsFalse(second.Checked);
        Assert.IsTrue(fourth.Checked);
        Assert.AreEqual(2, rig.Costs.MonthToDateCalls);
    }

    // ---- the thresholds ----

    [TestMethod]
    public async Task Watch_BelowSixtyPercent_DoesNothing()
    {
        var rig = new Rig();
        rig.Groups.With(Lab("rg-pe-lab-a", Utc(Now.AddHours(1))));
        rig.Costs.MonthToDate = Reading<decimal>.Of(5.99m);

        var result = await Watch(rig).RunIfDueAsync();

        Assert.IsTrue(result.Checked);
        Assert.IsNull(result.Triggered);
        Assert.AreEqual(5.99m, result.MonthToDateNzd);
        Assert.AreEqual(0, rig.Groups.DeleteAttempts.Count);
        Assert.AreEqual(0, rig.CoreApps.StopCalls);
        Assert.AreEqual(0, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    [DataRow("6.00")]
    [DataRow("7.99")]
    public async Task Watch_AtSixtyPercent_TriggersLabsOff_NotCoreOff(string spend)
    {
        var rig = new Rig();
        rig.Groups.With(Lab("rg-pe-lab-a", Utc(Now.AddHours(1))));
        rig.Costs.MonthToDate = Reading<decimal>.Of(decimal.Parse(spend, System.Globalization.CultureInfo.InvariantCulture));

        var result = await Watch(rig).RunIfDueAsync();

        Assert.AreEqual(EmergencyLevel.Labs, result.Triggered);
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-a" }, rig.Groups.DeleteAttempts.ToList(), "an ACTIVE lab is deleted too");
        Assert.AreEqual(0, rig.CoreApps.StopCalls);
        StringAssert.Contains(rig.Notifier.Sent.Single().Text, "NZ$" + spend.PadRight(4, '0')[..4], StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("8.00")]
    [DataRow("10.00")]
    [DataRow("23.40")]
    public async Task Watch_AtEightyPercentOrMore_TriggersCoreOff(string spend)
    {
        var rig = new Rig();
        rig.Groups.With(Lab("rg-pe-lab-a", Utc(Now.AddHours(1))));
        rig.Costs.MonthToDate = Reading<decimal>.Of(decimal.Parse(spend, System.Globalization.CultureInfo.InvariantCulture));

        var result = await Watch(rig).RunIfDueAsync();

        Assert.AreEqual(EmergencyLevel.Core, result.Triggered);
        Assert.AreEqual(1, rig.Groups.DeleteAttempts.Count);
        Assert.AreEqual(1, rig.CoreApps.StopCalls);
    }

    [TestMethod]
    public async Task Watch_TriggerText_SaysSpendPercentAndLimit()
    {
        var rig = new Rig();
        rig.Groups.With(Lab("rg-pe-lab-a", Utc(Now.AddHours(1))));
        rig.Costs.MonthToDate = Reading<decimal>.Of(6.20m);

        await Watch(rig).RunIfDueAsync();

        var text = rig.Notifier.Sent.Single().Text;
        StringAssert.Contains(text, "NZ$6.20", StringComparison.Ordinal);
        StringAssert.Contains(text, "62", StringComparison.Ordinal);
        StringAssert.Contains(text, "60%", StringComparison.Ordinal);
    }

    // ---- cost data not available: still reaps by time, and says so ----

    [TestMethod]
    public async Task Watch_CostUnavailable_DoesNotTrigger_AndSaysSo()
    {
        var rig = new Rig();
        rig.Groups.With(Lab("rg-pe-lab-a", Utc(Now.AddHours(1))));
        rig.Costs.MonthToDate = Reading<decimal>.Unavailable("Cost Management has no cost rows yet");

        var result = await Watch(rig).RunIfDueAsync();

        Assert.IsTrue(result.Checked);
        Assert.IsNull(result.Triggered);
        Assert.IsNull(result.MonthToDateNzd);
        StringAssert.Contains(result.UnavailableReason!, "no cost rows", StringComparison.Ordinal);
        Assert.AreEqual(0, rig.Groups.DeleteAttempts.Count, "unknown spend deletes nothing by itself");
        var mail = rig.Notifier.Sent.Single();
        StringAssert.Contains(mail.Subject, "unavailable", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(mail.Text, "time", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Watch_CostUnavailable_IsReportedOncePerDay()
    {
        var rig = new Rig();
        rig.Costs.MonthToDate = Reading<decimal>.Unavailable("no rows");
        var watch = Watch(rig);

        for (var hour = 0; hour < 4; hour++)
        {
            rig.Time.Now = Now.AddHours(hour);
            await watch.RunIfDueAsync();
        }

        Assert.AreEqual(1, rig.Notifier.Sent.Count);
        Assert.AreEqual(4, rig.Costs.MonthToDateCalls, "it still tries every hour");
    }

    [TestMethod]
    public async Task Watch_CostQueryThrows_IsUnavailable_Redacted_NotAnException()
    {
        var rig = new Rig();
        rig.Costs.Failure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());

        var result = await Watch(rig).RunIfDueAsync();

        Assert.IsNotNull(result.UnavailableReason);
        Sensitive.AssertClean(result.UnavailableReason);
        Sensitive.AssertClean(rig.Notifier.Sent.Single().Text);
    }
}
