using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

[TestClass]
public class AlertingTests
{
    // ---- AlertGate: one notification per key per New Zealand day ----

    [TestMethod]
    public async Task AlertGate_FirstClaimWins_SecondSameDayLoses()
    {
        var table = new InMemoryStateTable();
        var gate = new AlertGate(table, new FakeTime(NzLocal(2026, 12, 22, 10, 0)));

        Assert.IsTrue(await gate.ClaimAsync("delete-failed:rg-pe-lab-a"));
        Assert.IsFalse(await gate.ClaimAsync("delete-failed:rg-pe-lab-a"));
        Assert.IsTrue(await gate.ClaimAsync("delete-failed:rg-pe-lab-b"), "another key is independent");
    }

    [TestMethod]
    public async Task AlertGate_NextNzDay_ClaimsAgain_EvenJustAfterMidnight()
    {
        var time = new FakeTime(NzLocal(2026, 12, 22, 23, 59));
        var gate = new AlertGate(new InMemoryStateTable(), time);

        Assert.IsTrue(await gate.ClaimAsync("stale:Reaper B"));
        time.Now = NzLocal(2026, 12, 23, 0, 1);
        Assert.IsTrue(await gate.ClaimAsync("stale:Reaper B"), "a new New Zealand day is a new day, whatever UTC says");
        Assert.IsFalse(await gate.ClaimAsync("stale:Reaper B"));
    }

    [TestMethod]
    public async Task AlertGate_KeysWithOddCharacters_AreSafeTableKeys()
    {
        var table = new InMemoryStateTable();
        var gate = new AlertGate(table, new FakeTime(TestData.Now));

        Assert.IsTrue(await gate.ClaimAsync("a/b\\c#d?e " + new string('x', 400)));
        Assert.IsFalse(await gate.ClaimAsync("a/b\\c#d?e " + new string('x', 400)));
    }

    [TestMethod]
    public async Task AlertGate_TableFailure_FailsOpen_SoTheAlertIsSent()
    {
        var table = new InMemoryStateTable { Failure = new InvalidOperationException("table down") };
        var gate = new AlertGate(table, new FakeTime(TestData.Now));

        Assert.IsTrue(await gate.ClaimAsync("anything"), "when unsure, send: a repeat is better than silence");
        Assert.IsTrue(await gate.ClaimAsync("anything"));
    }

    [TestMethod]
    public async Task AlertGate_Release_AllowsAClaimAgain_AndReleasingNothingIsHarmless()
    {
        var gate = new AlertGate(new InMemoryStateTable(), new FakeTime(TestData.Now));

        Assert.IsTrue(await gate.ClaimAsync("k"));
        Assert.IsFalse(await gate.ClaimAsync("k"));
        await gate.ReleaseAsync("k");
        Assert.IsTrue(await gate.ClaimAsync("k"), "released: the next run may report it");
        await gate.ReleaseAsync("never-claimed");
    }

    [TestMethod]
    public async Task AlertGate_ReleaseFailure_IsSwallowed()
    {
        var table = new InMemoryStateTable();
        var gate = new AlertGate(table, new FakeTime(TestData.Now));
        Assert.IsTrue(await gate.ClaimAsync("k"));
        table.Failure = new InvalidOperationException("table down");

        await gate.ReleaseAsync("k");
    }

    // ---- LogAlertNotifier: the second channel (ruling R-C11) ----

