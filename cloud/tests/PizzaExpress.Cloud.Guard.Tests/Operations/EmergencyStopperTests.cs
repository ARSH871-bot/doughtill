using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

[TestClass]
public class EmergencyStopperTests
{
    private static ResourceGroupInfo ActiveLab(string name) => Lab(name, Utc(Now.AddHours(1)));

    private static ResourceGroupInfo ExpiredLab(string name) => Lab(name, Utc(Now.AddHours(-1)));

    /// <summary>A real lab whose expiry was typed by hand, far in the future: malformed for normal reaping, still provably a lab.</summary>
    private static ResourceGroupInfo FarFutureLab(string name) => Lab(name, "2099-01-01T00:00:00Z");

    private static Rig WithLabs(params ResourceGroupInfo[] groups)
    {
        var rig = new Rig();
        rig.Groups.With(groups);
        return rig;
    }

    // ---- what labs-off deletes (ruling R-C8) ----

    [TestMethod]
    public async Task LabsOff_DeletesEveryLab_ActiveExpiredAndFarFuture()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ExpiredLab("rg-pe-lab-b"), FarFutureLab("rg-pe-lab-c"));

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");

        CollectionAssert.AreEquivalent(new[] { "rg-pe-lab-a", "rg-pe-lab-b", "rg-pe-lab-c" }, result.Deleted.ToList());
        Assert.IsFalse(result.Skipped);
        Assert.IsFalse(result.HasProblems);
        Assert.IsEmpty(rig.Groups.Current);
    }

    [TestMethod]
    public async Task LabsOff_NeverAsksToDeleteAnythingThatFailsTheLabIdentity()
    {
        var rig = WithLabs(
            ActiveLab("rg-pe-lab-real"),
            Rg("rg-pe-lab", ("project", "pizza-express"), ("tier", "lab"), ("expires", Utc(Now.AddHours(-1)))),            // no dash
            Rg("RG-PE-LAB-upper", ("project", "pizza-express"), ("tier", "lab"), ("expires", Utc(Now.AddHours(-1)))),      // upper-case prefix
            Rg("rg-pe-lab-wrongcase", ("Project", "pizza-express"), ("tier", "lab")),                                     // tag name case
            Rg("rg-pe-lab-notlab", ("project", "pizza-express"), ("tier", "core")),                                       // core with the lab prefix
            Rg("rg-pe-lab-notier", ("project", "pizza-express")),                                                         // no tier
            Rg("rg-pe-lab-other", ("project", "someone-else"), ("tier", "lab")),                                          // another project
            Rg("rg-pe-lab-trailing-", ("project", "pizza-express"), ("tier", "lab")),                                     // invalid name
            Rg("rg-pe-core", ("project", "pizza-express"), ("tier", "core")),
            Rg("rg-pe-guard", ("project", "pizza-express"), ("tier", "guard")),
            Rg("rg-unrelated"));

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-real" }, rig.Groups.DeleteAttempts.ToList(), "only the one provable lab is ever asked about");
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-real" }, result.Deleted.ToList());
        Assert.AreEqual(10, rig.Groups.Current.Count);
    }

    [TestMethod]
    public async Task LabsOff_DoesNotTouchCoreApps_ButCoreOffDoes()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        rig.CoreApps.Result = new CoreAppsResult(new[] { "api" }, Array.Empty<string>(), "Stopped 1 core app.");

        var labs = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");
        Assert.AreEqual(0, rig.CoreApps.StopCalls);
        Assert.IsNull(labs.Core);

        rig.Groups.With(ActiveLab("rg-pe-lab-b"));
        var core = await rig.Emergency.RunAsync(EmergencyLevel.Core, "test");

        Assert.AreEqual(1, rig.CoreApps.StopCalls);
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-b" }, core.Deleted.ToList(), "core-off also deletes every lab");
        CollectionAssert.AreEqual(new[] { "api" }, core.Core!.Stopped.ToList());
        StringAssert.Contains(rig.Notifier.Sent.Last().Text, "Stopped 1 core app", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task CoreOff_CoreAppFailure_IsAProblem_AndReported_NotThrown()
    {
        var rig = WithLabs();
        rig.CoreApps.Failure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Core, "test");

        Assert.IsTrue(result.HasProblems);
        Assert.IsTrue(rig.Notifier.Sent.Count >= 1);
        foreach (var sent in rig.Notifier.Sent)
        {
            Sensitive.AssertClean(sent.Subject);
            Sensitive.AssertClean(sent.Text);
        }

        Assert.IsTrue(rig.Log.Lines.All(l => !l.Contains(Sensitive.SubscriptionId, StringComparison.OrdinalIgnoreCase)));
    }

    // ---- the lease: idempotent, one run ----

    [TestMethod]
    [Timeout(10000)]
    public async Task Emergency_TwiceConcurrently_OneRun()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"));
        var release = new TaskCompletionSource();
        rig.Groups.DeleteGate = release.Task;

        var first = rig.Emergency.RunAsync(EmergencyLevel.Labs, "budget alert");
        var second = rig.Emergency.RunAsync(EmergencyLevel.Labs, "budget alert");
        var skipped = await second;
        release.SetResult();
        var ran = await first;

        Assert.IsTrue(skipped.Skipped, "the second caller sees the lease and does nothing");
        Assert.IsFalse(ran.Skipped);
        Assert.AreEqual(2, rig.Groups.DeleteAttempts.Count, "each lab is deleted once, by one run");
        Assert.AreEqual(2, ran.Deleted.Count);
        Assert.AreEqual(0, skipped.Deleted.Count);
        Assert.AreEqual(1, rig.Notifier.Sent.Count, "one email, not two");
    }

    [TestMethod]
    public async Task Emergency_LeaseHeldByAnotherRun_IsSkipped_WithNoDeletesAndNoEmail()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        await using var held = await rig.Leases.TryAcquireAsync(EmergencyStopper.LeaseNameFor(EmergencyLevel.Labs), TimeSpan.FromMinutes(5));
        Assert.IsNotNull(held);

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");

        Assert.IsTrue(result.Skipped);
        Assert.AreEqual(0, rig.Groups.DeleteAttempts.Count);
        Assert.AreEqual(0, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    public async Task Emergency_LeaseReleased_AfterTheRun_SoTheNextRunWorks()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));

        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "first");
        rig.Groups.With(ActiveLab("rg-pe-lab-b"));
        var second = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "second");

        Assert.IsFalse(second.Skipped);
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-b" }, second.Deleted.ToList());
    }

    [TestMethod]
    public async Task Emergency_LeaseCannotBeTaken_StillRunsTheStop_AndReportsTheError()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        rig.Table.Failure = new RequestFailedException(404, "TableNotFound for " + Sensitive.Email);

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");

        Assert.IsFalse(result.Skipped, "a lease that cannot be taken must never block the stop");
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-a" }, result.Deleted.ToList());
        Assert.IsNotNull(result.LeaseError);
        Sensitive.AssertClean(result.LeaseError);
        Assert.IsTrue(result.HasProblems);
        Assert.IsTrue(rig.Notifier.Sent.Count >= 1);
        Sensitive.AssertClean(string.Join(" ", rig.Notifier.Sent.Select(s => s.Subject + " " + s.Text)));
    }

    // ---- failures are retried by the adapter, reported here, once ----

    [TestMethod]
    public async Task Emergency_OneDeleteFails_TheOthersStillGo_AndTheFailureIsReported()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-locked"), ActiveLab("rg-pe-lab-c"));
        rig.Groups.DeleteBehavior = name => name == "rg-pe-lab-locked" ? DeleteResult.Failed("The scope is locked and cannot be deleted.") : null;

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");

        CollectionAssert.AreEquivalent(new[] { "rg-pe-lab-a", "rg-pe-lab-c" }, result.Deleted.ToList());
        Assert.AreEqual("rg-pe-lab-locked", result.Failed.Single().Name);
        Assert.IsTrue(result.HasProblems);
        Assert.IsTrue(rig.Notifier.Sent.Any(s => s.Text.Contains("locked", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Emergency_RepeatedFailure_IsReportedOncePerGroupPerNzDay()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-locked"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("The scope is locked and cannot be deleted.");

        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "run 1");
        var afterFirst = rig.Notifier.Sent.Count;
        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "run 2");
        rig.Time.Now = Now.AddHours(1);
        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "run 3");

        Assert.IsGreaterThanOrEqualTo(1, afterFirst);
        Assert.AreEqual(afterFirst, rig.Notifier.Sent.Count, "the same stuck group is not emailed again on the same New Zealand day");

        rig.Time.Now = Now.AddDays(1);
        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "next day");
        Assert.IsGreaterThan(afterFirst, rig.Notifier.Sent.Count, "a new day is reported again");
    }

    [TestMethod]
    public async Task Emergency_ListFails_WithCredentialError_IsReportedRedacted_NothingDeleted_NothingThrown()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        rig.Groups.ListFailure = new RequestFailedException(403, Sensitive.AuthorizationFailedMessage());

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");

        Assert.IsTrue(result.HasProblems);
        Assert.AreEqual(0, rig.Groups.DeleteAttempts.Count);
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
        Sensitive.AssertClean(rig.Notifier.Sent[0].Subject + " " + rig.Notifier.Sent[0].Text);
        foreach (var line in rig.Log.Lines)
        {
            Sensitive.AssertClean(line);
        }
    }

    [TestMethod]
    public async Task Emergency_DeleteThrows_IsAFailureForThatGroup_NotACrash()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"));
        rig.Groups.DeleteBehavior = name => name == "rg-pe-lab-a" ? throw new InvalidOperationException("boom " + Sensitive.Email) : null;

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");

        CollectionAssert.AreEqual(new[] { "rg-pe-lab-b" }, result.Deleted.ToList());
        Assert.AreEqual("rg-pe-lab-a", result.Failed.Single().Name);
        Sensitive.AssertClean(result.Failed.Single().Reason);
    }

    // ---- not noisy ----

    [TestMethod]
    public async Task Emergency_NothingToDelete_SendsOneNoticePerDay_NotOnePerRun()
    {
        var rig = WithLabs();

        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "hourly check");
        rig.Time.Now = Now.AddHours(1);
        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "hourly check");
        rig.Time.Now = Now.AddHours(2);
        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "hourly check");

        Assert.AreEqual(1, rig.Notifier.Sent.Count);
        StringAssert.Contains(rig.Notifier.Sent[0].Subject, "nothing to delete", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Emergency_AfterLabsWereDeleted_TheIdleNoticeSameDayIsNotAddedOnTop()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));

        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "run 1");
        rig.Time.Now = Now.AddHours(1);
        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "run 2: nothing left");

        Assert.AreEqual(1, rig.Notifier.Sent.Count, "one 'labs deleted' email, no 'nothing to delete' email the same day");
        StringAssert.Contains(rig.Notifier.Sent[0].Subject, "deleted", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Emergency_TriggerText_IsInTheEmail()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));

        await rig.Emergency.RunAsync(EmergencyLevel.Labs, "month-to-date spend NZ$6.20 is 62% of the budget");

        StringAssert.Contains(rig.Notifier.Sent[0].Text, "NZ$6.20", StringComparison.Ordinal);
    }

    // ---- fix round 1 (I1): labs-off and core-off do not block each other ----

    [TestMethod]
    [Timeout(10000)]
    public async Task Emergency_LabsRunning_CoreRequestStillStopsCore()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        rig.CoreApps.Result = new CoreAppsResult(new[] { "api" }, Array.Empty<string>(), "Stopped 1 core app.");
        var release = new TaskCompletionSource();
        rig.Groups.DeleteGate = release.Task;

        var labs = rig.Emergency.RunAsync(EmergencyLevel.Labs, "60% budget alert");
        var core = rig.Emergency.RunAsync(EmergencyLevel.Core, "80% budget alert");
        release.SetResult();
        var labsResult = await labs;
        var coreResult = await core;

        Assert.IsFalse(labsResult.Skipped);
        Assert.IsFalse(coreResult.Skipped, "the stronger request must never be swallowed by the weaker one that is running");
        Assert.AreEqual(1, rig.CoreApps.StopCalls, "the core apps were stopped");
        CollectionAssert.AreEqual(new[] { "api" }, coreResult.Core!.Stopped.ToList());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Emergency_CoreRunning_LabsRequestIsNotSkippedEither()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        var release = new TaskCompletionSource();
        rig.Groups.DeleteGate = release.Task;

        var core = rig.Emergency.RunAsync(EmergencyLevel.Core, "80%");
        var labs = rig.Emergency.RunAsync(EmergencyLevel.Labs, "60%");
        release.SetResult();

        Assert.IsFalse((await labs).Skipped);
        Assert.IsFalse((await core).Skipped);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Emergency_TwoRequestsForTheSameLevel_StillDoOneRun()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        var release = new TaskCompletionSource();
        rig.Groups.DeleteGate = release.Task;

        var first = rig.Emergency.RunAsync(EmergencyLevel.Core, "80%");
        var second = await rig.Emergency.RunAsync(EmergencyLevel.Core, "80% again");
        release.SetResult();
        await first;

        Assert.IsTrue(second.Skipped);
        Assert.AreEqual(1, rig.CoreApps.StopCalls);
    }

    [TestMethod]
    public void LeaseNames_DifferPerLevel_AndAreSafeTableKeys()
    {
        var labs = EmergencyStopper.LeaseNameFor(EmergencyLevel.Labs);
        var core = EmergencyStopper.LeaseNameFor(EmergencyLevel.Core);

        Assert.AreNotEqual(labs, core);
        Assert.IsTrue((labs + core).All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
    }

    // ---- fix round 1 (I2): a stop that is cancelled or interrupted is reported, and the lease is kept while it works ----

    [TestMethod]
    public async Task Emergency_CancelledAfterTheFirstDelete_IsReported_WithWhatWasAndWasNotDeleted()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"), ActiveLab("rg-pe-lab-c"));
        using var cts = new CancellationTokenSource();
        rig.Groups.DeleteBehavior = name =>
        {
            if (name == "rg-pe-lab-a")
            {
                cts.Cancel();
            }

            return null;
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Emergency.RunAsync(EmergencyLevel.Labs, "test", cts.Token));

        Assert.AreEqual(1, rig.Groups.DeleteAttempts.Count, "nothing more is attempted once cancelled");
        var mail = rig.Notifier.Sent.Single();
        StringAssert.Contains(mail.Subject, "interrupted", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(mail.Text, "rg-pe-lab-a", StringComparison.Ordinal);
        StringAssert.Contains(mail.Text, "rg-pe-lab-b", StringComparison.Ordinal);
        StringAssert.Contains(mail.Text, "rg-pe-lab-c", StringComparison.Ordinal);
        StringAssert.Contains(mail.Text, "NOT", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Emergency_Cancelled_ReleasesTheLease_SoTheNextRunCanFinish()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"));
        using var cts = new CancellationTokenSource();
        rig.Groups.DeleteBehavior = _ =>
        {
            cts.Cancel();
            return null;
        };
        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Emergency.RunAsync(EmergencyLevel.Labs, "test", cts.Token));
        rig.Groups.DeleteBehavior = null;

        var second = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "second");

        Assert.IsFalse(second.Skipped);
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-b" }, second.Deleted.ToList());
    }

    [TestMethod]
    public async Task Emergency_CancelledBeforeAnythingHappened_StillTellsTheOwner()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        using var cts = new CancellationTokenSource();
        rig.Groups.ListFailure = new OperationCanceledException(cts.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Emergency.RunAsync(EmergencyLevel.Labs, "test", cts.Token));

        StringAssert.Contains(rig.Notifier.Sent.Single().Subject, "interrupted", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Emergency_LongStop_KeepsItsLease_ByRenewingBeforeEachDelete()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"), ActiveLab("rg-pe-lab-c"));
        var heldDuringTheThirdDelete = false;
        rig.Groups.DeleteBehavior = name =>
        {
            // each delete "takes" 12 minutes: by the third one 24 minutes have passed, more than the 15-minute lease
            rig.Time.Now = rig.Time.Now.AddMinutes(12);
            if (name == "rg-pe-lab-c")
            {
                heldDuringTheThirdDelete =
                    rig.Leases.TryAcquireAsync(EmergencyStopper.LeaseNameFor(EmergencyLevel.Labs), TimeSpan.FromMinutes(1)).GetAwaiter().GetResult() is null;
            }

            return null;
        };

        var result = await rig.Emergency.RunAsync(EmergencyLevel.Labs, "test");

        Assert.AreEqual(3, result.Deleted.Count);
        Assert.IsTrue(heldDuringTheThirdDelete, "no second run could start while the first was still deleting");
    }

    [TestMethod]
    public async Task Emergency_LeaseRenewalFails_TheStopCarriesOn()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"));
        var stopper = new EmergencyStopper(rig.Groups, rig.CoreApps, new RenewFailsLeases(), rig.Requests, rig.Alerts, rig.Time, rig.Log);

        var result = await stopper.RunAsync(EmergencyLevel.Labs, "test");

        Assert.AreEqual(2, result.Deleted.Count);
        Assert.IsTrue(rig.Log.Contains("renew"));
    }

    // ---- fix round 1 (I2): the request is written down, and finished by the reaper if the stop dies ----

    [TestMethod]
    public async Task RunRequested_WhenItSucceeds_ClearsTheRequest()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        await rig.Requests.RequestAsync(EmergencyLevel.Labs, rig.Time.Now);
        rig.Time.Now = Now.AddSeconds(5);

        var result = await rig.Emergency.RunRequestedAsync(EmergencyLevel.Labs, "http");

        Assert.IsFalse(result.Skipped);
        Assert.AreEqual(0, (await rig.Requests.PendingAsync(rig.Time.Now)).Count);
    }

    [TestMethod]
    public async Task RunRequested_WhenAGroupCouldNotBeDeleted_KeepsTheRequest_SoTheReaperRetries()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-locked"));
        rig.Groups.DeleteBehavior = _ => DeleteResult.Failed("locked", DeleteFailureKind.Conflict);
        await rig.Requests.RequestAsync(EmergencyLevel.Labs, rig.Time.Now);
        rig.Time.Now = Now.AddSeconds(5);

        await rig.Emergency.RunRequestedAsync(EmergencyLevel.Labs, "http");

        Assert.AreEqual(1, (await rig.Requests.PendingAsync(rig.Time.Now)).Count);
    }

    [TestMethod]
    public async Task RunRequested_WhenSkippedBecauseAnotherRunHoldsTheLease_KeepsTheRequest()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        await using var held = await rig.Leases.TryAcquireAsync(EmergencyStopper.LeaseNameFor(EmergencyLevel.Labs), TimeSpan.FromMinutes(5));
        await rig.Requests.RequestAsync(EmergencyLevel.Labs, rig.Time.Now);
        rig.Time.Now = Now.AddSeconds(5);

        var result = await rig.Emergency.RunRequestedAsync(EmergencyLevel.Labs, "http");

        Assert.IsTrue(result.Skipped);
        Assert.AreEqual(1, (await rig.Requests.PendingAsync(rig.Time.Now)).Count);
    }

    [TestMethod]
    public async Task RunRequested_WhenCancelled_KeepsTheRequest_AndTheReaperFinishesIt()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"), ActiveLab("rg-pe-lab-b"));
        await rig.Requests.RequestAsync(EmergencyLevel.Labs, rig.Time.Now);
        rig.Time.Now = Now.AddSeconds(5);
        using var cts = new CancellationTokenSource();
        rig.Groups.DeleteBehavior = _ =>
        {
            cts.Cancel();
            return null;
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Emergency.RunRequestedAsync(EmergencyLevel.Labs, "http", cts.Token));
        Assert.AreEqual(1, (await rig.Requests.PendingAsync(rig.Time.Now)).Count);

        rig.Groups.DeleteBehavior = null;
        rig.Time.Now = Now.AddMinutes(10);
        var finished = await rig.Emergency.RunPendingAsync();

        Assert.AreEqual(1, finished.Count);
        CollectionAssert.AreEqual(new[] { "rg-pe-lab-b" }, finished[0].Deleted.ToList());
        Assert.AreEqual(0, (await rig.Requests.PendingAsync(rig.Time.Now)).Count);
        Assert.IsEmpty(rig.Groups.Current);
    }

    [TestMethod]
    public async Task RunPending_NothingPending_DoesNothing()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));

        var finished = await rig.Emergency.RunPendingAsync();

        Assert.AreEqual(0, finished.Count);
        Assert.AreEqual(0, rig.Groups.DeleteAttempts.Count);
    }

    [TestMethod]
    public async Task RunPending_CoreAndLabsBothPending_RunsCoreOnce_AndClearsBoth()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        await rig.Requests.RequestAsync(EmergencyLevel.Labs, rig.Time.Now);
        await rig.Requests.RequestAsync(EmergencyLevel.Core, rig.Time.Now);
        rig.Time.Now = Now.AddMinutes(1);

        var finished = await rig.Emergency.RunPendingAsync();

        Assert.AreEqual(1, finished.Count);
        Assert.AreEqual(EmergencyLevel.Core, finished[0].Level);
        Assert.AreEqual(1, rig.CoreApps.StopCalls);
        Assert.AreEqual(0, (await rig.Requests.PendingAsync(rig.Time.Now)).Count, "core-off includes labs-off");
    }

    private sealed class RenewFailsLeases : ILeases
    {
        public Task<ILease?> TryAcquireAsync(string name, TimeSpan duration, CancellationToken cancellationToken = default) =>
            Task.FromResult<ILease?>(new Handle(name));

        private sealed class Handle : ILease
        {
            public Handle(string name) => Name = name;

            public string Name { get; }

            public DateTimeOffset ExpiresUtc => DateTimeOffset.MaxValue;

            public Task<bool> RenewAsync(TimeSpan duration, CancellationToken cancellationToken = default) =>
                throw new InvalidOperationException("table down");

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    // ---- fix round 2: the emergency email is not cancelled by the shutdown that interrupted the stop ----

    private sealed class HostShutsDownWhileSending : INotifier
    {
        private readonly CancellationTokenSource _host;
        private int _calls;

        public HostShutsDownWhileSending(CancellationTokenSource host) => _host = host;

        public List<string> Delivered { get; } = new();

        public Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                _host.Cancel(); // the host starts shutting down while the first emergency email is going out
            }

            cancellationToken.ThrowIfCancellationRequested();
            Delivered.Add(subject);
            return Task.FromResult(new NotifyResult(true, "Test", Array.Empty<string>()));
        }
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Emergency_HostShutdownWhileTheEmailIsGoingOut_StillSendsIt_AndTheRunCompletes()
    {
        var rig = WithLabs(ActiveLab("rg-pe-lab-a"));
        using var host = new CancellationTokenSource();
        var notifier = new HostShutsDownWhileSending(host);
        var alerts = new AlertCenter(notifier, rig.Gate, rig.Log);
        var stopper = new EmergencyStopper(rig.Groups, rig.CoreApps, rig.Leases, rig.Requests, alerts, rig.Time, rig.Log);

        var result = await stopper.RunAsync(EmergencyLevel.Labs, "test", host.Token);

        Assert.AreEqual(1, result.Deleted.Count);
        Assert.IsTrue(notifier.Delivered.Any(s => s.Contains("EMERGENCY labs-off", StringComparison.Ordinal)), "the owner hears it even though the host is shutting down");
    }
}
