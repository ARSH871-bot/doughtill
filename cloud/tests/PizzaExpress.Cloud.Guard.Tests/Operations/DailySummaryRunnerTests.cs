using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

[TestClass]
public class DailySummaryRunnerTests
{
    private static Rig RigAt(DateTimeOffset now)
    {
        var rig = new Rig(now);
        rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, now.AddMinutes(-10)).GetAwaiter().GetResult();
        rig.Heartbeats.RecordAsync(GuardSettings.ReaperBName, now.AddMinutes(-40)).GetAwaiter().GetResult();
        return rig;
    }

    // ---- when it is sent ----

    [TestMethod]
    public async Task Summary_SentOnceAtNz2000()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 19, 45));
        var runner = rig.Summary();

        Assert.AreEqual(SummaryOutcome.NotDue, (await runner.RunAsync()).Outcome, "19:45");

        rig.Time.Now = NzLocal(2026, 12, 22, 19, 59);
        Assert.AreEqual(SummaryOutcome.NotDue, (await runner.RunAsync()).Outcome, "19:59");
        Assert.AreEqual(0, rig.Notifier.Sent.Count);

        rig.Time.Now = NzLocal(2026, 12, 22, 20, 0);
        var sent = await runner.RunAsync();
        Assert.AreEqual(SummaryOutcome.Sent, sent.Outcome, "20:00");
        Assert.AreEqual(1, rig.Notifier.Sent.Count);

        foreach (var minutes in new[] { 15, 30, 45, 60, 120, 225 })
        {
            rig.Time.Now = NzLocal(2026, 12, 22, 20, 0).AddMinutes(minutes);
            Assert.AreEqual(SummaryOutcome.NotDue, (await runner.RunAsync()).Outcome, "later the same NZ day: +" + minutes);
        }

        Assert.AreEqual(1, rig.Notifier.Sent.Count, "sent once for the day");

        rig.Time.Now = NzLocal(2026, 12, 23, 20, 0);
        Assert.AreEqual(SummaryOutcome.Sent, (await runner.RunAsync()).Outcome, "and again the next evening");
        Assert.AreEqual(2, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    [DataRow(2026, 9, 27)]  // daylight saving starts: a 23-hour day
    [DataRow(2027, 4, 4)]   // daylight saving ends: a 25-hour day
    [DataRow(2026, 4, 5)]
    [DataRow(2026, 12, 25)] // an ordinary day
    public async Task Summary_EveryFifteenMinutesAllDay_SendsExactlyOnce_OnDaylightSavingDaysToo(int year, int month, int day)
    {
        var start = NzLocal(year, month, day, 0, 0);
        var next = new DateOnly(year, month, day).AddDays(1);
        var end = NzLocal(next.Year, next.Month, next.Day, 0, 0);
        var rig = RigAt(start);
        var runner = rig.Summary();
        var sentAt = new List<DateTimeOffset>();

        for (var t = start; t < end; t = t.AddMinutes(15))
        {
            rig.Time.Now = t;
            await rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, t.AddMinutes(-1));
            await rig.Heartbeats.RecordAsync(GuardSettings.ReaperBName, t.AddMinutes(-1));
            var result = await runner.RunAsync();
            if (result.Outcome == SummaryOutcome.Sent)
            {
                sentAt.Add(t);
            }
        }

        Assert.AreEqual(1, sentAt.Count, "sent exactly once on " + new DateOnly(year, month, day));
        var local = TimeZoneInfo.ConvertTime(sentAt[0], TestData.Nz);
        Assert.AreEqual(20, local.Hour);
        Assert.AreEqual(0, local.Minute);
    }

    [TestMethod]
    public async Task Summary_NotDue_MakesNoAzureCalls()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 12, 0));

        await rig.Summary().RunAsync();

        Assert.AreEqual(0, rig.Groups.ListCalls);
        Assert.AreEqual(0, rig.Costs.MonthToDateCalls);
    }

    // ---- delivery ----

    [TestMethod]
    public async Task Summary_NotDelivered_IsNotRecorded_SoTheNextRunTriesAgain()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        rig.Notifier.Fail = true;
        var runner = rig.Summary();

        var first = await runner.RunAsync();
        rig.Notifier.Fail = false;
        rig.Time.Now = NzLocal(2026, 12, 22, 20, 15);
        var second = await runner.RunAsync();
        rig.Time.Now = NzLocal(2026, 12, 22, 20, 30);
        var third = await runner.RunAsync();

        Assert.AreEqual(SummaryOutcome.NotSent, first.Outcome);
        Assert.AreEqual(SummaryOutcome.Sent, second.Outcome);
        Assert.AreEqual(SummaryOutcome.NotDue, third.Outcome);
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    public async Task Summary_EmailBroken_FallsBackToTheLogChannel_AndCountsAsSent()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        var email = new RecordingNotifier { Fail = true, Channel = "Email" };
        var lines = new List<string>();
        var runner = new DailySummaryRunner(
            rig.Groups, rig.Costs, new FakeDefender(), new FakeAlertRules(), rig.Heartbeats, new SummaryLog(rig.Table),
            new FallbackNotifier(email, new LogAlertNotifier(lines.Add)), rig.Time, rig.Log);

        var result = await runner.RunAsync();

        Assert.AreEqual(SummaryOutcome.Sent, result.Outcome);
        StringAssert.StartsWith(lines.Single(), "GUARD-ALERT", StringComparison.Ordinal);
        StringAssert.Contains(lines.Single(), "daily summary", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Summary_RecordFailure_StillCountsAsSent_AndIsLogged()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        var runner = new DailySummaryRunner(
            rig.Groups, rig.Costs, new FakeDefender(), new FakeAlertRules(), rig.Heartbeats, new FailingRecordLog(),
            rig.Notifier, rig.Time, rig.Log);

        var result = await runner.RunAsync();

        Assert.AreEqual(SummaryOutcome.Sent, result.Outcome);
        Assert.IsTrue(rig.Log.Lines.Any(l => l.StartsWith("ERROR", StringComparison.Ordinal) && l.Contains("recorded", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Summary_LogUnreadable_SendsOnlyInTheFirstQuarterHour_NotEveryRunAllEvening()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 19, 45));
        var runner = new DailySummaryRunner(
            rig.Groups, rig.Costs, new FakeDefender(), new FakeAlertRules(), rig.Heartbeats, new UnreadableLog(),
            rig.Notifier, rig.Time, rig.Log);

        for (var minutes = 0; minutes <= 240; minutes += 15)
        {
            rig.Time.Now = NzLocal(2026, 12, 22, 19, 45).AddMinutes(minutes);
            await runner.RunAsync();
        }

        Assert.AreEqual(1, rig.Notifier.Sent.Count, "unknown state: one send at 20:00, never silent and never a flood");
    }

    [TestMethod]
    public async Task Summary_LastSentDateInTheFuture_IsIgnored_AndFlagged()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        await new SummaryLog(rig.Table).RecordSentAsync(new DateOnly(2026, 12, 30));

        var result = await rig.Summary().RunAsync();

        Assert.AreEqual(SummaryOutcome.Sent, result.Outcome);
        StringAssert.Contains(result.Text!, "in the future", StringComparison.Ordinal);
    }

    // ---- content ----

    [TestMethod]
    public async Task Summary_ListsRunningLabs_WithTheirCost_AndFlagsMalformedAndForeignGroups()
    {
        var now = NzLocal(2026, 12, 22, 20, 0);
        var rig = RigAt(now);
        rig.Groups.With(
            Lab("rg-pe-lab-vnet", Utc(now.AddMinutes(40))),
            Lab("rg-pe-lab-overdue", Utc(now.AddMinutes(-20))),
            Rg("rg-pe-lab-odd", ("project", "pizza-express"), ("tier", "core")));
        rig.Costs.GroupCosts = Reading<IReadOnlyDictionary<string, decimal>>.Of(new Dictionary<string, decimal> { ["RG-PE-LAB-VNET"] = 0.42m });
        rig.Costs.Foreign = Reading<IReadOnlyList<ForeignGroup>>.Of(new[] { new ForeignGroup("rg-someone-else", 1.50m) });

        var result = await rig.Summary().RunAsync();

        var text = result.Text!;
        StringAssert.Contains(text, "Running labs: 2", StringComparison.Ordinal);
        StringAssert.Contains(text, "rg-pe-lab-vnet", StringComparison.Ordinal);
        StringAssert.Contains(text, "NZ$0.42", StringComparison.Ordinal);
        StringAssert.Contains(text, "overdue", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(text, "rg-pe-lab-odd", StringComparison.Ordinal);
        StringAssert.Contains(text, "rg-someone-else", StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_ShowsTopCostItems_RuleR_C10()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        rig.Costs.Top = Reading<IReadOnlyList<CostItem>>.Of(new[] { new CostItem("Log Analytics / Data Ingestion", 1.25m) });

        var result = await rig.Summary().RunAsync();

        StringAssert.Contains(result.Text!, "Biggest costs this month", StringComparison.Ordinal);
        StringAssert.Contains(result.Text!, "Log Analytics / Data Ingestion: NZ$1.25", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_TopCostItemsUnavailable_SaysUnavailable_ButTheSummaryIsStillSent()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        rig.Costs.Top = Reading<IReadOnlyList<CostItem>>.Unavailable("no meter data yet");

        var result = await rig.Summary().RunAsync();

        Assert.AreEqual(SummaryOutcome.Sent, result.Outcome);
        StringAssert.Contains(result.Text!, "Biggest costs this month: UNAVAILABLE - no meter data yet", StringComparison.Ordinal);
        StringAssert.Contains(result.Text!, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_ForeignGroupCostsUnavailable_SaysNotChecked()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        rig.Costs.Foreign = Reading<IReadOnlyList<ForeignGroup>>.Unavailable("no rows yet");

        var result = await rig.Summary().RunAsync();

        StringAssert.Contains(result.Text!, "Other resource groups: NOT CHECKED - no rows yet", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_ResourceGroupListUnreadable_SaysRunningLabsUnknown_NotNoLabs()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        rig.Groups.ListFailure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());

        var result = await rig.Summary().RunAsync();

        StringAssert.Contains(result.Text!, "Running labs: UNKNOWN", StringComparison.Ordinal);
        Assert.DoesNotContain("No labs are running", result.Text!, StringComparison.Ordinal);
        Sensitive.AssertClean(result.Text);
    }

    [TestMethod]
    public async Task Summary_HeartbeatsUnreadable_SaysNotChecked_NotNeverRun()
    {
        var now = NzLocal(2026, 12, 22, 20, 0);
        var rig = new Rig(now);
        var runner = new DailySummaryRunner(
            rig.Groups, rig.Costs, new FakeDefender(), new FakeAlertRules(), new ThrowingHeartbeats(new RequestFailedException(503, "table down")),
            new SummaryLog(rig.Table), rig.Notifier, rig.Time, rig.Log);

        var result = await runner.RunAsync();

        StringAssert.Contains(result.Text!, "Reaper heartbeats: NOT CHECKED", StringComparison.Ordinal);
        Assert.DoesNotContain("NO HEARTBEAT RECORD", result.Text!, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_LabsStartedWithManual_AreMarkedUnestimated()
    {
        var now = NzLocal(2026, 12, 22, 20, 0);
        var rig = RigAt(now);
        rig.Groups.With(Lab("rg-pe-lab-manual", Utc(now.AddMinutes(40))), Lab("rg-pe-lab-priced", Utc(now.AddMinutes(40))));
        var notes = new LabNotes(rig.Table);
        await notes.RecordUnestimatedAsync("rg-pe-lab-manual", now.AddMinutes(-80), TimeSpan.FromHours(2));
        var runner = new DailySummaryRunner(
            rig.Groups, rig.Costs, new FakeDefender(), new FakeAlertRules(), rig.Heartbeats, new SummaryLog(rig.Table),
            rig.Notifier, rig.Time, rig.Log, notes);

        var result = await runner.RunAsync();

        var manualLine = result.Text!.Split('\n').Single(l => l.Contains("rg-pe-lab-manual", StringComparison.Ordinal));
        var pricedLine = result.Text.Split('\n').Single(l => l.Contains("rg-pe-lab-priced", StringComparison.Ordinal));
        StringAssert.Contains(manualLine, "UNESTIMATED", StringComparison.Ordinal);
        Assert.DoesNotContain("UNESTIMATED", pricedLine, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_CostUnavailable_SaysUnavailable_NeverZero()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        rig.Costs.MonthToDate = Reading<decimal>.Unavailable("Cost Management has no cost rows yet");

        var result = await rig.Summary().RunAsync();

        StringAssert.Contains(result.Text!, "Month to date: UNAVAILABLE", StringComparison.Ordinal);
        Assert.DoesNotContain("NZ$0.00 of", result.Text!, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_DefenderAndAlertRulesUnavailable_AreSaidToBeUnknown()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        var defender = new FakeDefender { Plans = Reading<IReadOnlyList<string>>.Unavailable("no permission") };
        var rules = new FakeAlertRules { Count = Reading<int>.Unavailable("no permission") };

        var result = await rig.Summary(defender, rules).RunAsync();

        StringAssert.Contains(result.Text!, "Defender for Cloud: NOT CHECKED", StringComparison.Ordinal);
        StringAssert.Contains(result.Text!, "Alert rules: NOT COUNTED", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_PaidDefenderPlan_IsCalledOut()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        var defender = new FakeDefender { Plans = Reading<IReadOnlyList<string>>.Of(new[] { "VirtualMachines (P2)" }) };

        var result = await rig.Summary(defender).RunAsync();

        StringAssert.Contains(result.Text!, "VirtualMachines (P2)", StringComparison.Ordinal);
        StringAssert.Contains(result.Text!, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_StaleReaper_IsInTheSummary()
    {
        var now = NzLocal(2026, 12, 22, 20, 0);
        var rig = new Rig(now);
        await rig.Heartbeats.RecordAsync(GuardSettings.ReaperAName, now.AddMinutes(-5));
        await rig.Heartbeats.RecordAsync(GuardSettings.ReaperBName, now.AddHours(-5));

        var result = await rig.Summary().RunAsync();

        StringAssert.Contains(result.Text!, "Reaper B: STALE", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Summary_EverySourceFails_StillSendsASummary_RedactedAndWithNotes()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        var boom = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());
        rig.Groups.ListFailure = boom;
        rig.Costs.Failure = boom;
        var runner = new DailySummaryRunner(
            rig.Groups, rig.Costs, new ThrowingDefender(boom), new ThrowingRules(boom), new ThrowingHeartbeats(boom), new SummaryLog(rig.Table),
            rig.Notifier, rig.Time, rig.Log);

        var result = await runner.RunAsync();

        Assert.AreEqual(SummaryOutcome.Sent, result.Outcome);
        Sensitive.AssertClean(result.Text);
        Sensitive.AssertClean(rig.Notifier.Sent.Single().Subject);
        StringAssert.Contains(result.Text!, "could not be read", StringComparison.Ordinal);
        foreach (var line in rig.Log.Lines)
        {
            Sensitive.AssertClean(line);
        }
    }

    [TestMethod]
    public async Task Summary_SubjectCarriesTheNzDate_AndAttentionWhenSomethingNeedsIt()
    {
        var rig = RigAt(NzLocal(2026, 12, 22, 20, 0));
        var calm = await rig.Summary().RunAsync();
        Assert.AreEqual("Pizza Express Cloud daily summary 2026-12-22", rig.Notifier.Sent[0].Subject);
        Assert.AreEqual(SummaryOutcome.Sent, calm.Outcome);

        var rig2 = RigAt(NzLocal(2026, 12, 22, 20, 0));
        rig2.Costs.MonthToDate = Reading<decimal>.Unavailable("none");
        await rig2.Summary().RunAsync();
        StringAssert.StartsWith(rig2.Notifier.Sent[0].Subject, "ATTENTION: ", StringComparison.Ordinal);
    }

    // ---- the forecast ----

    [TestMethod]
    public void Forecast_ExtrapolatesTheMonthToDate_Linearly()
    {
        // 15 Dec 2026 00:00 UTC is exactly 14 days into the 31-day month: 14 days cost NZ$2.80 -> 31 days cost NZ$6.20.
        var forecast = DailySummaryRunner.Forecast(2.80m, new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        Assert.AreEqual(6.20m, Math.Round(forecast, 2));
    }

    [TestMethod]
    public void Forecast_FirstHoursOfTheMonth_DoesNotExplode()
    {
        var forecast = DailySummaryRunner.Forecast(0.50m, new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero));

        Assert.AreEqual(15.50m, Math.Round(forecast, 2), "at least a full day is assumed to have passed");
    }

    private sealed class FailingRecordLog : ISummaryLog
    {
        public Task<DateOnly?> LastSentNzDateAsync(CancellationToken cancellationToken = default) => Task.FromResult<DateOnly?>(null);

        public Task RecordSentAsync(DateOnly nzDate, CancellationToken cancellationToken = default) => throw new RequestFailedException(503, "down");
    }

    private sealed class UnreadableLog : ISummaryLog
    {
        public Task<DateOnly?> LastSentNzDateAsync(CancellationToken cancellationToken = default) => throw new RequestFailedException(503, "down");

        public Task RecordSentAsync(DateOnly nzDate, CancellationToken cancellationToken = default) => throw new RequestFailedException(503, "down");
    }

    private sealed class ThrowingDefender : IDefenderPlans
    {
        private readonly Exception _ex;

        public ThrowingDefender(Exception ex) => _ex = ex;

        public Task<Reading<IReadOnlyList<string>>> PaidPlansOnAsync(CancellationToken cancellationToken = default) => throw _ex;
    }

    private sealed class ThrowingRules : IAlertRuleCounter
    {
        private readonly Exception _ex;

        public ThrowingRules(Exception ex) => _ex = ex;

        public Task<Reading<int>> CountAsync(CancellationToken cancellationToken = default) => throw _ex;
    }

    private sealed class ThrowingHeartbeats : IHeartbeats
    {
        private readonly Exception _ex;

        public ThrowingHeartbeats(Exception ex) => _ex = ex;

        public Task RecordAsync(string reaperName, DateTimeOffset whenUtc, CancellationToken cancellationToken = default) => throw _ex;

        public Task<IReadOnlyList<ReaperHeartbeat>> ReadAllAsync(CancellationToken cancellationToken = default) => throw _ex;
    }
}
