using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

[TestClass]
public class ResourceGroupServiceTests
{
    private const string Lab = "rg-pe-lab-demo";

    private sealed class Harness
    {
        public Harness(ResourceGroupOptions? options = null)
        {
            Time = new FakeTime(TestData.Now);
            Service = new ResourceGroupService(
                Api,
                options ?? new ResourceGroupOptions
                {
                    ThrottleRetries = 3,
                    RetryBackoff = TimeSpan.FromSeconds(5),
                    PollInterval = TimeSpan.FromSeconds(10),
                    PollTimeout = TimeSpan.FromSeconds(60),
                },
                Time,
                (wait, _) =>
                {
                    Delays.Add(wait);
                    return Task.CompletedTask;
                });
        }

        public FakeResourceGroupApi Api { get; } = new();

        public FakeTime Time { get; }

        public List<TimeSpan> Delays { get; } = new();

        public ResourceGroupService Service { get; }

        public Harness WithLab(string name = Lab)
        {
            Api.Groups[name] = TestData.Lab(name, TestData.Utc(TestData.Now.AddMinutes(-5)));
            return this;
        }
    }

    // ---- Delete ----

    [TestMethod]
    public async Task Delete_FailsThenSucceeds_RetriedAndVerified()
    {
        var h = new Harness().WithLab();
        h.Api.BeginDeleteFailure = call => call == 1 ? FakeResourceGroupApi.Throttled() : null;

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsTrue(result.Deleted, result.FailureReason);
        Assert.AreEqual(2, h.Api.BeginDeleteCalls, "the first call was throttled, the retry went through");
        Assert.IsFalse(h.Api.Groups.ContainsKey(Lab), "verified gone");
        Assert.IsTrue(h.Api.GetCalls >= 2, "the group was read back until it disappeared");
        Assert.IsTrue(h.Delays.Count >= 1, "it backed off before the retry");
        Assert.AreEqual(TimeSpan.FromSeconds(5), h.Delays[0]);
    }

    [TestMethod]
    public async Task Delete_StillPresentAfterPolling_ReportedFailed()
    {
        var h = new Harness().WithLab();
        h.Api.NeverGoes = true;

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsFalse(result.Deleted);
        StringAssert.Contains(result.FailureReason!, "still", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(result.FailureReason!, Lab, StringComparison.Ordinal);
        Assert.AreEqual(1, h.Api.BeginDeleteCalls, "it waits, it does not hammer delete");
        Assert.IsTrue(h.Delays.Count >= 5, "it polled across the timeout");
    }

    [TestMethod]
    public async Task Delete_ThrottledEveryTime_FailsAfterThreeRetriesWithGrowingBackoff()
    {
        var h = new Harness().WithLab();
        h.Api.BeginDeleteFailure = _ => FakeResourceGroupApi.Throttled();

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsFalse(result.Deleted);
        Assert.AreEqual(4, h.Api.BeginDeleteCalls, "one attempt and three retries");
        CollectionAssert.AreEqual(
            new[] { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20) }, h.Delays);
        StringAssert.Contains(result.FailureReason!, "429", StringComparison.Ordinal);
        Assert.IsTrue(h.Api.Groups.ContainsKey(Lab));
    }

    [TestMethod]
    public async Task Delete_ServiceUnavailable_IsRetriedLikeThrottling()
    {
        var h = new Harness().WithLab();
        h.Api.BeginDeleteFailure = call => call < 3 ? new RequestFailedException(503, "Service Unavailable") : null;

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsTrue(result.Deleted, result.FailureReason);
        Assert.AreEqual(3, h.Api.BeginDeleteCalls);
    }

