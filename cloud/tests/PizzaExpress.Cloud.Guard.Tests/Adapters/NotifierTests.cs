using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

[TestClass]
public class NotifierTests
{
    private sealed class FakeTransport : IEmailTransport
    {
        public Exception? Failure { get; set; }

        public List<(string Subject, string Text)> Sent { get; } = new();

        public Task SendAsync(string subject, string plainText, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Sent.Add((subject, plainText));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeNotifier : INotifier
    {
        private readonly NotifyResult? _result;
        private readonly Exception? _failure;

        public FakeNotifier(NotifyResult? result = null, Exception? failure = null)
        {
            _result = result;
            _failure = failure;
        }

        public int Calls { get; private set; }

        public Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default)
        {
            Calls++;
            return _failure is not null ? throw _failure : Task.FromResult(_result!);
        }
    }

    private static NotifyResult Ok(string channel) => new(true, channel, Array.Empty<string>());

    private static NotifyResult Bad(string channel, string why) => new(false, null, new[] { channel + ": " + why });

    // ---- email notifier ----

    [TestMethod]
    public async Task Email_Success_ReportsTheChannel()
    {
        var transport = new FakeTransport();

        var result = await new EmailNotifier(transport).SendAsync("Daily summary", "all fine");

        Assert.IsTrue(result.Sent);
        Assert.AreEqual(EmailNotifier.AcsChannelName, result.Channel);
        Assert.AreEqual(0, result.Failures.Count);
        Assert.AreEqual(("Daily summary", "all fine"), transport.Sent.Single());
    }

    [TestMethod]
    public async Task Email_AzureFails_ReturnsNotSentWithReason_DoesNotThrow()
    {
        var transport = new FakeTransport { Failure = new RequestFailedException(403, "Denied By Resource Provider") };

        var result = await new EmailNotifier(transport).SendAsync("s", "t");

        Assert.IsFalse(result.Sent);
        Assert.IsNull(result.Channel);
        Assert.AreEqual(1, result.Failures.Count);
        StringAssert.Contains(result.Failures[0], EmailNotifier.AcsChannelName, StringComparison.Ordinal);
        StringAssert.Contains(result.Failures[0], "403", StringComparison.Ordinal);
        StringAssert.Contains(result.Failures[0], "Denied By Resource Provider", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Email_AnyOtherFailure_AlsoReturnedNotThrown()
    {
        var transport = new FakeTransport { Failure = new InvalidOperationException("bad endpoint") };

        var result = await new EmailNotifier(transport).SendAsync("s", "t");

        Assert.IsFalse(result.Sent);
        StringAssert.Contains(result.Failures[0], "bad endpoint", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Email_Cancellation_Propagates()
    {
        var transport = new FakeTransport { Failure = new OperationCanceledException() };

        await Assert.ThrowsAsync<OperationCanceledException>(() => new EmailNotifier(transport).SendAsync("s", "t"));
    }

    [TestMethod]
    public async Task Email_SubjectWithNewlines_IsOneLine_AndBlankSubjectOrTextRefused()
    {
        var transport = new FakeTransport();
        var notifier = new EmailNotifier(transport);

        await notifier.SendAsync("line one\r\nBcc: injected", "body");

        Assert.IsFalse(transport.Sent[0].Subject.Contains('\n', StringComparison.Ordinal));
        Assert.IsFalse(transport.Sent[0].Subject.Contains('\r', StringComparison.Ordinal));
        await Assert.ThrowsAsync<ArgumentException>(() => notifier.SendAsync(" ", "body"));
        await Assert.ThrowsAsync<ArgumentException>(() => notifier.SendAsync("subject", string.Empty));
    }

    // ---- fallback ----

    [TestMethod]
    public async Task Fallback_FirstWorks_SecondNotTried()
    {
        var first = new FakeNotifier(Ok("ACS"));
        var second = new FakeNotifier(Ok("backup"));

        var result = await new FallbackNotifier(first, second).SendAsync("s", "t");

        Assert.IsTrue(result.Sent);
        Assert.AreEqual("ACS", result.Channel);
        Assert.AreEqual(1, first.Calls);
        Assert.AreEqual(0, second.Calls, "one message must not be sent twice");
    }

    [TestMethod]
    public async Task Fallback_FirstFails_SecondDelivers_ReportsWhichWorkedAndWhatFailed()
    {
        var first = new FakeNotifier(Bad("ACS", "403 denied"));
        var second = new FakeNotifier(Ok("backup"));

        var result = await new FallbackNotifier(first, second).SendAsync("s", "t");

        Assert.IsTrue(result.Sent);
        Assert.AreEqual("backup", result.Channel);
        Assert.AreEqual(1, result.Failures.Count);
        StringAssert.Contains(result.Failures[0], "403 denied", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Fallback_FirstThrows_StillTriesTheSecond()
    {
        var first = new FakeNotifier(failure: new InvalidOperationException("bug in channel one"));
        var second = new FakeNotifier(Ok("backup"));

        var result = await new FallbackNotifier(first, second).SendAsync("s", "t");

        Assert.IsTrue(result.Sent);
        Assert.AreEqual("backup", result.Channel);
        StringAssert.Contains(result.Failures[0], "bug in channel one", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Fallback_AllFail_NotSent_WithEveryReason()
    {
        var first = new FakeNotifier(Bad("ACS", "denied"));
        var second = new FakeNotifier(Bad("backup", "unreachable"));

        var result = await new FallbackNotifier(first, second).SendAsync("s", "t");

        Assert.IsFalse(result.Sent);
        Assert.IsNull(result.Channel);
        Assert.AreEqual(2, result.Failures.Count);
        StringAssert.Contains(result.ToString(), "NOT SENT", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Fallback_Cancellation_Propagates()
    {
        var first = new FakeNotifier(failure: new OperationCanceledException());
        var second = new FakeNotifier(Ok("backup"));

        await Assert.ThrowsAsync<OperationCanceledException>(() => new FallbackNotifier(first, second).SendAsync("s", "t"));
        Assert.AreEqual(0, second.Calls);
    }

    [TestMethod]
    public void Fallback_NeedsAtLeastOneChannel_AndNoNulls()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new FallbackNotifier());
        Assert.ThrowsExactly<ArgumentException>(() => new FallbackNotifier(new FakeNotifier(Ok("x")), null!));
    }

    [TestMethod]
    public void Email_NullTransport_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new EmailNotifier(null!));
}
