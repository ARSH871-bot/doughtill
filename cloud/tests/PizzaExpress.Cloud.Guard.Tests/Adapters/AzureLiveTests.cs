using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>
/// Opt-in tests against REAL Azure, for the owner to run once a dedicated subscription exists (Phase 0, Task 7). They are
/// skipped (reported as inconclusive) unless <c>PE_CLOUD_LIVE=1</c>, so the normal test run and CI never touch Azure.
///
/// To run: sign in (<c>az login</c>), then set these environment variables (never commit them):
///   PE_CLOUD_LIVE=1                      switch the live tests on
///   PE_CLOUD_SUBSCRIPTION_ID=...         the DEDICATED project subscription (the lifecycle test creates and deletes a lab group)
///   PE_CLOUD_TABLE_ENDPOINT=...          optional: https://ACCOUNT.table.core.windows.net (heartbeat/lease test)
///   PE_CLOUD_ACS_ENDPOINT, PE_CLOUD_MAIL_SENDER, PE_CLOUD_MAIL_RECIPIENT   optional: send one real test email
/// then: <c>dotnet test --filter TestCategory=AzureLive</c> from the cloud folder.
/// </summary>
[TestClass]
[TestCategory("AzureLive")]
public class AzureLiveTests
{
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name);

    private static AzureGuardOptions Options() => new()
    {
        SubscriptionId = Env("PE_CLOUD_SUBSCRIPTION_ID") ?? string.Empty,
        StateTableEndpoint = Uri.TryCreate(Env("PE_CLOUD_TABLE_ENDPOINT"), UriKind.Absolute, out var table) ? table : null,
        CommunicationEndpoint = Uri.TryCreate(Env("PE_CLOUD_ACS_ENDPOINT"), UriKind.Absolute, out var acs) ? acs : null,
        MailSenderAddress = Env("PE_CLOUD_MAIL_SENDER"),
        MailRecipientAddress = Env("PE_CLOUD_MAIL_RECIPIENT"),
    };

    [TestInitialize]
    public void SkipUnlessLiveRunRequested()
    {
        if (Env("PE_CLOUD_LIVE") != "1")
        {
            Assert.Inconclusive("Live Azure tests are skipped unless PE_CLOUD_LIVE=1.");
        }
    }

    private static void RequireSubscription()
    {
        if (string.IsNullOrWhiteSpace(Env("PE_CLOUD_SUBSCRIPTION_ID")))
        {
            Assert.Inconclusive("Set PE_CLOUD_SUBSCRIPTION_ID to run this live test.");
        }
    }

    [TestMethod]
    public async Task Live_PriceList_FindsAVmMeterInTheRegion_AndALoadBalancerMeterUnderGlobal()
    {
        using var http = new HttpClient();
        var prices = AzureGuardFactory.Prices(http);

        // The Linux and the Windows rows share the meter name, so the lookup must say which one it wants.
        var vm = await prices.PriceAsync("Virtual Machines", "Standard_B1s", "B1s", GuardSettings.Region, excludeProductNameContaining: "Windows");
        var lb = await prices.PriceByMeterIdAsync("27827eb0-7f60-4928-940b-f5fe15e7a4cb", GuardSettings.Region);
        var nothing = await prices.PriceAsync("Virtual Machines", "Standard_Does_Not_Exist", "Nope", GuardSettings.Region);

        Assert.IsNotNull(vm);
        Assert.IsTrue(vm.UnitPriceNzd > 0);
        Assert.IsNotNull(lb, "found under Global after the region came back empty");
        Assert.IsNull(nothing);
    }

    [TestMethod]
    public async Task Live_ResourceGroups_AreListed_AndCostAndDefenderAnswerOrSayWhyNot()
    {
        RequireSubscription();
        var credential = AzureGuardFactory.DefaultCredential();
        var options = Options();
        var groups = AzureGuardFactory.ResourceGroups(options, credential);
        var costs = AzureGuardFactory.Costs(options, credential, groups);
        var defender = AzureGuardFactory.Defender(options, credential);

        var all = await groups.ListAsync();
        var mtd = await costs.MonthToDateNzdAsync();
        var lab = await costs.LabSpendThisMonthNzdAsync();
        var foreign = await costs.NonProjectGroupCostsAsync();
        var paid = await defender.PaidPlansOnAsync();

        Assert.IsNotNull(all);
        foreach (var reading in new object[] { mtd, lab, foreign, paid })
        {
            // Every answer is either real or carries a reason; none may be a silent zero.
            var text = reading.ToString();
            Assert.IsFalse(string.IsNullOrWhiteSpace(text));
        }

        Assert.IsTrue(mtd.IsAvailable || !string.IsNullOrWhiteSpace(mtd.UnavailableReason));
    }

    [TestMethod]
    public async Task Live_LabLifecycle_CreateWithThreeTags_ThenDeleteAndVerifyGone()
    {
        RequireSubscription();
        var groups = AzureGuardFactory.ResourceGroups(Options(), AzureGuardFactory.DefaultCredential());
        var name = GuardSettings.LabPrefix + "live-" + Guid.NewGuid().ToString("N")[..8];
        var expires = LabRules.ExpiryFor(DateTimeOffset.UtcNow, TimeSpan.FromHours(1));

        try
        {
            var created = await groups.CreateLabAsync(name, expires);

            Assert.AreEqual(3, created.Tags.Count);
            Assert.AreEqual(LabVerdict.LabActive, LabRules.Classify(created, DateTimeOffset.UtcNow, out _));
        }
        finally
        {
            var result = await groups.DeleteAsync(name);
            Assert.IsTrue(result.Deleted, result.FailureReason);
        }

        Assert.IsFalse((await groups.ListAsync()).Any(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task Live_HeartbeatLeaseAndSummaryLog_RoundTripThroughTableStorage()
    {
        if (Options().StateTableEndpoint is null)
        {
            Assert.Inconclusive("Set PE_CLOUD_TABLE_ENDPOINT to run this live test.");
        }

        var table = AzureGuardFactory.StateTable(Options(), AzureGuardFactory.DefaultCredential());
        var now = DateTimeOffset.UtcNow;

        await new Heartbeats(table).RecordAsync(GuardSettings.ExpectedReapers[0], now);
        var beats = await new Heartbeats(table).ReadAllAsync();
        Assert.IsTrue(beats[0].LastRunUtc is { } last && (now - last).Duration() < TimeSpan.FromSeconds(1));

        var leases = new Leases(table);
        var leaseName = "live-test-" + Guid.NewGuid().ToString("N")[..8];
        await using (var first = await leases.TryAcquireAsync(leaseName, TimeSpan.FromMinutes(5)))
        {
            Assert.IsNotNull(first);
            Assert.IsNull(await leases.TryAcquireAsync(leaseName, TimeSpan.FromMinutes(5)));
        }

        Assert.IsNotNull(await leases.TryAcquireAsync(leaseName, TimeSpan.FromMinutes(1)), "free again after release");
    }

    [TestMethod]
    public async Task Live_Email_OneTestMessageIsDelivered()
    {
        var options = Options();
        if (options.CommunicationEndpoint is null || options.MailSenderAddress is null || options.MailRecipientAddress is null)
        {
            Assert.Inconclusive("Set PE_CLOUD_ACS_ENDPOINT, PE_CLOUD_MAIL_SENDER and PE_CLOUD_MAIL_RECIPIENT to run this live test.");
        }

        var notifier = AzureGuardFactory.EmailNotifier(options, AzureGuardFactory.DefaultCredential());

        var result = await notifier.SendAsync("Pizza Express cloud guard: live test", "This is a test of the guard's email channel.");

        Assert.IsTrue(result.Sent, result.ToString());
    }
}
