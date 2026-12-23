using Azure.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.Guard.Tests.Adapters;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

/// <summary>Start-up: settings are read and checked once, loudly; a missing time zone stops the host instead of sending the summary at the wrong hour.</summary>
[TestClass]
public class HostSetupTests
{
    private const string FakeSubscription = "11111111-1111-1111-1111-111111111111";

    private static Func<string, string?> Env(params (string Key, string Value)[] values)
    {
        var map = values.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);
        return key => map.GetValueOrDefault(key);
    }

    private static (string, string)[] Core() => new[]
    {
        (GuardEnvironment.SubscriptionId, FakeSubscription),
        (GuardEnvironment.StateTableEndpoint, "https://example-guard.table.core.windows.net"),
    };

    private static (string, string)[] Mail() => new[]
    {
        (GuardEnvironment.CommunicationEndpoint, "https://example-acs.australia.communication.azure.com"),
        (GuardEnvironment.MailSender, "sender-placeholder"),
        (GuardEnvironment.MailRecipient, "recipient-placeholder"),
    };

    // ---- settings ----

    [TestMethod]
    public void Environment_AllSet_BuildsTheOptions()
    {
        var options = GuardEnvironment.Read(Env(Core().Concat(Mail()).Append((GuardEnvironment.StateTableName, "mystate")).ToArray()));

        Assert.AreEqual(FakeSubscription, options.SubscriptionId);
        Assert.AreEqual("mystate", options.StateTableName);
        Assert.IsTrue(GuardEnvironment.HasEmail(options));
        Assert.IsNotNull(options.StateTableEndpoint);
    }

    [TestMethod]
    public void Environment_ReadSubscriptionId_NeedsOnlyTheSubscription()
    {
        Assert.AreEqual(FakeSubscription, GuardEnvironment.ReadSubscriptionId(Env((GuardEnvironment.SubscriptionId, " " + FakeSubscription + " "))));
        Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.ReadSubscriptionId(Env()));
        Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.ReadSubscriptionId(Env((GuardEnvironment.SubscriptionId, "nope"))));
    }

    [TestMethod]
    public void Environment_TableNameDefaults()
    {
        var options = GuardEnvironment.Read(Env(Core()));

        Assert.AreEqual("guardstate", options.StateTableName);
        Assert.IsFalse(GuardEnvironment.HasEmail(options));
    }

    [TestMethod]
    public void Environment_MissingSubscription_FailsNamingTheSetting()
    {
        var ex = Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.Read(Env((GuardEnvironment.StateTableEndpoint, "https://x.table.core.windows.net"))));

        StringAssert.Contains(ex.Message, GuardEnvironment.SubscriptionId, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Environment_SubscriptionNotAGuid_FailsWithoutEchoingTheValue()
    {
        var ex = Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.Read(Env(
            (GuardEnvironment.SubscriptionId, "super-secret-looking-value"),
            (GuardEnvironment.StateTableEndpoint, "https://x.table.core.windows.net"))));

        StringAssert.Contains(ex.Message, GuardEnvironment.SubscriptionId, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret-looking-value", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Environment_MissingOrBadTableEndpoint_Fails()
    {
        var missing = Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.Read(Env((GuardEnvironment.SubscriptionId, FakeSubscription))));
        var http = Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.Read(Env(
            (GuardEnvironment.SubscriptionId, FakeSubscription), (GuardEnvironment.StateTableEndpoint, "http://x.table.core.windows.net"))));
        var junk = Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.Read(Env(
            (GuardEnvironment.SubscriptionId, FakeSubscription), (GuardEnvironment.StateTableEndpoint, "not a url"))));

        foreach (var ex in new[] { missing, http, junk })
        {
            StringAssert.Contains(ex.Message, GuardEnvironment.StateTableEndpoint, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void Environment_PartialMailSettings_Fail_NamingWhatIsMissing()
    {
        var ex = Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.Read(Env(
            Core().Append((GuardEnvironment.CommunicationEndpoint, "https://example-acs.australia.communication.azure.com")).ToArray())));

        StringAssert.Contains(ex.Message, GuardEnvironment.MailSender, StringComparison.Ordinal);
        StringAssert.Contains(ex.Message, GuardEnvironment.MailRecipient, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Environment_BlankValues_CountAsNotSet()
    {
        var ex = Assert.ThrowsExactly<ArgumentException>(() => GuardEnvironment.Read(Env((GuardEnvironment.SubscriptionId, "  "))));

        StringAssert.Contains(ex.Message, GuardEnvironment.SubscriptionId, StringComparison.Ordinal);
    }

    // ---- the time zone ----

    [TestMethod]
    public void TimeZone_ThisMachineResolvesAuckland()
    {
        GuardStartup.VerifyTimeZone();
    }

    [TestMethod]
    public void TimeZone_NotFound_FailsLoudly()
    {
        var ex = Assert.ThrowsExactly<InvalidOperationException>(
            () => GuardStartup.VerifyTimeZone(_ => throw new TimeZoneNotFoundException("missing")));

        StringAssert.Contains(ex.Message, GuardSettings.SummaryTimeZoneId, StringComparison.Ordinal);
    }

    [TestMethod]
    public void TimeZone_WrongRules_FailsLoudly()
    {
        var utc = TimeZoneInfo.Utc;

        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => GuardStartup.VerifyTimeZone(_ => utc));

        StringAssert.Contains(ex.Message, GuardSettings.SummaryTimeZoneId, StringComparison.Ordinal);
    }

    // ---- composition ----

    private sealed class FakeLifetime : Microsoft.Extensions.Hosting.IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }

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

    [TestMethod]
    [DataRow(NotifyMode.Functions)]
    [DataRow(NotifyMode.GitHub)]
    public void Runtime_CanBeBuilt_WithoutCallingAzure(NotifyMode mode)
    {
        var credential = new NoTokenCredential();
        var options = GuardEnvironment.Read(Env(Core().Concat(Mail()).ToArray()));
        using var http = new HttpClient();

        var runtime = GuardRuntime.Create(options, credential, http, new ListLog(), _ => { }, mode);

        Assert.IsNotNull(runtime.NewReaper(GuardSettings.ReaperAName));
        Assert.IsNotNull(runtime.NewReaper(GuardSettings.ReaperBName));
        Assert.IsNotNull(runtime.NewSummary());
        Assert.IsNotNull(runtime.Emergency);
        Assert.IsNotNull(runtime.LabNotes, "the summary needs the notes to mark labs started with --manual as UNESTIMATED");
        Assert.AreEqual(0, credential.Requests);
    }

    [TestMethod]
    [DataRow(NotifyMode.Functions, typeof(FallbackNotifier))]
    [DataRow(NotifyMode.GitHub, typeof(BroadcastNotifier))]
    public void Runtime_WithMail_WiresTheRightNotifierChainForTheMode(NotifyMode mode, Type expected)
    {
        var options = GuardEnvironment.Read(Env(Core().Concat(Mail()).ToArray()));
        using var http = new HttpClient();

        var runtime = GuardRuntime.Create(options, new NoTokenCredential(), http, new ListLog(), _ => { }, mode);

        Assert.AreEqual(expected, runtime.Notifier.GetType(), "Functions: email first, the log line only if it fails. GitHub: both, every time.");
    }

    [TestMethod]
    [DataRow(NotifyMode.Functions)]
    [DataRow(NotifyMode.GitHub)]
    public void Runtime_WithoutMail_UsesTheLogLineAlone(NotifyMode mode)
    {
        var options = GuardEnvironment.Read(Env(Core()));
        using var http = new HttpClient();

        var runtime = GuardRuntime.Create(options, new NoTokenCredential(), http, new ListLog(), _ => { }, mode);

        Assert.IsInstanceOfType<LogAlertNotifier>(runtime.Notifier);
    }

    [TestMethod]
    public void Runtime_WithoutMailSettings_StillBuilds_AndSaysSo()
    {
        var credential = new NoTokenCredential();
        var options = GuardEnvironment.Read(Env(Core()));
        var log = new ListLog();
        using var http = new HttpClient();

        var runtime = GuardRuntime.Create(options, credential, http, log, _ => { }, NotifyMode.Functions);

        Assert.IsNotNull(runtime.NewSummary());
        Assert.IsTrue(log.Lines.Any(l => l.StartsWith("WARN", StringComparison.Ordinal) && l.Contains("email", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public void FunctionsApp_EveryFunctionCanBeCreatedFromTheRegistrations()
    {
        var credential = new NoTokenCredential();
        var options = GuardEnvironment.Read(Env(Core().Concat(Mail()).ToArray()));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostApplicationLifetime, FakeLifetime>(); // the real host provides it
        PizzaExpress.Cloud.Functions.GuardServiceRegistration.AddGuard(services, options, credential);
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(ActivatorUtilities.CreateInstance<PizzaExpress.Cloud.Functions.ReaperTimer>(provider));
        Assert.IsNotNull(ActivatorUtilities.CreateInstance<PizzaExpress.Cloud.Functions.EmergencyStop>(provider));
        Assert.IsNotNull(ActivatorUtilities.CreateInstance<PizzaExpress.Cloud.Functions.DailySummaryTimer>(provider));
        Assert.AreEqual(0, credential.Requests, "building the app never calls Azure");
    }

    [TestMethod]
    public async Task NoCoreApps_SaysThereAreNone_AndStopsNothing()
    {
        var result = await new NoCoreApps().StopAsync();

        Assert.AreEqual(0, result.Stopped.Count);
        Assert.AreEqual(0, result.Failed.Count);
        StringAssert.Contains(result.Note, "No core apps", StringComparison.Ordinal);
    }
}
