using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>Fix round 1 (I2): a stop that takes longer than its lease keeps the lease by renewing it, so a second run cannot start mid-run.</summary>
[TestClass]
public class LeaseRenewTests
{
    [TestMethod]
    public async Task Renew_ExtendsTheExpiry_AndTheLeaseStaysExclusiveUntilThen()
    {
        var table = new InMemoryStateTable();
        var time = new FakeTime(TestData.Now);
        var leases = new Leases(table, time);
        await using var lease = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(15));
        Assert.IsNotNull(lease);

        time.Now = TestData.Now.AddMinutes(14);
        Assert.IsTrue(await lease.RenewAsync(TimeSpan.FromMinutes(15)));
        Assert.AreEqual(TestData.Now.AddMinutes(29), lease.ExpiresUtc);

        time.Now = TestData.Now.AddMinutes(20); // past the ORIGINAL expiry
        Assert.IsNull(await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(15)), "still held: it was renewed");

        time.Now = TestData.Now.AddMinutes(30);
        await using var next = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(15));
        Assert.IsNotNull(next, "after the renewed expiry it can be taken");
    }

    [TestMethod]
    public async Task Renew_AfterSomebodyElseTookTheLease_ReturnsFalse_AndTakesNothingBack()
    {
        var table = new InMemoryStateTable();
        var time = new FakeTime(TestData.Now);
        var leases = new Leases(table, time);
        await using var first = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(5));
        time.Now = TestData.Now.AddMinutes(6);
        await using var second = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(5));
        Assert.IsNotNull(second);

        Assert.IsFalse(await first!.RenewAsync(TimeSpan.FromMinutes(5)));
        time.Now = TestData.Now.AddMinutes(7);
        Assert.IsNull(await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(5)), "the second holder still holds it");
    }

    [TestMethod]
    public async Task Renew_ThenDispose_ReleasesTheLease()
    {
        var table = new InMemoryStateTable();
        var time = new FakeTime(TestData.Now);
        var leases = new Leases(table, time);
        var lease = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(5));
        Assert.IsTrue(await lease!.RenewAsync(TimeSpan.FromMinutes(5)));
        Assert.IsTrue(await lease.RenewAsync(TimeSpan.FromMinutes(5)), "renewing twice works: each renewal uses the latest ETag");

        await lease.DisposeAsync();

        await using var again = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(5));
        Assert.IsNotNull(again, "released by Dispose even after renewals");
    }

    [TestMethod]
    public async Task Renew_StorageFailure_Throws_SoTheCallerCanDecide()
    {
        var table = new InMemoryStateTable();
        var leases = new Leases(table, new FakeTime(TestData.Now));
        await using var lease = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(5));
        table.Failure = new InvalidOperationException("table down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => lease!.RenewAsync(TimeSpan.FromMinutes(5)));
    }

    [TestMethod]
    public async Task Renew_AfterDispose_IsFalse()
    {
        var leases = new Leases(new InMemoryStateTable(), new FakeTime(TestData.Now));
        var lease = await leases.TryAcquireAsync("x", TimeSpan.FromMinutes(5));
        await lease!.DisposeAsync();

        Assert.IsFalse(await lease.RenewAsync(TimeSpan.FromMinutes(5)));
    }
}