    [TestMethod]
    public async Task Delete_Locked_ReportedWithAzuresReason_NotRetried()
    {
        var h = new Harness().WithLab();
        h.Api.BeginDeleteFailure = _ => FakeResourceGroupApi.Locked();

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsFalse(result.Deleted);
        Assert.AreEqual(1, h.Api.BeginDeleteCalls, "waiting does not remove a lock");
        Assert.AreEqual(0, h.Delays.Count);
        StringAssert.Contains(result.FailureReason!, "409", StringComparison.Ordinal);
        StringAssert.Contains(result.FailureReason!, "ScopeLocked", StringComparison.Ordinal);
        StringAssert.Contains(result.FailureReason!, "locked", StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Delete_AlreadyDeleting_IsNotDeletedAgain_OnlyWatched()
    {
        var h = new Harness();
        h.Api.Groups[Lab] = TestData.Lab(Lab, TestData.Utc(TestData.Now.AddMinutes(-5))) with { ProvisioningState = "Deleting" };

        var result = await h.Service.DeleteAsync(Lab);

        Assert.AreEqual(0, h.Api.BeginDeleteCalls, "a group in ProvisioningState Deleting is not re-deleted");
        Assert.IsTrue(h.Api.GetCalls >= 1);
        // The fake only starts counting down after a delete was requested, so with no request it never goes: reported, not hidden.
        Assert.IsFalse(result.Deleted);
        StringAssert.Contains(result.FailureReason!, "Deleting", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Delete_AlreadyDeleting_ThatFinishes_ReportsDeleted()
    {
        var h = new Harness();
        h.Api.Groups[Lab] = TestData.Lab(Lab, TestData.Utc(TestData.Now.AddMinutes(-5))) with { ProvisioningState = "Deleting" };
        h.Api.GetFailure = call => null;
        var polls = 0;
        var scripted = new ScriptedGetApi(h.Api, () => ++polls >= 3);
        var service = new ResourceGroupService(scripted, new ResourceGroupOptions { PollInterval = TimeSpan.FromSeconds(1), PollTimeout = TimeSpan.FromSeconds(30) },
            h.Time, (_, _) => Task.CompletedTask);

        var result = await service.DeleteAsync(Lab);

        Assert.IsTrue(result.Deleted, result.FailureReason);
        Assert.AreEqual(0, h.Api.BeginDeleteCalls);
    }

    [TestMethod]
    public async Task Delete_AlreadyGone_ReportsDeleted_WithoutDeleting()
    {
        var h = new Harness();

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsTrue(result.Deleted);
        Assert.AreEqual(0, h.Api.BeginDeleteCalls);
    }

    [TestMethod]
    public async Task Delete_Returns404FromAzure_TreatedAsGoneAfterVerification()
    {
        var h = new Harness().WithLab();
        h.Api.BeginDeleteFailure = _ =>
        {
            h.Api.Groups.Remove(Lab); // it vanished between the read and the delete
            return new RequestFailedException(404, "ResourceGroupNotFound");
        };

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsTrue(result.Deleted, result.FailureReason);
        Assert.AreEqual(1, h.Api.BeginDeleteCalls);
    }

    [TestMethod]
    public async Task Delete_PollingIsThrottled_RetriedNotFailed()
    {
        var h = new Harness().WithLab();
        // Get call 1 = the check before deleting; call 2 = first poll, throttled; the retry then works.
        h.Api.GetFailure = call => call == 2 ? FakeResourceGroupApi.Throttled() : null;

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsTrue(result.Deleted, result.FailureReason);
    }

    [TestMethod]
    public async Task Delete_PollingFailsForGood_ReportedFailed()
    {
        var h = new Harness().WithLab();
        h.Api.GetFailure = call => call >= 2 ? new RequestFailedException(403, "AuthorizationFailed") : null;

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsFalse(result.Deleted);
        StringAssert.Contains(result.FailureReason!, "403", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Delete_GroupGoesToFailedState_ReportedAtOnce()
    {
        var h = new Harness().WithLab();
        h.Api.StateWhileDeleting = "Failed";
        h.Api.NeverGoes = true;

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsFalse(result.Deleted);
        StringAssert.Contains(result.FailureReason!, "Failed", StringComparison.Ordinal);
        Assert.IsTrue(h.Delays.Count <= 1, "no point waiting out the timeout once Azure says Failed");
    }

    [TestMethod]
    public async Task Delete_NotALab_RefusedAndNeverDeleted()
    {
        var h = new Harness();
        var notLabs = new[]
        {
            TestData.Rg("rg-pe-lab-demo", ("project", "pizza-express"), ("tier", "core")),
            TestData.Rg("rg-pe-lab-demo", ("tier", "lab")),
            TestData.Rg("rg-pe-lab-demo", ("project", "someone-else"), ("tier", "lab")),
            TestData.Rg("rg-pe-lab-demo"),
            TestData.Rg("rg-pe-lab-demo", ("Project", "pizza-express"), ("tier", "lab")),
        };

        foreach (var group in notLabs)
        {
            h.Api.Groups.Clear();
            h.Api.Groups[group.Name] = group;

            var result = await h.Service.DeleteAsync(group.Name);

            Assert.IsFalse(result.Deleted);
            StringAssert.Contains(result.FailureReason!, "refused", StringComparison.OrdinalIgnoreCase);
        }

        Assert.AreEqual(0, h.Api.BeginDeleteCalls, "a group that fails any lab identity check is never deleted");
    }

    [TestMethod]
    public async Task Delete_CoreGroupAndForeignGroup_Refused()
    {
        var h = new Harness();
        h.Api.Groups["rg-pe-core"] = TestData.Rg("rg-pe-core", ("project", "pizza-express"), ("tier", "core"));
        h.Api.Groups["rg-other"] = TestData.Rg("rg-other");

        foreach (var name in new[] { "rg-pe-core", "rg-other", "rg-pe-lab" })
        {
            var result = await h.Service.DeleteAsync(name);
            Assert.IsFalse(result.Deleted, name);
        }

        Assert.AreEqual(0, h.Api.BeginDeleteCalls);
        Assert.IsTrue(h.Api.Groups.ContainsKey("rg-pe-core"));
    }

    [TestMethod]
    public async Task Delete_InvalidName_RefusedWithoutAnyAzureCall()
    {
        var h = new Harness();

        foreach (var name in new[] { "", " ", "rg-pe-lab-", "rg-pe-lab-demo ", "RG-PE-LAB-demo", "rg-pe-lab-Demo", "x" })
        {
            var result = await h.Service.DeleteAsync(name);
            Assert.IsFalse(result.Deleted, name);
        }

        Assert.AreEqual(0, h.Api.GetCalls);
        Assert.AreEqual(0, h.Api.BeginDeleteCalls);
    }

    [TestMethod]
    public async Task Delete_ReadBeforeDeleteFails_ReportedAndNothingDeleted()
    {
        var h = new Harness().WithLab();
        h.Api.GetFailure = _ => new RequestFailedException(401, "Unauthorized");

        var result = await h.Service.DeleteAsync(Lab);

        Assert.IsFalse(result.Deleted);
        StringAssert.Contains(result.FailureReason!, "401", StringComparison.Ordinal);
        Assert.AreEqual(0, h.Api.BeginDeleteCalls);
    }

    [TestMethod]
    public async Task Delete_Cancelled_Propagates()
    {
        var h = new Harness().WithLab();
        using var cts = new CancellationTokenSource();
        h.Api.BeginDeleteFailure = _ => new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(() => h.Service.DeleteAsync(Lab, cts.Token));
    }

    // ---- Create ----

    [TestMethod]
    public async Task CreateLab_WithoutPrefix_Refused()
    {
        var h = new Harness();
        var bad = new[]
        {
            "demo", "pizza-lab-demo", "rg-pe-lab", "rg-pe-lab-", "RG-PE-LAB-demo", "rg-pe-lab-Demo",
            "rg-pe-lab-demo ", " rg-pe-lab-demo", "rg-pe-lab--", "rg-pe-core", string.Empty,
        };

        foreach (var name in bad)
        {
            await Assert.ThrowsAsync<ArgumentException>(
                () => h.Service.CreateLabAsync(name, TestData.Now.AddHours(2)), $"'{name}' must be refused");
        }

        Assert.AreEqual(0, h.Api.Created.Count, "nothing is created for a refused name");
        Assert.AreEqual(0, h.Api.CallLog.Count, "and Azure is not even asked");
    }

    [TestMethod]
    public async Task CreateLab_WritesThreeTags()
    {
        var h = new Harness();
        var expires = TestData.Now.AddHours(2);

        var created = await h.Service.CreateLabAsync(Lab, expires);

        Assert.AreEqual(1, h.Api.Created.Count);
        var (name, location, tags) = h.Api.Created[0];
        Assert.AreEqual(Lab, name);
        Assert.AreEqual("australiaeast", location);
        CollectionAssert.AreEquivalent(
            new Dictionary<string, string>
            {
                ["project"] = "pizza-express",
                ["tier"] = "lab",
                ["expires"] = "2026-12-22T05:00:00Z",
            },
            tags.ToDictionary(t => t.Key, t => t.Value));
        Assert.AreEqual(3, tags.Count, "exactly three tags");
        Assert.AreEqual(Lab, created.Name);
    }

    [TestMethod]
    public async Task CreateLab_ExpiryWithOffset_IsWrittenAsUtcWithZ()
    {
        var h = new Harness();
        var expires = new DateTimeOffset(2026, 12, 22, 18, 0, 0, TimeSpan.FromHours(13)); // 05:00 UTC

        await h.Service.CreateLabAsync(Lab, expires);

        Assert.AreEqual("2026-12-22T05:00:00Z", h.Api.Created[0].Tags["expires"]);
    }

    [TestMethod]
    public async Task CreateLab_ExpiryNotInTheFuture_Refused()
    {
        var h = new Harness();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => h.Service.CreateLabAsync(Lab, TestData.Now));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => h.Service.CreateLabAsync(Lab, TestData.Now.AddMinutes(-1)));
        Assert.AreEqual(0, h.Api.Created.Count);
    }

    [TestMethod]
    public async Task CreateLab_ExpiryBeyondMaximum_Refused_SoNoUndeletableLabIsMade()
    {
        var h = new Harness();
        var limit = TestData.Now + GuardSettings.MaxLabLength + GuardSettings.ExpiryClockSkewAllowance;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => h.Service.CreateLabAsync(Lab, limit.AddSeconds(1)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => h.Service.CreateLabAsync(Lab, TestData.Now.AddDays(30)));
        Assert.AreEqual(0, h.Api.Created.Count);

        await h.Service.CreateLabAsync(Lab, limit);
        Assert.AreEqual(1, h.Api.Created.Count, "exactly at the limit is accepted");
    }

    [TestMethod]
    public async Task CreateLab_GroupAlreadyExists_Refused_TagsNeverOverwritten()
    {
        var h = new Harness();
        var existing = TestData.Rg(Lab); // someone else's untagged group with a lab-looking name
        h.Api.Groups[Lab] = existing;

        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Service.CreateLabAsync(Lab, TestData.Now.AddHours(2)));

        Assert.AreEqual(0, h.Api.Created.Count);
        Assert.AreSame(existing, h.Api.Groups[Lab]);
    }

    [TestMethod]
    public async Task CreateLab_AzureThrottles_Retried()
    {
        var h = new Harness();
        var calls = 0;
        var flaky = new FlakyCreateApi(h.Api, () => ++calls == 1 ? FakeResourceGroupApi.Throttled() : null);
        var service = new ResourceGroupService(flaky, null, h.Time, (_, _) => Task.CompletedTask);

        var created = await service.CreateLabAsync(Lab, TestData.Now.AddHours(2));

        Assert.AreEqual(Lab, created.Name);
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task CreateLab_ThenReaperClockFiveMinutesBehind_StillLabActive_NotMalformed()
    {
        // The chained check: the longest lab `pe-lab up` can ask for, created now, read by a reaper whose clock is 5 minutes slow.
        var h = new Harness();
        var expires = LabRules.ExpiryFor(TestData.Now, GuardSettings.MaxLabLength);

        var created = await h.Service.CreateLabAsync(Lab, expires);

        var slowReaperNow = TestData.Now.AddMinutes(-5);
        Assert.AreEqual(LabVerdict.LabActive, LabRules.Classify(created, slowReaperNow, out _));
        Assert.AreEqual(LabVerdict.LabActive, LabRules.Classify(created, expires.AddSeconds(-1), out _));
        Assert.AreEqual(LabVerdict.LabExpired, LabRules.Classify(created, expires, out _));
        Assert.IsTrue(LabRules.HasLabIdentity(created));
    }

    // ---- List ----

    [TestMethod]
    public async Task List_ReturnsEveryGroup()
    {
        var h = new Harness().WithLab("rg-pe-lab-a").WithLab("rg-pe-lab-b");
        h.Api.Groups["rg-other"] = TestData.Rg("rg-other");

        var all = await h.Service.ListAsync();

        Assert.AreEqual(3, all.Count);
    }

    [TestMethod]
    public async Task List_AzureFails_ThrowsRatherThanReturnShort()
    {
        var failing = new FlakyCreateApi(new FakeResourceGroupApi(), () => null) { ListFailure = new RequestFailedException(500, "boom") };
        var service = new ResourceGroupService(failing, null, new FakeTime(TestData.Now), (_, _) => Task.CompletedTask);

        // A transient failure is retried; a listing that keeps failing must throw, never return a partial list.
        await Assert.ThrowsAsync<RequestFailedException>(() => service.ListAsync());
    }

    [TestMethod]
    public void Constructor_NullApi_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new ResourceGroupService(null!));

    // ---- helpers ----

    /// <summary>Wraps the fake so Create and List can fail, or so a group already Deleting disappears after a few polls.</summary>
    private sealed class FlakyCreateApi : IResourceGroupApi
    {
        private readonly FakeResourceGroupApi _inner;
        private readonly Func<Exception?> _createFailure;

        public FlakyCreateApi(FakeResourceGroupApi inner, Func<Exception?> createFailure)
        {
            _inner = inner;
            _createFailure = createFailure;
        }

        public Exception? ListFailure { get; init; }

        public Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken) =>
            ListFailure is null ? _inner.ListAsync(cancellationToken) : throw ListFailure;

        public Task<ResourceGroupInfo?> GetAsync(string name, CancellationToken cancellationToken) => _inner.GetAsync(name, cancellationToken);

        public Task BeginDeleteAsync(string name, CancellationToken cancellationToken) => _inner.BeginDeleteAsync(name, cancellationToken);

        public Task<ResourceGroupInfo> CreateOrUpdateAsync(
            string name, string location, IReadOnlyDictionary<string, string> tags, CancellationToken cancellationToken)
        {
            var failure = _createFailure();
            return failure is null ? _inner.CreateOrUpdateAsync(name, location, tags, cancellationToken) : throw failure;
        }
    }

    private sealed class ScriptedGetApi : IResourceGroupApi
    {
        private readonly FakeResourceGroupApi _inner;
        private readonly Func<bool> _goneNow;

        public ScriptedGetApi(FakeResourceGroupApi inner, Func<bool> goneNow)
        {
            _inner = inner;
            _goneNow = goneNow;
        }

        public Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken) => _inner.ListAsync(cancellationToken);

        public Task<ResourceGroupInfo?> GetAsync(string name, CancellationToken cancellationToken)
        {
            if (_goneNow())
            {
                _inner.Groups.Remove(name);
            }

            return _inner.GetAsync(name, cancellationToken);
        }

        public Task BeginDeleteAsync(string name, CancellationToken cancellationToken) => _inner.BeginDeleteAsync(name, cancellationToken);

        public Task<ResourceGroupInfo> CreateOrUpdateAsync(
            string name, string location, IReadOnlyDictionary<string, string> tags, CancellationToken cancellationToken) =>
            _inner.CreateOrUpdateAsync(name, location, tags, cancellationToken);
    }
}
