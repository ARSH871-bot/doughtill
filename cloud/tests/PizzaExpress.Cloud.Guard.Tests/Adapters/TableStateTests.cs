using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

[TestClass]
public class TableStateTests
{
    // ---- heartbeats ----

    [TestMethod]
    public async Task Heartbeats_RecordThenRead_ReturnsEachExpectedReaperInOrder()
    {
        var table = new InMemoryStateTable();
        var heartbeats = new Heartbeats(table);
        var when = TestData.Now.AddMinutes(-7);

        await heartbeats.RecordAsync(GuardSettings.ExpectedReapers[0], when);

        var all = await heartbeats.ReadAllAsync();

        Assert.AreEqual(GuardSettings.ExpectedReapers.Count, all.Count);
        Assert.AreEqual(GuardSettings.ExpectedReapers[0], all[0].Name);
        Assert.AreEqual(when, all[0].LastRunUtc);
        Assert.AreEqual(GuardSettings.ExpectedReapers[1], all[1].Name);
        Assert.IsNull(all[1].LastRunUtc, "a reaper with no record has never reported: null, not a made-up time");
    }

    [TestMethod]
    public async Task Heartbeats_RecordAgain_OverwritesWithTheLatest()
    {
        var heartbeats = new Heartbeats(new InMemoryStateTable());
        var name = GuardSettings.ExpectedReapers[1];

        await heartbeats.RecordAsync(name, TestData.Now.AddHours(-3));
        await heartbeats.RecordAsync(name, TestData.Now);

        Assert.AreEqual(TestData.Now, (await heartbeats.ReadAllAsync())[1].LastRunUtc);
    }

    [TestMethod]
    public async Task Heartbeats_ExoticOffset_IsStoredAsTheSameInstant()
    {
        var heartbeats = new Heartbeats(new InMemoryStateTable());
        var when = new DateTimeOffset(2026, 12, 22, 16, 0, 0, TimeSpan.FromHours(13));

        await heartbeats.RecordAsync(GuardSettings.ExpectedReapers[0], when);

        Assert.AreEqual(when.ToUniversalTime(), (await heartbeats.ReadAllAsync())[0].LastRunUtc!.Value.ToUniversalTime());
    }

