using Microsoft.VisualStudio.TestTools.UnitTesting;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests;

[TestClass]
public class SummaryTests
{
    // ---- IsDue --------------------------------------------------------------------------------------

    [TestMethod]
    public void Summary_IsDue_Before2000Nz_False()
    {
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 22, 19, 59), null));
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 22, 0, 0), null));
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 22, 12, 30), new DateOnly(2026, 12, 21)));
    }

    [TestMethod]
    public void Summary_IsDue_At2000Nz_True_OncePerDay()
    {
        var day = new DateOnly(2026, 12, 22);

        Assert.IsTrue(Summary.IsDue(NzLocal(2026, 12, 22, 20, 0), null));
        Assert.IsTrue(Summary.IsDue(NzLocal(2026, 12, 22, 20, 0), day.AddDays(-1)));

        // Once sent for the day, it is not due again for the rest of that New Zealand day...
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 22, 20, 0), day));
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 22, 20, 15), day));
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 22, 23, 59), day));

        // ...nor early the next morning, but it is due again at 20:00 the next day.
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 23, 0, 0), day));
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 23, 19, 59), day));
        Assert.IsTrue(Summary.IsDue(NzLocal(2026, 12, 23, 20, 0), day));
    }

    [TestMethod]
    public void Summary_IsDue_LateTimer_StillDueUntilSent()
    {
        // A timer that fires at 21:30 (late start, retry) still sends the day's summary once.
        Assert.IsTrue(Summary.IsDue(NzLocal(2026, 12, 22, 21, 30), null));
        Assert.IsTrue(Summary.IsDue(NzLocal(2026, 12, 22, 23, 59), new DateOnly(2026, 12, 21)));
    }

    [TestMethod]
    public void Summary_IsDue_LastSentInTheFuture_DoesNotSuppressTheSummary()
    {
        // A last-sent date after today (clock step back, corrupt store) must never silence the daily safety email.
        Assert.IsTrue(Summary.IsDue(NzLocal(2026, 12, 22, 20, 30), new DateOnly(2026, 12, 23)));
        Assert.IsTrue(Summary.IsDue(NzLocal(2026, 12, 22, 20, 30), new DateOnly(2099, 1, 1)));
        Assert.IsFalse(Summary.IsDue(NzLocal(2026, 12, 22, 19, 59), new DateOnly(2099, 1, 1)), "still not before 20:00");
    }

    [TestMethod]
    [DataRow(2027, 4, 4)]   // daylight saving ENDS (03:00 NZDT -> 02:00 NZST): 20:00 is NZST (UTC+12)
    [DataRow(2027, 9, 26)]  // daylight saving STARTS (02:00 NZST -> 03:00 NZDT): 20:00 is NZDT (UTC+13)
    [DataRow(2026, 4, 5)]   // the 2026 end day
    [DataRow(2026, 9, 27)]  // the 2026 start day
    public void Summary_IsDue_DstStartAndEndDays_OncePerDay(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);

        Assert.IsFalse(Summary.IsDue(NzLocal(year, month, day, 19, 59), date.AddDays(-1)), "19:59 local");
        Assert.IsTrue(Summary.IsDue(NzLocal(year, month, day, 20, 0), date.AddDays(-1)), "20:00 local");
        Assert.IsFalse(Summary.IsDue(NzLocal(year, month, day, 20, 0), date), "20:00 local, already sent");
        Assert.IsFalse(Summary.IsDue(NzLocal(year, month, day, 23, 59), date), "23:59 local, already sent");

        var next = date.AddDays(1);
        Assert.IsFalse(Summary.IsDue(NzLocal(next.Year, next.Month, next.Day, 19, 59), date), "next day 19:59");
        Assert.IsTrue(Summary.IsDue(NzLocal(next.Year, next.Month, next.Day, 20, 0), date), "next day 20:00");
    }

    [TestMethod]
    public void Summary_IsDue_DstChangeoverDays_UseTheRealUtcInstants()
    {
        // 2027-04-04: NZST (UTC+12) applies at 20:00, so 20:00 local is 08:00 UTC and 07:00 UTC is only 19:00 local.
        var endDay = new DateOnly(2027, 4, 4);
        Assert.IsFalse(Summary.IsDue(new DateTimeOffset(2027, 4, 4, 7, 0, 0, TimeSpan.Zero), endDay.AddDays(-1)));
        Assert.IsTrue(Summary.IsDue(new DateTimeOffset(2027, 4, 4, 8, 0, 0, TimeSpan.Zero), endDay.AddDays(-1)));

        // 2027-09-26: NZDT (UTC+13) applies at 20:00, so 20:00 local is 07:00 UTC and 06:59 UTC is still 19:59 local.
        var startDay = new DateOnly(2027, 9, 26);
        Assert.IsFalse(Summary.IsDue(new DateTimeOffset(2027, 9, 26, 6, 59, 0, TimeSpan.Zero), startDay.AddDays(-1)));
        Assert.IsTrue(Summary.IsDue(new DateTimeOffset(2027, 9, 26, 7, 0, 0, TimeSpan.Zero), startDay.AddDays(-1)));
    }

    [TestMethod]
    public void Summary_IsDue_AcceptsAnyOffsetOnTheInputInstant()
    {
        var nzLocalOffset = new DateTimeOffset(2026, 12, 22, 20, 0, 0, TimeSpan.FromHours(13));

        Assert.IsTrue(Summary.IsDue(nzLocalOffset, null));
    }

    // ---- Build --------------------------------------------------------------------------------------

    private static SummaryInput Input(
        IReadOnlyList<RunningLab>? labs = null,
        decimal monthToDate = 2.10m,
        decimal forecast = 6.00m,
        IReadOnlyList<ReaperHeartbeat>? heartbeats = null,
        IReadOnlyList<string>? defender = null,
        int alertRules = 7,
        IReadOnlyList<(string Name, string Reason)>? malformed = null,
        IReadOnlyList<ForeignGroup>? foreign = null,
        DateOnly? lastSentNzDate = null) =>
        new(
            NowUtc: NzLocal(2026, 12, 22, 20, 0),
            RunningLabs: labs ?? Array.Empty<RunningLab>(),
            MonthToDateNzd: monthToDate,
            ForecastNzd: forecast,
            Heartbeats: heartbeats ?? new[]
            {
                new ReaperHeartbeat("Reaper A", NzLocal(2026, 12, 22, 19, 50)),
                new ReaperHeartbeat("Reaper B", NzLocal(2026, 12, 22, 19, 5)),
            },
            PaidDefenderPlans: defender ?? Array.Empty<string>(),
            AlertRuleCount: alertRules,
            MalformedGroups: malformed ?? Array.Empty<(string Name, string Reason)>(),
            ForeignGroups: foreign ?? Array.Empty<ForeignGroup>(),
            LastSentNzDate: lastSentNzDate);

    [TestMethod]
    public void Summary_ListsMalformedAndForeignGroups()
    {
        var text = Summary.Build(Input(
            malformed: new[] { ("rg-pe-lab-bad", "tier is 'core' but the name has the lab prefix") },
            foreign: new[] { new ForeignGroup("rg-other-project", 3.20m), new ForeignGroup("rg-free-thing", 0m) }));

        StringAssert.Contains(text, "rg-pe-lab-bad", StringComparison.Ordinal);
        StringAssert.Contains(text, "tier is 'core' but the name has the lab prefix", StringComparison.Ordinal);
        StringAssert.Contains(text, "rg-other-project", StringComparison.Ordinal);
        StringAssert.Contains(text, "NZ$3.20", StringComparison.Ordinal);
        StringAssert.Contains(text, "rg-free-thing", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_RunningLabs_ShowExpiryInNzTime()
    {
        // 07:30 UTC on 22 Dec 2026 is 20:30 NZDT (UTC+13).
        var labs = new[] { new RunningLab("rg-pe-lab-demo", new DateTimeOffset(2026, 12, 22, 7, 30, 0, TimeSpan.Zero), 0.40m) };

        var text = Summary.Build(Input(labs: labs));

        StringAssert.Contains(text, "rg-pe-lab-demo", StringComparison.Ordinal);
        StringAssert.Contains(text, "2026-12-22 20:30 NZDT", StringComparison.Ordinal);
        StringAssert.Contains(text, "NZ$0.40", StringComparison.Ordinal);
        StringAssert.Contains(text, "in 30 min", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_RunningLab_InWinter_UsesNzst()
    {
        var now = NzLocal(2027, 6, 15, 20, 0);
        var labs = new[] { new RunningLab("rg-pe-lab-demo", NzLocal(2027, 6, 15, 21, 0), null) };

        var text = Summary.Build(Input(labs: labs) with { NowUtc = now });

        StringAssert.Contains(text, "2027-06-15 21:00 NZST", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_NothingRunning_SaysSo()
    {
        var text = Summary.Build(Input());

        StringAssert.Contains(text, "No labs are running", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_ShowsMonthToDateForecastAndBudget()
    {
        var text = Summary.Build(Input(monthToDate: 2.10m, forecast: 6.00m));

        StringAssert.Contains(text, "NZ$2.10", StringComparison.Ordinal);
        StringAssert.Contains(text, "NZ$10.00", StringComparison.Ordinal);
        StringAssert.Contains(text, "NZ$6.00", StringComparison.Ordinal);
        StringAssert.Contains(text, "21%", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_ForecastOverBudget_IsFlagged()
    {
        var text = Summary.Build(Input(forecast: 12.50m));

        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
        StringAssert.Contains(text, "forecast", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_AllHealthy_HasNoAttentionSection()
    {
        var text = Summary.Build(Input());

        Assert.IsFalse(text.Contains("ATTENTION", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void Summary_Heartbeats_ShowAgeAndFlagStaleOrMissing()
    {
        var heartbeats = new[]
        {
            new ReaperHeartbeat("Reaper A", NzLocal(2026, 12, 22, 19, 48)),   // 12 min ago: fine
            new ReaperHeartbeat("Reaper B", NzLocal(2026, 12, 22, 17, 0)),    // 3 h ago: stale
            new ReaperHeartbeat("Reaper C", null),                            // never ran
        };

        var text = Summary.Build(Input(heartbeats: heartbeats));

        StringAssert.Contains(text, "Reaper A: last ran 12 min ago", StringComparison.Ordinal);
        StringAssert.Contains(text, "Reaper B: STALE", StringComparison.Ordinal);
        StringAssert.Contains(text, "3 h", StringComparison.Ordinal);
        StringAssert.Contains(text, "Reaper C: NEVER RUN", StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_Heartbeat_ExactlyAtStaleLimit_IsStale()
    {
        var heartbeats = new[] { new ReaperHeartbeat("Reaper A", NzLocal(2026, 12, 22, 18, 0)) }; // exactly 2 h ago

        StringAssert.Contains(Summary.Build(Input(heartbeats: heartbeats)), "Reaper A: STALE", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_PaidDefenderPlans_AreFlaggedAndListed()
    {
        var text = Summary.Build(Input(defender: new[] { "VirtualMachines", "SqlServers" }));

        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
        StringAssert.Contains(text, "VirtualMachines", StringComparison.Ordinal);
        StringAssert.Contains(text, "SqlServers", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_NoPaidDefenderPlans_SaysSo_AndCountsAlertRules()
    {
        var text = Summary.Build(Input(alertRules: 7));

        StringAssert.Contains(text, "no paid plans", StringComparison.Ordinal);
        StringAssert.Contains(text, "Alert rules: 7", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_IsPlainAscii()
    {
        var text = Summary.Build(Input(
            labs: new[] { new RunningLab("rg-pe-lab-demo", NzLocal(2026, 12, 22, 21, 0), 0.40m) },
            malformed: new[] { ("rg-pe-lab-bad", "bad") },
            foreign: new[] { new ForeignGroup("rg-x", 1m) },
            defender: new[] { "Plan" }));

        Assert.IsTrue(text.All(c => c < 128), "summary must be plain ASCII");
    }

    [TestMethod]
    public void Summary_NoHeartbeatRecordsAtAll_FlagsBothExpectedReapers()
    {
        var text = Summary.Build(Input(heartbeats: Array.Empty<ReaperHeartbeat>()));

        StringAssert.Contains(text, "Reaper A: NO HEARTBEAT RECORD", StringComparison.Ordinal);
        StringAssert.Contains(text, "Reaper B: NO HEARTBEAT RECORD", StringComparison.Ordinal);
        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_OneReaperMissingFromTheList_IsFlagged()
    {
        var heartbeats = new[] { new ReaperHeartbeat("Reaper A", NzLocal(2026, 12, 22, 19, 50)) };

        var text = Summary.Build(Input(heartbeats: heartbeats));

        StringAssert.Contains(text, "Reaper A: last ran 10 min ago", StringComparison.Ordinal);
        StringAssert.Contains(text, "Reaper B: NO HEARTBEAT RECORD", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_LastSentDateInTheFuture_IsReportedAsAnAnomaly()
    {
        var text = Summary.Build(Input(lastSentNzDate: new DateOnly(2099, 1, 1)));

        StringAssert.Contains(text, "ATTENTION", StringComparison.Ordinal);
        StringAssert.Contains(text, "2099-01-01", StringComparison.Ordinal);
        StringAssert.Contains(text, "ignored", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Summary_LastSentDateTodayOrEarlier_IsNotAnAnomaly()
    {
        Assert.IsFalse(Summary.Build(Input(lastSentNzDate: new DateOnly(2026, 12, 22))).Contains("ATTENTION", StringComparison.Ordinal));
        Assert.IsFalse(Summary.Build(Input(lastSentNzDate: new DateOnly(2026, 12, 21))).Contains("ATTENTION", StringComparison.Ordinal));
        Assert.IsFalse(Summary.Build(Input(lastSentNzDate: null)).Contains("ATTENTION", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Summary_IsFutureDated_ComparesAgainstTheNzDate()
    {
        // 2026-12-22 20:00 NZDT is 07:00Z: the NZ date is the 22nd, even though it is early on the 22nd in UTC terms.
        var now = NzLocal(2026, 12, 22, 20, 0);

        Assert.IsTrue(Summary.IsFutureDated(now, new DateOnly(2026, 12, 23)));
        Assert.IsFalse(Summary.IsFutureDated(now, new DateOnly(2026, 12, 22)));
        Assert.IsFalse(Summary.IsFutureDated(now, null));
    }

    [TestMethod]
    [DataRow("th-TH")]  // Buddhist calendar: a culture-sensitive date would print the year 2569
    [DataRow("sv-SE")]  // uses a real minus sign (U+2212) for negative numbers
    [DataRow("ar-SA")]
    public void Summary_Build_IsTheSameUnderAnyCulture(string cultureName)
    {
        var input = Input(
            labs: new[] { new RunningLab("rg-pe-lab-demo", NzLocal(2026, 12, 22, 20, 30), 0.40m) },
            malformed: new[] { ("rg-pe-lab-bad", "bad") },
            foreign: new[] { new ForeignGroup("rg-x", 1.5m) },
            lastSentNzDate: new DateOnly(2099, 1, 1));

        var original = System.Globalization.CultureInfo.CurrentCulture;
        string expected;
        string actual;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            expected = Summary.Build(input);
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(cultureName);
            actual = Summary.Build(input);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }

        Assert.AreEqual(expected, actual);
        StringAssert.Contains(actual, "2099-01-01", StringComparison.Ordinal);
    }
}
