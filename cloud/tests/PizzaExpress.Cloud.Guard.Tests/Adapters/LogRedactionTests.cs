using Azure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>
/// Fix round 1 (M4, M5): the reasons these adapters return are printed by hosts in public GitHub Actions logs and by the
/// owner's console, so GUIDs, addresses and resource ids must never be in them.
/// </summary>
[TestClass]
public class LogRedactionTests
{
    // ---- the helper ----

    [TestMethod]
    public void Redact_RemovesGuidsEmailsAndResourceIds()
    {
        var redacted = LogRedaction.Redact(Sensitive.AuthorizationFailedMessage());

        Sensitive.AssertClean(redacted);
        StringAssert.Contains(redacted, "AuthorizationFailed", StringComparison.Ordinal, "the useful part stays");
        StringAssert.Contains(redacted, "does not have authorization", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Redact_ResourceIdsAreMaskedWhole_NotJustTheirGuid()
    {
        var id = $"/subscriptions/{Sensitive.SubscriptionId}/resourceGroups/rg-x/providers/Microsoft.Storage/storageAccounts/acct1";

        var redacted = LogRedaction.Redact($"could not read {id} (HTTP 403)");

        Assert.AreEqual("could not read <resource-id> (HTTP 403)", redacted);
    }

    [TestMethod]
    public void Redact_MasksEachKindOnItsOwn()
    {
        Assert.AreEqual("a <guid> b", LogRedaction.Redact($"a {Sensitive.ObjectId.ToUpperInvariant()} b"));
        Assert.AreEqual("mail <email> now", LogRedaction.Redact($"mail {Sensitive.Email} now"));
        Assert.AreEqual("x Bearer <token> y", LogRedaction.Redact("x Bearer abc.DEF-123_ghi~+/= y"));
        Assert.AreEqual("https://h/p?sig=<redacted>&se=1", LogRedaction.Redact("https://h/p?sig=AbC%2Bdef&se=1"));
        Assert.AreEqual("cs AccountKey=<redacted>;EndpointSuffix=x", LogRedaction.Redact("cs AccountKey=abc123==;EndpointSuffix=x"));
    }

    [TestMethod]
    public void Redact_LeavesHarmlessTextAlone()
    {
        const string text = "'rg-pe-lab-demo' is still there after 10 minutes (Azure state 'Deleting'); HTTP 429 (throttled): Too Many Requests";

        Assert.AreEqual(text, LogRedaction.Redact(text));
    }

    [TestMethod]
    public void Redact_IsIdempotent_AndNullSafe()
    {
        var once = LogRedaction.Redact(Sensitive.AuthorizationFailedMessage());

        Assert.AreEqual(once, LogRedaction.Redact(once));
        Assert.AreEqual(string.Empty, LogRedaction.Redact(null));
        Assert.AreEqual(string.Empty, LogRedaction.Redact(string.Empty));
    }

    [TestMethod]
    public void Describe_NamesTheExceptionAndItsInnerOnes_Redacted()
    {
        var ex = new InvalidOperationException("outer " + Sensitive.Email, new RequestFailedException(403, Sensitive.AuthorizationFailedMessage()));

        var text = LogRedaction.Describe(ex);

        Sensitive.AssertClean(text);
        StringAssert.Contains(text, nameof(InvalidOperationException), StringComparison.Ordinal);
        StringAssert.Contains(text, nameof(RequestFailedException), StringComparison.Ordinal);
        StringAssert.Contains(text, "AuthorizationFailed", StringComparison.Ordinal);
    }

    // ---- every carrier of a reason ----

    [TestMethod]
    public void DeleteResult_Failed_IsRedacted() =>
        Sensitive.AssertClean(DeleteResult.Failed(Sensitive.AuthorizationFailedMessage()).FailureReason);

    [TestMethod]
    public void Reading_Unavailable_IsRedacted() =>
        Sensitive.AssertClean(Reading<decimal>.Unavailable(Sensitive.AuthorizationFailedMessage()).UnavailableReason);

    [TestMethod]
    public void NotifyResult_Failures_AreRedacted()
    {
        var result = new NotifyResult(false, null, new[] { "ACS: " + Sensitive.AuthorizationFailedMessage() });

        Sensitive.AssertClean(result.Failures[0]);
        Sensitive.AssertClean(result.ToString());
    }

    // ---- end to end through the adapters ----

    [TestMethod]
    public async Task ResourceGroupService_AzureErrorWithIds_NeverReachesTheFailureReason()
    {
        var api = new FakeResourceGroupApi();
        api.Groups["rg-pe-lab-demo"] = TestData.Lab("rg-pe-lab-demo", TestData.Utc(TestData.Now.AddMinutes(-5)));
        api.BeginDeleteFailure = _ => new RequestFailedException(403, Sensitive.AuthorizationFailedMessage(), "AuthorizationFailed", innerException: null);
        var service = new ResourceGroupService(api, null, new FakeTime(TestData.Now), (_, _) => Task.CompletedTask);

        var result = await service.DeleteAsync("rg-pe-lab-demo");

        Assert.IsFalse(result.Deleted);
        Sensitive.AssertClean(result.FailureReason);
        StringAssert.Contains(result.FailureReason!, "403", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResourceGroupService_ReadFailureWithIds_IsRedacted()
    {
        var api = new FakeResourceGroupApi { GetFailure = _ => new RequestFailedException(401, Sensitive.AuthorizationFailedMessage()) };
        var service = new ResourceGroupService(api, null, new FakeTime(TestData.Now), (_, _) => Task.CompletedTask);

        var result = await service.DeleteAsync("rg-pe-lab-demo");

        Sensitive.AssertClean(result.FailureReason);
    }

    [TestMethod]
    public async Task CostQuery_ErrorWithIds_IsRedacted()
    {
        var api = new FailingCostApi(new RequestFailedException(500, Sensitive.AuthorizationFailedMessage()));
        var costs = new CostQuery(api, new NoGroups());

        var reading = await costs.MonthToDateNzdAsync();

        Assert.IsFalse(reading.IsAvailable);
        Sensitive.AssertClean(reading.UnavailableReason);
    }

    [TestMethod]
    public async Task DefenderPlans_ErrorWithIds_IsRedacted()
    {
        var reading = await new DefenderPlans(new FailingDefenderApi(new RequestFailedException(403, Sensitive.AuthorizationFailedMessage()))).PaidPlansOnAsync();

        Assert.IsFalse(reading.IsAvailable);
        Sensitive.AssertClean(reading.UnavailableReason);
    }

    [TestMethod]
    public async Task Notifiers_ErrorWithIds_IsRedacted_IncludingAThrowingChannel()
    {
        var email = new EmailNotifier(new FailingTransport(new RequestFailedException(403, Sensitive.AuthorizationFailedMessage())));
        var plain = new EmailNotifier(new FailingTransport(new InvalidOperationException("failed for " + Sensitive.Email)));
        var thrower = new ThrowingNotifier(new InvalidOperationException("bug at /subscriptions/" + Sensitive.SubscriptionId + "/x"));

        var viaAzure = await email.SendAsync("s", "t");
        var viaOther = await plain.SendAsync("s", "t");
        var viaFallback = await new FallbackNotifier(thrower, email).SendAsync("s", "t");

        foreach (var result in new[] { viaAzure, viaOther, viaFallback })
        {
            Assert.IsFalse(result.Sent);
            Assert.IsTrue(result.Failures.Count > 0);
            foreach (var failure in result.Failures)
            {
                Sensitive.AssertClean(failure);
            }

            Sensitive.AssertClean(result.ToString());
        }
    }

    // ---- the options object (M4) ----

    [TestMethod]
    public void AzureGuardOptions_ToString_NeverPrintsTheSubscriptionOrAddresses()
    {
        var options = new AzureGuardOptions
        {
            SubscriptionId = Sensitive.SubscriptionId,
            StateTableEndpoint = new Uri("https://guardacct.table.core.windows.net"),
            CommunicationEndpoint = new Uri("https://guardacs.australia.communication.azure.com"),
            MailSenderAddress = string.Concat("DoNotReply", "@", "guid.azurecomm.test"),
            MailRecipientAddress = Sensitive.Email,
        };

        foreach (var text in new[] { options.ToString(), $"{options}", string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}", options) })
        {
            Sensitive.AssertClean(text);
            Assert.IsFalse(text.Contains("guardacct", StringComparison.Ordinal), "endpoint leaked: " + text);
            Assert.IsFalse(text.Contains("guardacs", StringComparison.Ordinal), "endpoint leaked: " + text);
            Assert.IsFalse(text.Contains("azurecomm", StringComparison.Ordinal), "sender leaked: " + text);
            StringAssert.Contains(text, nameof(AzureGuardOptions), StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void AzureGuardOptions_ToString_StillSaysWhichSettingsAreMissing()
    {
        var text = new AzureGuardOptions().ToString();

        StringAssert.Contains(text, "SubscriptionId = <not set>", StringComparison.Ordinal);
        StringAssert.Contains(text, "MailRecipientAddress = <not set>", StringComparison.Ordinal);
        StringAssert.Contains(text, "StateTableName = guardstate", StringComparison.Ordinal);
    }

    [TestMethod]
    public void AzureGuardOptions_WithExpression_KeepsTheRedaction()
    {
        var options = new AzureGuardOptions { SubscriptionId = Sensitive.SubscriptionId } with { MailRecipientAddress = Sensitive.Email };

        Sensitive.AssertClean(options.ToString());
    }

    // ---- small fakes ----

    private sealed class FailingCostApi : ICostQueryApi
    {
        private readonly Exception _failure;

        public FailingCostApi(Exception failure) => _failure = failure;

        public Task<CostTable> QueryMonthToDateAsync(bool groupByResourceGroup, CancellationToken cancellationToken) => throw _failure;

        public Task<CostTable> QueryMonthToDateByMeterAsync(CancellationToken cancellationToken) => throw _failure;
    }

    private sealed class NoGroups : IResourceGroups
    {
        public Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ResourceGroupInfo>>(Array.Empty<ResourceGroupInfo>());

        public Task<DeleteResult> DeleteAsync(string name, CancellationToken cancellationToken = default) => throw new InvalidOperationException();

        public Task<ResourceGroupInfo> CreateLabAsync(string name, DateTimeOffset expiresUtc, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException();
    }

    private sealed class FailingDefenderApi : IDefenderPricingApi
    {
        private readonly Exception _failure;

        public FailingDefenderApi(Exception failure) => _failure = failure;

        public Task<IReadOnlyList<DefenderPricing>> ListPricingsAsync(CancellationToken cancellationToken) => throw _failure;
    }

    private sealed class FailingTransport : IEmailTransport
    {
        private readonly Exception _failure;

        public FailingTransport(Exception failure) => _failure = failure;

        public Task SendAsync(string subject, string plainText, CancellationToken cancellationToken) => throw _failure;
    }

    private sealed class ThrowingNotifier : INotifier
    {
        private readonly Exception _failure;

        public ThrowingNotifier(Exception failure) => _failure = failure;

        public Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default) => throw _failure;
    }
}