    [TestMethod]
    public async Task LogAlertNotifier_WritesOneGuardAlertLine()
    {
        var lines = new List<string>();
        var notifier = new LogAlertNotifier(lines.Add);

        var result = await notifier.SendAsync("Lab deleted", "line one\nline two\r\n  line three");

        Assert.IsTrue(result.Sent);
        Assert.AreEqual(1, lines.Count);
        StringAssert.StartsWith(lines[0], GuardSettings.AlertLogPrefix, StringComparison.Ordinal);
        Assert.AreEqual("GUARD-ALERT", GuardSettings.AlertLogPrefix);
        Assert.DoesNotContain("\n", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("\r", lines[0], StringComparison.Ordinal);
        StringAssert.Contains(lines[0], "Lab deleted", StringComparison.Ordinal);
        StringAssert.Contains(lines[0], "line one line two line three", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task LogAlertNotifier_RedactsAndTruncates()
    {
        var lines = new List<string>();
        var notifier = new LogAlertNotifier(lines.Add, maxLength: 300);

        await notifier.SendAsync("Failure for " + Sensitive.Email, "scope /subscriptions/" + Sensitive.SubscriptionId + "/resourceGroups/x " + new string('z', 2000));

        Sensitive.AssertClean(lines[0]);
        Assert.IsLessThanOrEqualTo(300, lines[0].Length);
        StringAssert.StartsWith(lines[0], "GUARD-ALERT", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task LogAlertNotifier_WriterThrows_IsReportedNotThrown()
    {
        var notifier = new LogAlertNotifier(_ => throw new InvalidOperationException("log sink gone"));

        var result = await notifier.SendAsync("s", "t");

        Assert.IsFalse(result.Sent);
        StringAssert.Contains(result.ToString(), "log sink gone", StringComparison.Ordinal);
    }

    // ---- BroadcastNotifier: GitHub mode writes the log line AND emails ----

    [TestMethod]
    public async Task BroadcastNotifier_SendsToEveryChannel_AndIsSentWhenAnyDelivers()
    {
        var email = new RecordingNotifier { Fail = true, Channel = "Email" };
        var log = new RecordingNotifier { Channel = "Log" };

        var result = await new BroadcastNotifier(email, log).SendAsync("s", "t");

        Assert.IsTrue(result.Sent);
        Assert.AreEqual(1, log.Sent.Count);
        StringAssert.Contains(result.ToString(), "Email: it is broken", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task BroadcastNotifier_AllFail_IsNotSent()
    {
        var a = new RecordingNotifier { Fail = true, Channel = "A" };
        var b = new RecordingNotifier { Fail = true, Channel = "B" };

        var result = await new BroadcastNotifier(a, b).SendAsync("s", "t");

        Assert.IsFalse(result.Sent);
    }

    // ---- AlertCenter ----

    [TestMethod]
    public async Task AlertCenter_Raise_SendsOnce_ThenSuppressesTheRepeat()
    {
        var rig = new Rig();

        var first = await rig.Alerts.RaiseAsync("k", "Subject", "Body");
        var second = await rig.Alerts.RaiseAsync("k", "Subject", "Body");

        Assert.IsTrue(first.Raised);
        Assert.IsTrue(first.Delivery!.Sent);
        Assert.IsFalse(second.Raised);
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
        Assert.IsTrue(rig.Log.Contains("already reported today"));
    }

    [TestMethod]
    public async Task AlertCenter_NotDelivered_IsStillRaised_AndLoggedAsAnError()
    {
        var rig = new Rig();
        rig.Notifier.Fail = true;

        var outcome = await rig.Alerts.RaiseAsync("k", "Subject", "Body");

        Assert.IsTrue(outcome.Raised);
        Assert.IsFalse(outcome.Delivery!.Sent);
        Assert.IsTrue(rig.Log.Lines.Any(l => l.StartsWith("ERROR", StringComparison.Ordinal) && l.Contains("NOT DELIVERED", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task AlertCenter_NothingDelivered_ReleasesTheDailyClaim_SoTheNextRunTriesAgain()
    {
        var rig = new Rig();
        rig.Notifier.Fail = true;

        var first = await rig.Alerts.RaiseAsync("k", "Subject", "Body");
        rig.Notifier.Fail = false;
        var second = await rig.Alerts.RaiseAsync("k", "Subject", "Body");
        var third = await rig.Alerts.RaiseAsync("k", "Subject", "Body");

        Assert.IsTrue(first.Raised);
        Assert.IsFalse(first.Delivery!.Sent);
        Assert.IsTrue(second.Raised, "the slot was given back because nothing was delivered");
        Assert.IsTrue(second.Delivery!.Sent);
        Assert.IsFalse(third.Raised, "delivered once: now it is once for the day");
        Assert.AreEqual(1, rig.Notifier.Sent.Count);
    }

    [TestMethod]
    public async Task AlertCenter_NotifierThrows_ReleasesTheClaimToo()
    {
        var table = new InMemoryStateTable();
        var gate = new AlertGate(table, new FakeTime(TestData.Now));
        var center = new AlertCenter(new ThrowingNotifier(), gate, new ListLog());

        await center.RaiseAsync("k", "s", "t");

        Assert.IsTrue(await gate.ClaimAsync("k"), "an alert that reached nobody must not use up the day's slot");
    }

    // ---- fix round 2: a cancelled send is "nothing delivered", never a used-up claim ----

    private sealed class CancelsWhileSending : INotifier
    {
        private readonly CancellationTokenSource _source;

        public CancelsWhileSending(CancellationTokenSource source) => _source = source;

        public Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default)
        {
            _source.Cancel(); // the host starts shutting down while the email is being sent
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new NotifyResult(true, "never", Array.Empty<string>()));
        }
    }

    private sealed class SpyGate : IAlertGate
    {
        public CancellationToken ReleaseToken { get; private set; } = new CancellationToken(true);

        public int Releases { get; private set; }

        public Task<bool> ClaimAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task ReleaseAsync(string key, CancellationToken cancellationToken = default)
        {
            Releases++;
            ReleaseToken = cancellationToken;
            return Task.CompletedTask;
        }
    }

    [TestMethod]
    public async Task AlertCenter_CancelledDuringTheSend_ReleasesTheClaim_AndTheNextRunSends()
    {
        var gate = new AlertGate(new InMemoryStateTable(), new FakeTime(TestData.Now));
        using var cts = new CancellationTokenSource();
        var cancelled = new AlertCenter(new CancelsWhileSending(cts), gate, new ListLog());

        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled.RaiseAsync("emergency", "EMERGENCY labs-off", "2 labs deleted", cts.Token));

        var notifier = new RecordingNotifier();
        var next = await new AlertCenter(notifier, gate, new ListLog()).RaiseAsync("emergency", "EMERGENCY labs-off", "2 labs deleted");
        Assert.IsTrue(next.Raised, "the cancelled run never told anybody, so the day's slot is still free");
        Assert.AreEqual(1, notifier.Sent.Count);
    }

    [TestMethod]
    public async Task AlertCenter_ReleasesOnATokenThatCannotBeCancelled_SoACancelledRunStillGivesTheClaimBack()
    {
        var spy = new SpyGate();
        using var cts = new CancellationTokenSource();
        var cancelled = new AlertCenter(new CancelsWhileSending(cts), spy, new ListLog());
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled.RaiseAsync("k", "s", "t", cts.Token));
        Assert.AreEqual(1, spy.Releases);
        Assert.IsFalse(spy.ReleaseToken.CanBeCanceled, "the release itself must not be cancelled by the cancellation it is cleaning up after");

        var failing = new AlertCenter(new RecordingNotifier { Fail = true }, spy, new ListLog());
        using var already = new CancellationTokenSource();
        await failing.RaiseAsync("k", "s", "t", already.Token);
        Assert.AreEqual(2, spy.Releases);
        Assert.IsFalse(spy.ReleaseToken.CanBeCanceled);
    }

    [TestMethod]
    public async Task AlertCenter_CancelledBeforeTheClaimWasTaken_ReleasesNothing()
    {
        var spy = new SpyGate();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var center = new AlertCenter(new RecordingNotifier(), new CancelsOnClaim(spy), new ListLog());

        await Assert.ThrowsAsync<OperationCanceledException>(() => center.RaiseAsync("k", "s", "t", cts.Token));

        Assert.AreEqual(0, spy.Releases, "nothing was claimed, so there is nothing to give back");
    }

    private sealed class CancelsOnClaim : IAlertGate
    {
        private readonly SpyGate _inner;

        public CancelsOnClaim(SpyGate inner) => _inner = inner;

        public Task<bool> ClaimAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<bool>(new CancellationToken(true));

        public Task ReleaseAsync(string key, CancellationToken cancellationToken = default) => _inner.ReleaseAsync(key, cancellationToken);
    }

    [TestMethod]
    public async Task AlertCenter_RedactsSubjectAndBody()
    {
        var rig = new Rig();

        await rig.Alerts.RaiseAsync("k", "Failed for " + Sensitive.Email, "scope /subscriptions/" + Sensitive.SubscriptionId + "/resourceGroups/x");

        var sent = rig.Notifier.Sent.Single();
        Sensitive.AssertClean(sent.Subject);
        Sensitive.AssertClean(sent.Text);
    }

    [TestMethod]
    public async Task AlertCenter_NotifierThrows_DoesNotThrow()
    {
        var gate = new AlertGate(new InMemoryStateTable(), new FakeTime(TestData.Now));
        var center = new AlertCenter(new ThrowingNotifier(), gate, new ListLog());

        var outcome = await center.RaiseAsync("k", "s", "t");

        Assert.IsTrue(outcome.Raised);
        Assert.IsFalse(outcome.Delivery!.Sent);
    }

    // ---- the log writer redacts ----

    [TestMethod]
    public void RedactingGuardLog_MasksSensitiveText()
    {
        var inner = new ListLog();
        IGuardLog log = new RedactingGuardLog(inner);

        log.Info("a " + Sensitive.Email);
        log.Warning("b /subscriptions/" + Sensitive.SubscriptionId + "/resourceGroups/x");
        log.Error("c " + Sensitive.SubscriptionId);

        Assert.AreEqual(3, inner.Lines.Count);
        foreach (var line in inner.Lines)
        {
            Sensitive.AssertClean(line);
        }
    }

    private sealed class ThrowingNotifier : INotifier
    {
        public Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("kaboom");
    }
}
