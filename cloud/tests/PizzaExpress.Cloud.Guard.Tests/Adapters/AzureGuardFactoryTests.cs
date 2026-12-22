using Azure.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>Building the real Azure adapters must validate settings up front and must not call Azure just by being built.</summary>
[TestClass]
public class AzureGuardFactoryTests
{
    /// <summary>A credential that fails loudly if anything ever asks it for a token: building adapters must not.</summary>
    private sealed class NoTokenCredential : TokenCredential
    {
        public int Requests { get; private set; }

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            Requests++;
            throw new InvalidOperationException("No Azure call is allowed in a unit test.");
        }

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            Requests++;
            throw new InvalidOperationException("No Azure call is allowed in a unit test.");
        }
    }

    private const string FakeSubscription = "11111111-1111-1111-1111-111111111111";

    private static AzureGuardOptions Options() => new()
    {
        SubscriptionId = FakeSubscription,
        StateTableEndpoint = new Uri("https://example-guard.table.core.windows.net"),
        CommunicationEndpoint = new Uri("https://example-acs.australia.communication.azure.com"),
        MailSenderAddress = "sender-placeholder",
        MailRecipientAddress = "recipient-placeholder",
    };

    [TestMethod]
    public void Everything_CanBeBuilt_WithoutCallingAzure()
    {
        var credential = new NoTokenCredential();
        var options = Options();

        var groups = AzureGuardFactory.ResourceGroups(options, credential);
        var costs = AzureGuardFactory.Costs(options, credential, groups);
        var defender = AzureGuardFactory.Defender(options, credential);
        var table = AzureGuardFactory.StateTable(options, credential);
        var notifier = AzureGuardFactory.EmailNotifier(options, credential);
        using var http = new HttpClient();
        var prices = AzureGuardFactory.Prices(http);

        Assert.IsNotNull(groups);
        Assert.IsNotNull(costs);
        Assert.IsNotNull(defender);
        Assert.IsNotNull(table);
        Assert.IsNotNull(notifier);
        Assert.IsNotNull(prices);
        Assert.AreEqual(0, credential.Requests, "no token was requested");
    }

    [TestMethod]
    public void SubscriptionThatIsNotAGuid_Refused_WithAClearMessageAtStartUp()
    {
        var credential = new NoTokenCredential();

        var ex = Assert.ThrowsExactly<ArgumentException>(
            () => AzureGuardFactory.ResourceGroups(Options() with { SubscriptionId = "my-subscription" }, credential));
        StringAssert.Contains(ex.Message, "GUID", StringComparison.Ordinal);
        Assert.ThrowsExactly<ArgumentException>(() => AzureGuardFactory.Defender(Options() with { SubscriptionId = "my-subscription" }, credential));
    }

    [TestMethod]
    public void MissingSubscription_Refused_ForEveryAdapterThatNeedsIt()
    {
        var credential = new NoTokenCredential();
        var options = Options() with { SubscriptionId = " " };

        Assert.ThrowsExactly<ArgumentException>(() => AzureGuardFactory.ResourceGroups(options, credential));
        Assert.ThrowsExactly<ArgumentException>(() => AzureGuardFactory.Defender(options, credential));
    }

    [TestMethod]
    public void MissingTableEndpointOrMailSettings_Refused_NotSilentlyDisabled()
    {
        var credential = new NoTokenCredential();

        Assert.ThrowsExactly<ArgumentException>(() => AzureGuardFactory.StateTable(Options() with { StateTableEndpoint = null }, credential));
        Assert.ThrowsExactly<ArgumentException>(() => AzureGuardFactory.StateTable(Options() with { StateTableName = string.Empty }, credential));
        Assert.ThrowsExactly<ArgumentException>(() => AzureGuardFactory.EmailNotifier(Options() with { CommunicationEndpoint = null }, credential));
        Assert.ThrowsExactly<ArgumentException>(() => AzureGuardFactory.EmailNotifier(Options() with { MailSenderAddress = null }, credential));
        Assert.ThrowsExactly<ArgumentException>(() => AzureGuardFactory.EmailNotifier(Options() with { MailRecipientAddress = " " }, credential));
    }

    [TestMethod]
    public void NonHttpsEndpoints_Refused()
    {
        var credential = new NoTokenCredential();

        Assert.ThrowsExactly<ArgumentException>(
            () => AzureGuardFactory.StateTable(Options() with { StateTableEndpoint = new Uri("http://insecure.test") }, credential));
        Assert.ThrowsExactly<ArgumentException>(
            () => AzureGuardFactory.EmailNotifier(Options() with { CommunicationEndpoint = new Uri("http://insecure.test") }, credential));
    }

    [TestMethod]
    public void DefaultTableName_IsTheDocumentedOne() =>
        Assert.AreEqual("guardstate", new AzureGuardOptions().StateTableName);
}
