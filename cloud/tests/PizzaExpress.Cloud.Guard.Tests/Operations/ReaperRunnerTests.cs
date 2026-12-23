using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

[TestClass]
public class ReaperRunnerTests
{
    private static ResourceGroupInfo Expired(string name) => Lab(name, Utc(Now.AddMinutes(-30)));

    private static ResourceGroupInfo Active(string name) => Lab(name, Utc(Now.AddHours(1)));

    private static async Task BeatAsync(Rig rig, string reaper, DateTimeOffset when) => await rig.Heartbeats.RecordAsync(reaper, when);

    // ---- the normal pass ----

    [TestMethod]
    public async Task Reap_DeletesExpiredLabs_LeavesActiveOnes_RecordsHeartbeat_AndSendsNothing()
    {
        var rig = new Rig();
        rig.Groups.With(Expired("rg-pe-lab-old"), Active("rg-pe-lab-new"), Rg("rg-pe-core", ("project", "pizza-express"), ("tier", "core")));
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));

        var result = await rig.Reaper().RunOnceAsync();

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old" }, result.Deleted.ToList());
        CollectionAssert.AreEquivalent(new[] { "rg-pe-lab-new", "rg-pe-core" }, rig.Groups.Current.Select(g => g.Name).ToList());
        Assert.IsTrue(result.Healthy);
        Assert.IsFalse(result.NeedsAttention);
        Assert.AreEqual(0, rig.Notifier.Sent.Count, "a routine expiry is not an alarm");
        var beats = await rig.Heartbeats.ReadAllAsync();
        Assert.AreEqual(Now, beats.Single(b => b.Name == "Reaper A").LastRunUtc);
    }

    [TestMethod]
    public async Task Reap_ReaperB_RecordsItsOwnHeartbeat()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperAName, Now.AddMinutes(-5));

        await rig.Reaper(GuardSettings.ReaperBName).RunOnceAsync();

        var beats = await rig.Heartbeats.ReadAllAsync();
        Assert.AreEqual(Now, beats.Single(b => b.Name == "Reaper B").LastRunUtc);
        Assert.AreEqual(Now.AddMinutes(-5), beats.Single(b => b.Name == "Reaper A").LastRunUtc, "it never writes the other reaper's heartbeat");
    }

    [TestMethod]
    public async Task Reap_NeverDeletesALookAlike_ButReportsItOncePerDay()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(
            Rg("rg-pe-lab-notlab", ("project", "pizza-express"), ("tier", "core"), ("expires", Utc(Now.AddHours(-3)))),
            Rg("rg-pe-lab", ("project", "pizza-express"), ("tier", "lab"), ("expires", Utc(Now.AddHours(-3)))));

        var first = await rig.Reaper().RunOnceAsync();
        rig.Time.Now = Now.AddMinutes(15);
        var second = await rig.Reaper().RunOnceAsync();

        Assert.AreEqual(0, rig.Groups.DeleteAttempts.Count);
        Assert.AreEqual(2, first.Reported.Count);
        Assert.AreEqual(2, rig.Notifier.Sent.Count, "one email per look-alike, not repeated 15 minutes later");
        Assert.AreEqual(0, second.AlertsRaised.Count);
    }

    // ---- dry run ----

    [TestMethod]
    public async Task Reap_DryRun_DeletesNothing()
    {
        var rig = new Rig();
        rig.Groups.With(Expired("rg-pe-lab-old"));
        rig.Costs.MonthToDate = Reading<decimal>.Of(9.50m);

        var result = await rig.Reaper().RunOnceAsync(dryRun: true);

        Assert.AreEqual(0, rig.Groups.DeleteAttempts.Count);
        Assert.AreEqual(1, rig.Groups.Current.Count);
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old" }, result.WouldDelete.ToList());
        Assert.AreEqual(0, result.Deleted.Count);
        Assert.IsTrue(result.DryRun);
        Assert.AreEqual(0, rig.Costs.MonthToDateCalls, "a dry run never reaches the emergency stop, whatever the spend");
        Assert.AreEqual(0, rig.CoreApps.StopCalls);
        Assert.AreEqual(0, rig.Notifier.Sent.Count);
        Assert.IsTrue(rig.Log.Contains("DRY RUN"));
        Assert.AreEqual(0, rig.Table.WriteCount, "a dry run writes nothing (no heartbeat, no alert rows, no schedule)");
    }

    // ---- failures: reported once, not every 15 minutes ----

    [TestMethod]
    public async Task Reap_DeleteFailure_NotifiesOnce()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-locked"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("The scope is locked and cannot be deleted. (HTTP 409 ScopeLocked)");

        var first = await rig.Reaper().RunOnceAsync();
        for (var i = 1; i <= 5; i++)
        {
            rig.Time.Now = Now.AddMinutes(15 * i);
            await rig.Reaper().RunOnceAsync();
        }

        Assert.AreEqual(1, rig.Notifier.Sent.Count, "six runs, one email");
        StringAssert.Contains(rig.Notifier.Sent[0].Text, "locked", StringComparison.Ordinal);
        StringAssert.Contains(rig.Notifier.Sent[0].Subject, "rg-pe-lab-locked", StringComparison.Ordinal);
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-locked" }, first.DeleteFailures.Select(f => f.Name).ToList());
        Assert.IsTrue(first.NeedsAttention);
        Assert.IsTrue(first.Healthy, "the reaper ran; one group could not be deleted");
    }

    [TestMethod]
    public async Task Reap_DeleteFailure_IsReportedAgainOnTheNextNzDay()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-locked"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("locked");

        await rig.Reaper().RunOnceAsync();
        rig.Time.Now = Now.AddDays(1);
        await BeatAsync(rig, GuardSettings.ReaperBName, rig.Time.Now.AddMinutes(-20));
        await rig.Reaper().RunOnceAsync();

        Assert.AreEqual(2, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    public async Task Reap_GroupStuckDeleting_IsReportedOncePerDay()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-stuck"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("'rg-pe-lab-stuck' is still there after 10 minutes (Azure state 'Deleting'); it will be checked again on the next pass.");

        for (var i = 0; i < 4; i++)
        {
            rig.Time.Now = Now.AddMinutes(15 * i);
            await rig.Reaper().RunOnceAsync();
        }

        Assert.AreEqual(1, rig.Notifier.Sent.Count);
        StringAssert.Contains(rig.Notifier.Sent[0].Text, "still there", StringComparison.Ordinal);
    }

    // ---- fix round 1 (M1): "this reaper may not delete" is a TYPE, not a word in a message ----

    [TestMethod]
    public async Task Reap_DeleteForbidden_IsNotHealthy_WhateverTheWording()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-old"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("the caller is not allowed to do that (reworded, no status in the text)", DeleteFailureKind.Permission);

        var result = await rig.Reaper().RunOnceAsync();

        Assert.IsFalse(result.Healthy, "a reaper that can list but not delete is not protecting anything");
        Assert.IsNull((await rig.Heartbeats.ReadAllAsync()).Single(b => b.Name == GuardSettings.ReaperAName).LastRunUtc);
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    [DataRow(DeleteFailureKind.Conflict)]
    [DataRow(DeleteFailureKind.Throttled)]
    [DataRow(DeleteFailureKind.StillThere)]
    [DataRow(DeleteFailureKind.Other)]
    [DataRow(DeleteFailureKind.Refused)]
    public async Task Reap_OtherDeleteFailures_StayHealthy_BecauseTheReaperWorks(DeleteFailureKind kind)
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-old"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("HTTP 403 AuthorizationFailed is only text here", kind);

        var result = await rig.Reaper().RunOnceAsync();

        Assert.IsTrue(result.Healthy);
        Assert.IsNotNull((await rig.Heartbeats.ReadAllAsync()).Single(b => b.Name == GuardSettings.ReaperAName).LastRunUtc);
    }

    private static ReaperRunner OverTheRealService(Rig rig, FakeResourceGroupApi api)
    {
        var service = new ResourceGroupService(
            api,
            new ResourceGroupOptions { ThrottleRetries = 0, RetryBackoff = TimeSpan.Zero, PollInterval = TimeSpan.FromSeconds(1), PollTimeout = TimeSpan.FromSeconds(2) },
            rig.Time,
            (_, _) => Task.CompletedTask);
        return new ReaperRunner(
            GuardSettings.ReaperAName, service, rig.Heartbeats, rig.Alerts, rig.Emergency, null, rig.Time, rig.Log);
    }

    [TestMethod]
    [DataRow(401)]
    [DataRow(403)]
    public async Task Reap_RealService_DeleteUnauthorized_IsNotHealthy(int status)
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        var api = new FakeResourceGroupApi();
        api.Groups["rg-pe-lab-old"] = Expired("rg-pe-lab-old");
        api.BeginDeleteFailure = _ => new RequestFailedException(status, "denied");

        var result = await OverTheRealService(rig, api).RunOnceAsync();

        Assert.IsFalse(result.Healthy);
        Assert.IsNull((await rig.Heartbeats.ReadAllAsync()).Single(b => b.Name == GuardSettings.ReaperAName).LastRunUtc);
    }

    [TestMethod]
    public async Task Reap_RealService_DeleteLocked_StaysHealthy()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        var api = new FakeResourceGroupApi();
        api.Groups["rg-pe-lab-old"] = Expired("rg-pe-lab-old");
        api.BeginDeleteFailure = _ => FakeResourceGroupApi.Locked();

        var result = await OverTheRealService(rig, api).RunOnceAsync();

        Assert.IsTrue(result.Healthy);
        Assert.IsNotNull((await rig.Heartbeats.ReadAllAsync()).Single(b => b.Name == GuardSettings.ReaperAName).LastRunUtc);
    }

    [TestMethod]
    public async Task Reap_CredentialExceptionFromTheDelete_IsNotHealthy()
    {
        foreach (Exception credential in new Exception[] { new Azure.Identity.AuthenticationFailedException("no token"), new Azure.Identity.CredentialUnavailableException("no credential") })
        {
            var rig = new Rig();
            await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
            rig.Groups.With(Expired("rg-pe-lab-old"));
            rig.Groups.DeleteBehavior = _ => throw credential;

            var result = await rig.Reaper().RunOnceAsync();

            Assert.IsFalse(result.Healthy, credential.GetType().Name);
            Assert.AreEqual(1, result.DeleteFailures.Count);
        }
    }

    [TestMethod]
    public async Task Reap_ABugFromTheDelete_StaysHealthy_ButIsReported()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-old"));
        rig.Groups.DeleteBehavior = _ => throw new InvalidOperationException("bug");

        var result = await rig.Reaper().RunOnceAsync();

        Assert.IsTrue(result.Healthy);
        Assert.AreEqual(1, result.DeleteFailures.Count);
    }

    // ---- fix round 1 (M2): the hourly cost check can never stop the time-based reaping or the heartbeat ----

    private sealed class ThrowingSchedule : ICostCheckSchedule
    {
        public Task<bool> TryStartAsync(string reaperName, DateTimeOffset now, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("schedule exploded " + Sensitive.Email);
    }

    [TestMethod]
    public async Task Reap_CostCheckThrows_TimeBasedReapingAndTheHeartbeatStillHappen_AndItIsReported()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-old"), Active("rg-pe-lab-new"));
        var costWatch = new CostWatch(rig.Costs, new ThrowingSchedule(), rig.Emergency, rig.Alerts, rig.Time, rig.Log, GuardSettings.ReaperAName);
        var reaper = new ReaperRunner(GuardSettings.ReaperAName, rig.Groups, rig.Heartbeats, rig.Alerts, rig.Emergency, costWatch, rig.Time, rig.Log);

        var result = await reaper.RunOnceAsync();

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old" }, result.Deleted.ToList());
        Assert.IsTrue(result.Healthy);
        Assert.IsNotNull((await rig.Heartbeats.ReadAllAsync()).Single(b => b.Name == GuardSettings.ReaperAName).LastRunUtc);
        var mail = rig.Notifier.Sent.Single();
        StringAssert.Contains(mail.Subject, "cost check", StringComparison.OrdinalIgnoreCase);
        Sensitive.AssertClean(mail.Subject + mail.Text);
        Assert.IsTrue(result.NeedsAttention);
    }

    [TestMethod]
    public async Task Reap_CostQueryThrows_IsAlsoHarmless()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-old"));
        rig.Costs.Failure = new InvalidOperationException("cost api exploded");

        var result = await rig.Reaper().RunOnceAsync();

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old" }, result.Deleted.ToList());
        Assert.IsTrue(result.Healthy);
    }

    // ---- fix round 1 (I2): a pending emergency request is finished by the reaper ----

    [TestMethod]
    public async Task Reap_FinishesAPendingEmergencyRequest()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Active("rg-pe-lab-a"));
        await rig.Requests.RequestAsync(EmergencyLevel.Labs, Now.AddMinutes(-3));

        var result = await rig.Reaper().RunOnceAsync();

        Assert.IsEmpty(rig.Groups.Current);
        Assert.AreEqual(1, result.Emergencies.Count);
        Assert.AreEqual(0, (await rig.Requests.PendingAsync(Now)).Count);
        Assert.IsTrue(result.NeedsAttention, "an emergency email went out");
    }

    [TestMethod]
    public async Task Reap_DryRun_LeavesAPendingEmergencyAlone()
    {
        var rig = new Rig();
        rig.Groups.With(Active("rg-pe-lab-a"));
        await rig.Requests.RequestAsync(EmergencyLevel.Labs, Now.AddMinutes(-3));

        var result = await rig.Reaper().RunOnceAsync(dryRun: true);

        Assert.AreEqual(1, rig.Groups.Current.Count);
        Assert.AreEqual(0, result.Emergencies.Count);
        Assert.AreEqual(1, (await rig.Requests.PendingAsync(Now)).Count);
    }

    [TestMethod]
    public async Task Reap_PendingStepFails_ReapingAndHeartbeatStillHappen()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-old"));
        var emergency = new EmergencyStopper(rig.Groups, rig.CoreApps, rig.Leases, new ThrowingRequests(), rig.Alerts, rig.Time, rig.Log);
        var reaper = new ReaperRunner(GuardSettings.ReaperAName, rig.Groups, rig.Heartbeats, rig.Alerts, emergency, null, rig.Time, rig.Log);

        var result = await reaper.RunOnceAsync();

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old" }, result.Deleted.ToList());
        Assert.IsTrue(result.Healthy);
        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Subject.Contains("emergency", StringComparison.OrdinalIgnoreCase)));
    }

    private sealed class ThrowingRequests : IEmergencyRequests
    {
        public Task RequestAsync(EmergencyLevel level, DateTimeOffset requestedUtc, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("table down");

        public Task<IReadOnlyList<PendingEmergency>> PendingAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("table down");

        public Task CompleteAsync(EmergencyLevel level, DateTimeOffset coveredUpToUtc, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("table down");
    }

    [TestMethod]
    public async Task Reap_AlertClaimLeftPendingByAKilledRun_IsSentOnceTheWindowHasPassed()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-locked"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("locked", DeleteFailureKind.Conflict);
        // A previous run claimed today's "delete failed" alert for this group and was killed before any channel delivered.
        Assert.IsTrue(await rig.Gate.ClaimAsync("delete-failed:rg-pe-lab-locked"));

        rig.Time.Now = Now.AddMinutes(2);
        await rig.Reaper().RunOnceAsync();
        Assert.AreEqual(0, rig.Notifier.Sent.Count, "inside the window: no double send");

        rig.Time.Now = Now + GuardSettings.AlertClaimWindow;
        await BeatAsync(rig, GuardSettings.ReaperBName, rig.Time.Now.AddMinutes(-20));
        var result = await rig.Reaper().RunOnceAsync();

        Assert.AreEqual(1, rig.Notifier.Sent.Count, "after the window the stuck claim is free and the owner is told");
        Assert.IsTrue(result.NeedsAttention);
    }

    [TestMethod]
    public async Task Reap_OneDeleteThrows_OthersStillDeleted()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-a"), Expired("rg-pe-lab-b"));
        rig.Groups.DeleteBehavior = name => name == "rg-pe-lab-a" ? throw new InvalidOperationException("boom " + Sensitive.Email) : null;

        var result = await rig.Reaper().RunOnceAsync();

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-b" }, result.Deleted.ToList());
        Assert.AreEqual("rg-pe-lab-a", result.DeleteFailures.Single().Name);
        Sensitive.AssertClean(result.DeleteFailures.Single().Reason);
        Sensitive.AssertClean(rig.Notifier.Sent.Single().Text);
    }

    // ---- credential and permission failures ----

    [TestMethod]
    public async Task Reap_ListFailsForPermission_IsReportedRedacted_HeartbeatNotRecorded_NoException()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.ListFailure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());

        var result = await rig.Reaper().RunOnceAsync();

        Assert.IsFalse(result.Healthy);
        Assert.IsTrue(result.NeedsAttention);
        Assert.AreEqual(1, result.Failures.Count);
        var beats = await rig.Heartbeats.ReadAllAsync();
        Assert.IsNull(beats.Single(b => b.Name == "Reaper A").LastRunUtc, "a run that could not do its job is not recorded as healthy");
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
        Sensitive.AssertClean(rig.Notifier.Sent[0].Subject + " " + rig.Notifier.Sent[0].Text);
        foreach (var line in rig.Log.Lines.Concat(result.Failures))
        {
            Sensitive.AssertClean(line);
        }
    }

    [TestMethod]
    public async Task Reap_ListFails_StillChecksTheOtherReapersHeartbeat()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddHours(-5));
        rig.Groups.ListFailure = new InvalidOperationException("no credential");

        await rig.Reaper().RunOnceAsync();

        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Subject.Contains("Reaper B", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Reap_HeartbeatCannotBeWritten_IsReported_AndNotHealthy()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        var failing = new FailingHeartbeats(rig.Heartbeats);
        var reaper = new ReaperRunner(
            GuardSettings.ReaperAName, rig.Groups, failing, rig.Alerts, rig.Emergency, null, rig.Time, rig.Log);

        var result = await reaper.RunOnceAsync();

        Assert.IsFalse(result.Healthy);
        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Subject.Contains("heartbeat", StringComparison.OrdinalIgnoreCase)));
    }

    // ---- the other reaper's heartbeat ----

    [TestMethod]
    public async Task StaleHeartbeat_Reported()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddHours(-3));

        var result = await rig.Reaper().RunOnceAsync();

        var mail = rig.Notifier.Sent.Single();
        StringAssert.Contains(mail.Subject, "Reaper B", StringComparison.Ordinal);
        StringAssert.Contains(mail.Text, "3 h", StringComparison.Ordinal);
        Assert.IsTrue(result.NeedsAttention);
        Assert.IsTrue(result.Healthy, "its own pass was fine");
    }

    [TestMethod]
    public async Task StaleHeartbeat_ExactlyTwoHours_IsStale_JustUnderIsNot()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now - GuardSettings.HeartbeatStaleAfter + TimeSpan.FromSeconds(1));
        await rig.Reaper().RunOnceAsync();
        Assert.AreEqual(0, rig.Notifier.Sent.Count);

        await BeatAsync(rig, GuardSettings.ReaperBName, Now - GuardSettings.HeartbeatStaleAfter);
        await rig.Reaper().RunOnceAsync();
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    public async Task StaleHeartbeat_NeverRan_IsReported()
    {
        var rig = new Rig();

        await rig.Reaper().RunOnceAsync();

        var mail = rig.Notifier.Sent.Single();
        StringAssert.Contains(mail.Text, "never", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task StaleHeartbeat_ReportedOncePerDay_NotEveryRun()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddHours(-3));

        for (var i = 0; i < 6; i++)
        {
            rig.Time.Now = Now.AddMinutes(15 * i);
            await rig.Reaper().RunOnceAsync();
        }

        Assert.AreEqual(1, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    public async Task StaleHeartbeat_ReaperBChecksReaperA_Symmetrically()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperAName, Now.AddHours(-4));

        var result = await rig.Reaper(GuardSettings.ReaperBName).RunOnceAsync();

        StringAssert.Contains(rig.Notifier.Sent.Single().Subject, "Reaper A", StringComparison.Ordinal);
        Assert.IsTrue(result.NeedsAttention, "GitHub mode turns this into a failed run");
    }

    [TestMethod]
    public async Task StaleHeartbeat_OwnHeartbeatIsNeverFlagged()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperAName, Now.AddHours(-9));
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-10));

        await rig.Reaper().RunOnceAsync();

        Assert.AreEqual(0, rig.Notifier.Sent.Count, "Reaper A is running right now, so it is not 'stale'");
    }

    // ---- the cost watch is part of the run, after the time-based pass ----

    [TestMethod]
    public async Task Reap_RunsTheHourlyCostCheck_AfterReaping()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-old"), Active("rg-pe-lab-new"));
        rig.Costs.MonthToDate = Reading<decimal>.Of(6.50m);

        var result = await rig.Reaper().RunOnceAsync();

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old", "rg-pe-lab-new" }, rig.Groups.DeleteAttempts.ToList(), "time-based reaping first, then the emergency");
        Assert.AreEqual(EmergencyLevel.Labs, result.Cost!.Triggered);
        Assert.IsTrue(result.NeedsAttention);
    }

    [TestMethod]
    public async Task Reap_CostUnavailable_StillReapsByTime_AndIsStillHealthy()
    {
        var rig = new Rig();
        await BeatAsync(rig, GuardSettings.ReaperBName, Now.AddMinutes(-20));
        rig.Groups.With(Expired("rg-pe-lab-old"), Active("rg-pe-lab-new"));
        rig.Costs.MonthToDate = Reading<decimal>.Unavailable("no cost rows yet");

        var result = await rig.Reaper().RunOnceAsync();

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-old" }, result.Deleted.ToList());
        Assert.IsTrue(result.Healthy);
        Assert.IsNotNull(result.Cost!.UnavailableReason);
    }

    [TestMethod]
    public async Task Reap_CancellationIsNotSwallowed()
    {
        var rig = new Rig();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        rig.Groups.ListFailure = new OperationCanceledException(cts.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Reaper().RunOnceAsync(false, cts.Token));
    }

    private sealed class FailingHeartbeats : IHeartbeats
    {
        private readonly IHeartbeats _inner;

        public FailingHeartbeats(IHeartbeats inner) => _inner = inner;

        public Task RecordAsync(string reaperName, DateTimeOffset whenUtc, CancellationToken cancellationToken = default) =>
            throw new RequestFailedException(503, "table down");

        public Task<IReadOnlyList<ReaperHeartbeat>> ReadAllAsync(CancellationToken cancellationToken = default) => _inner.ReadAllAsync(cancellationToken);
    }
}
