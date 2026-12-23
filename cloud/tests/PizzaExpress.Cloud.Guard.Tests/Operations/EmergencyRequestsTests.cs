using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using static PizzaExpress.Cloud.Guard.Tests.TestData;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

/// <summary>Fix round 1 (I2): an emergency stop request is written down first, so a stop that dies half way is finished by the next reaper run.</summary>
[TestClass]
public class EmergencyRequestsTests
{
    [TestMethod]
    public async Task Request_ThenPending_ReturnsIt()
    {
        var requests = new EmergencyRequests(new InMemoryStateTable());

        await requests.RequestAsync(EmergencyLevel.Core, Now);

        var pending = await requests.PendingAsync(Now.AddMinutes(1));
        Assert.AreEqual(1, pending.Count);
        Assert.AreEqual(EmergencyLevel.Core, pending[0].Level);
        Assert.AreEqual(Now, pending[0].RequestedUtc);
    }

    [TestMethod]
    public async Task Nothing_IsPending_Initially()
    {
        Assert.AreEqual(0, (await new EmergencyRequests(new InMemoryStateTable()).PendingAsync(Now)).Count);
    }

    [TestMethod]
    public async Task Complete_RemovesARequestThatPredatesTheRun_ButKeepsANewerOne()
    {
        var requests = new EmergencyRequests(new InMemoryStateTable());
        await requests.RequestAsync(EmergencyLevel.Labs, Now);

        await requests.CompleteAsync(EmergencyLevel.Labs, coveredUpToUtc: Now.AddSeconds(1));
        Assert.AreEqual(0, (await requests.PendingAsync(Now)).Count, "a request made before the run started is covered by it");

        await requests.RequestAsync(EmergencyLevel.Labs, Now.AddMinutes(5));
        await requests.CompleteAsync(EmergencyLevel.Labs, coveredUpToUtc: Now.AddMinutes(1));
        Assert.AreEqual(1, (await requests.PendingAsync(Now.AddMinutes(6))).Count, "a request that came in during the run is NOT covered");
    }

    [TestMethod]
    public async Task Levels_AreIndependent()
    {
        var requests = new EmergencyRequests(new InMemoryStateTable());
        await requests.RequestAsync(EmergencyLevel.Labs, Now);
        await requests.RequestAsync(EmergencyLevel.Core, Now);

        await requests.CompleteAsync(EmergencyLevel.Labs, Now.AddSeconds(1));

        var pending = await requests.PendingAsync(Now);
        Assert.AreEqual(EmergencyLevel.Core, pending.Single().Level);
    }

    [TestMethod]
    public async Task ARequestOlderThanADay_IsDroppedNotRetriedForever()
    {
        var requests = new EmergencyRequests(new InMemoryStateTable());
        await requests.RequestAsync(EmergencyLevel.Labs, Now);

        Assert.AreEqual(1, (await requests.PendingAsync(Now.AddHours(23))).Count);
        Assert.AreEqual(0, (await requests.PendingAsync(Now.AddHours(25))).Count);
        Assert.AreEqual(0, (await requests.PendingAsync(Now.AddHours(1))).Count, "and it was removed, not just hidden");
    }

    [TestMethod]
    public async Task AnUnreadableTime_CountsAsPending_NeverSilentlyLost()
    {
        var table = new InMemoryStateTable();
        table.Plant("emergency-request", "labs-off", ("requestedUtc", "garbage"));
        var requests = new EmergencyRequests(table);

        var pending = await requests.PendingAsync(Now);

        Assert.AreEqual(EmergencyLevel.Labs, pending.Single().Level);
    }
}
