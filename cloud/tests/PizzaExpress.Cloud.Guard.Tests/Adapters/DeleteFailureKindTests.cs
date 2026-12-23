using Azure;
using Azure.Identity;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>
/// Fix round 1 (M1): why a delete failed is a TYPE set where the failure is made (the adapter), not a word searched for in the
/// message text, so rewording a message can never switch the "this reaper cannot delete anything" rule off.
/// </summary>
[TestClass]
public class DeleteFailureKindTests
{
    private const string Lab = "rg-pe-lab-demo";

    private static (ResourceGroupService Service, FakeResourceGroupApi Api) Make()
    {
        var api = new FakeResourceGroupApi();
        api.Groups[Lab] = TestData.Lab(Lab, TestData.Utc(TestData.Now.AddMinutes(-5)));
        var service = new ResourceGroupService(
            api,
            new ResourceGroupOptions
            {
                ThrottleRetries = 1,
                RetryBackoff = TimeSpan.Zero,
                PollInterval = TimeSpan.FromSeconds(10),
                PollTimeout = TimeSpan.FromSeconds(20),
            },
            new FakeTime(TestData.Now),
            (_, _) => Task.CompletedTask);
        return (service, api);
    }

    [TestMethod]
    public void Success_HasNoKind()
    {
        Assert.IsNull(DeleteResult.Success.FailureKind);
    }

    [TestMethod]
    public void Failed_WithoutAKind_IsOther()
    {
        Assert.AreEqual(DeleteFailureKind.Other, DeleteResult.Failed("because").FailureKind);
        Assert.AreEqual(DeleteFailureKind.Permission, DeleteResult.Failed("because", DeleteFailureKind.Permission).FailureKind);
    }

    [TestMethod]
    [DataRow(401)]
    [DataRow(403)]
    public async Task BeginDelete_Unauthorized_IsPermission_WhateverTheMessageSays(int status)
    {
        var (service, api) = Make();
        api.BeginDeleteFailure = _ => new RequestFailedException(status, "the caller may not do that");

        var result = await service.DeleteAsync(Lab);

        Assert.IsFalse(result.Deleted);
        Assert.AreEqual(DeleteFailureKind.Permission, result.FailureKind);
    }

    [TestMethod]
    public async Task BeginDelete_ConflictFromALock_IsConflict_NotPermission()
    {
        var (service, api) = Make();
        api.BeginDeleteFailure = _ => FakeResourceGroupApi.Locked();

        var result = await service.DeleteAsync(Lab);

        Assert.AreEqual(DeleteFailureKind.Conflict, result.FailureKind);
    }

    [TestMethod]
    public async Task BeginDelete_ThrottledForGood_IsThrottled()
    {
        var (service, api) = Make();
        api.BeginDeleteFailure = _ => FakeResourceGroupApi.Throttled();

        var result = await service.DeleteAsync(Lab);

        Assert.AreEqual(DeleteFailureKind.Throttled, result.FailureKind);
    }

    [TestMethod]
    public async Task ReadBeforeDelete_Forbidden_IsPermission()
    {
        var (service, api) = Make();
        api.GetFailure = _ => new RequestFailedException(403, "Forbidden");

        var result = await service.DeleteAsync(Lab);

        Assert.AreEqual(DeleteFailureKind.Permission, result.FailureKind);
    }

    [TestMethod]
    public async Task StillThereAfterPolling_IsStillThere()
    {
        var (service, api) = Make();
        api.NeverGoes = true;

        var result = await service.DeleteAsync(Lab);

        Assert.AreEqual(DeleteFailureKind.StillThere, result.FailureKind);
    }

    [TestMethod]
    public async Task GroupInFailedState_IsStillThere()
    {
        var (service, api) = Make();
        api.StateWhileDeleting = "Failed";

        var result = await service.DeleteAsync(Lab);

        Assert.AreEqual(DeleteFailureKind.StillThere, result.FailureKind);
    }

    [TestMethod]
    public async Task RefusedGroups_AreRefused()
    {
        var (service, api) = Make();
        api.Groups["rg-pe-core"] = TestData.Rg("rg-pe-core", ("project", "pizza-express"), ("tier", "core"));
        api.Groups["rg-pe-lab-notlab"] = TestData.Rg("rg-pe-lab-notlab", ("project", "pizza-express"), ("tier", "core"));

        Assert.AreEqual(DeleteFailureKind.Refused, (await service.DeleteAsync("rg-pe-lab-notlab")).FailureKind, "fails the identity check");
        Assert.AreEqual(DeleteFailureKind.Refused, (await service.DeleteAsync("bad name")).FailureKind, "invalid name");
    }

    [TestMethod]
    public async Task PollingForbidden_IsPermission()
    {
        var (service, api) = Make();
        api.GetFailure = call => call >= 2 ? new RequestFailedException(403, "Forbidden") : null;

        var result = await service.DeleteAsync(Lab);

        Assert.AreEqual(DeleteFailureKind.Permission, result.FailureKind);
    }

    // ---- the classifier the hosts use for exceptions that did not come through the adapter ----

    [TestMethod]
    public void IsPermission_RecognisesTheRealCredentialAndAuthorizationTypes()
    {
        Assert.IsTrue(FailureClassifier.IsPermission(new RequestFailedException(401, "x")));
        Assert.IsTrue(FailureClassifier.IsPermission(new RequestFailedException(403, "x")));
        Assert.IsTrue(FailureClassifier.IsPermission(new AuthenticationFailedException("no token")));
        Assert.IsTrue(FailureClassifier.IsPermission(new CredentialUnavailableException("no credential")));
        Assert.IsTrue(FailureClassifier.IsPermission(new InvalidOperationException("wrapper", new AuthenticationFailedException("inner"))));
        Assert.IsTrue(FailureClassifier.IsPermission(new AggregateException(new CredentialUnavailableException("inner"))));
    }

    [TestMethod]
    public void IsPermission_IsFalseForLocksThrottlingAndBugs()
    {
        Assert.IsFalse(FailureClassifier.IsPermission(new RequestFailedException(409, "locked")));
        Assert.IsFalse(FailureClassifier.IsPermission(new RequestFailedException(429, "slow down")));
        Assert.IsFalse(FailureClassifier.IsPermission(new RequestFailedException(500, "oops")));
        Assert.IsFalse(FailureClassifier.IsPermission(new InvalidOperationException("bug")));
        Assert.IsFalse(FailureClassifier.IsPermission(new RequestFailedException(404, "AuthorizationFailed is only text here")));
    }
}