    [TestMethod]
    public async Task Heartbeats_UnknownReaperName_Refused_SoATypoCannotLookLikeNeverRan()
    {
        var table = new InMemoryStateTable();
        var heartbeats = new Heartbeats(table);

        foreach (var name in new[] { "ReaperA", "reaper a", "Reaper C", string.Empty, " " })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => heartbeats.RecordAsync(name, TestData.Now));
        }

        Assert.AreEqual(0, table.WriteCount);
    }

    [TestMethod]
    public async Task Heartbeats_UnreadableValue_ReadsAsNeverRan()
    {
        var table = new InMemoryStateTable();
        table.Plant("heartbeat", GuardSettings.ExpectedReapers[0], ("lastRunUtc", "not a date"));

        var all = await new Heartbeats(table).ReadAllAsync();

        Assert.IsNull(all[0].LastRunUtc);
    }

    [TestMethod]
    public async Task Heartbeats_TableFails_ReadThrows_NotEmpty()
    {
        var table = new InMemoryStateTable { Failure = new RequestFailedException(403, "no access") };

        await Assert.ThrowsAsync<RequestFailedException>(() => new Heartbeats(table).ReadAllAsync());
        await Assert.ThrowsAsync<RequestFailedException>(() => new Heartbeats(table).RecordAsync(GuardSettings.ExpectedReapers[0], TestData.Now));
    }

    // ---- leases ----

    private static (Leases Leases, FakeTime Time, InMemoryStateTable Table) MakeLeases()
    {
        var table = new InMemoryStateTable();
        var time = new FakeTime(TestData.Now);
        return (new Leases(table, time), time, table);
    }

    [TestMethod]
    public async Task Lease_SecondCallerWhileHeld_GetsNothing()
    {
        var (leases, _, _) = MakeLeases();

        await using var first = await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10));
        var second = await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10));

        Assert.IsNotNull(first);
        Assert.AreEqual("emergency-stop", first.Name);
        Assert.AreEqual(TestData.Now.AddMinutes(10), first.ExpiresUtc);
        Assert.IsNull(second);
    }

    [TestMethod]
    public async Task Lease_DifferentNames_AreIndependent()
    {
        var (leases, _, _) = MakeLeases();

        await using var a = await leases.TryAcquireAsync("a", TimeSpan.FromMinutes(1));
        await using var b = await leases.TryAcquireAsync("b", TimeSpan.FromMinutes(1));

        Assert.IsNotNull(a);
        Assert.IsNotNull(b);
    }

    [TestMethod]
    public async Task Lease_AfterRelease_CanBeTakenAgain()
    {
        var (leases, _, _) = MakeLeases();

        var first = await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10));
        await first!.DisposeAsync();
        await using var second = await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10));

        Assert.IsNotNull(second);
    }

    [TestMethod]
    public async Task Lease_Expired_CanBeTakenOver_AndTheStaleHolderCannotReleaseTheNewOne()
    {
        var (leases, time, _) = MakeLeases();

        var stale = await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10));
        time.Now = TestData.Now.AddMinutes(10); // exactly at expiry: no longer held
        await using var fresh = await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10));
        Assert.IsNotNull(fresh);

        await stale!.DisposeAsync(); // must not delete the fresh holder's lease

        Assert.IsNull(await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)), "the new holder still holds it");
    }

    [TestMethod]
    public async Task Lease_NotYetExpired_OneSecondBefore_StillHeld()
    {
        var (leases, time, _) = MakeLeases();
        await using var first = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(10));
        time.Now = TestData.Now.AddMinutes(10).AddSeconds(-1);

        Assert.IsNull(await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(10)));
    }

    [TestMethod]
    public async Task Lease_ManyAtOnce_ExactlyOneWins()
    {
        var (leases, _, _) = MakeLeases();

        var attempts = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => Task.Run(() => leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)))));

        Assert.AreEqual(1, attempts.Count(a => a is not null));
    }

    [TestMethod]
    public async Task Lease_ManyTakeOversAtOnce_ExactlyOneWins()
    {
        var (leases, time, _) = MakeLeases();
        await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(1));
        time.Now = TestData.Now.AddMinutes(5);

        var attempts = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => Task.Run(() => leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10)))));

        Assert.AreEqual(1, attempts.Count(a => a is not null));
    }

    [TestMethod]
    public async Task Lease_CorruptRow_IsTakenOver_NotLockedForever()
    {
        var (leases, _, table) = MakeLeases();
        table.Plant("lease", "emergency-stop", ("holder", "x"), ("expiresUtc", "garbage"));

        await using var lease = await leases.TryAcquireAsync("emergency-stop", TimeSpan.FromMinutes(10));

        Assert.IsNotNull(lease);
    }

    [TestMethod]
    public async Task Lease_BadArguments_Refused()
    {
        var (leases, _, _) = MakeLeases();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => leases.TryAcquireAsync("x", TimeSpan.Zero));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => leases.TryAcquireAsync("x", TimeSpan.FromMinutes(-1)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => leases.TryAcquireAsync("x", TimeSpan.FromDays(2)));
        foreach (var name in new[] { string.Empty, " ", "a/b", "a\\b", "a#b", "a?b", "a b" })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => leases.TryAcquireAsync(name, TimeSpan.FromMinutes(1)));
        }
    }

    [TestMethod]
    public async Task Lease_ReleaseFails_DoesNotThrow_LeaseSimplyExpires()
    {
        var (leases, _, table) = MakeLeases();
        var lease = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(1));
        table.Failure = new RequestFailedException(503, "storage down");

        await lease!.DisposeAsync(); // must not throw out of a finally block

        table.Failure = null;
        Assert.IsNull(await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(1)), "still held until it expires");
    }

    [TestMethod]
    public async Task Lease_TableDown_AcquireThrows_NeverReportsAFreeLease()
    {
        var (leases, _, table) = MakeLeases();
        table.Failure = new RequestFailedException(503, "storage down");

        await Assert.ThrowsAsync<RequestFailedException>(() => leases.TryAcquireAsync("x", TimeSpan.FromMinutes(1)));
    }

    // ---- summary log ----

    [TestMethod]
    public async Task SummaryLog_NothingRecorded_IsNull()
    {
        Assert.IsNull(await new SummaryLog(new InMemoryStateTable()).LastSentNzDateAsync());
    }

    [TestMethod]
    public async Task SummaryLog_RecordThenRead_RoundTrips()
    {
        var log = new SummaryLog(new InMemoryStateTable());

        await log.RecordSentAsync(new DateOnly(2026, 12, 22));

        Assert.AreEqual(new DateOnly(2026, 12, 22), await log.LastSentNzDateAsync());
    }

    [TestMethod]
    public async Task SummaryLog_UnreadableRecord_IsNull_SoTheSummaryIsSentAgainNotSilenced()
    {
        var table = new InMemoryStateTable();
        table.Plant("summary", "last-sent", ("nzDate", "garbage"));

        Assert.IsNull(await new SummaryLog(table).LastSentNzDateAsync());
    }

    [TestMethod]
    public void Constructors_NullTable_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new Heartbeats(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new Leases(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SummaryLog(null!));
    }
}
