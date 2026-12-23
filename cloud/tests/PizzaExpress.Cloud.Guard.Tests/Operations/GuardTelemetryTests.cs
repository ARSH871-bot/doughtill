using Microsoft.ApplicationInsights;
using Microsoft.Azure.Functions.Worker;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Functions;

namespace PizzaExpress.Cloud.Guard.Tests.Operations;

/// <summary>
/// Fix round 1 (M8): the GUARD-ALERT line must really arrive in Application Insights from the isolated worker. These tests build the
/// worker's real logging pipeline (the same extension the host calls) with a capturing channel instead of the network, log the way the
/// guard logs, and look at what Application Insights would have been sent.
/// </summary>
[TestClass]
public class GuardTelemetryTests
{
    private sealed class CapturingChannel : ITelemetryChannel
    {
        private readonly List<ITelemetry> _items = new();

        public IReadOnlyList<ITelemetry> Items
        {
            get
            {
                lock (_items)
                {
                    return _items.ToList();
                }
            }
        }

        public bool? DeveloperMode { get; set; }

        public string? EndpointAddress { get; set; }

        public void Send(ITelemetry item)
        {
            lock (_items)
            {
                _items.Add(item);
            }
        }

        public void Flush()
        {
        }

        public void Dispose()
        {
        }
    }

    private static (ServiceProvider Provider, CapturingChannel Channel) Pipeline(Action<IServiceCollection> configure)
    {
        var channel = new CapturingChannel();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["APPLICATIONINSIGHTS_CONNECTION_STRING"] = "InstrumentationKey=00000000-0000-0000-0000-000000000000",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<ITelemetryChannel>(channel);
        services.AddLogging();
        configure(services);
        return (services.BuildServiceProvider(), channel);
    }

    private static IReadOnlyList<TraceTelemetry> Traces(ServiceProvider provider, CapturingChannel channel)
    {
        provider.GetRequiredService<TelemetryClient>().Flush();
        return channel.Items.OfType<TraceTelemetry>().ToList();
    }

    [TestMethod]
    public async Task TheAlertLine_LoggedAtErrorLikeTheGuardDoes_ReachesApplicationInsights_WithTheGuardAlertPrefix()
    {
        var (provider, channel) = Pipeline(s => s.AddGuardTelemetry());
        await using (provider)
        {
            var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Guard.Alert");

            logger.LogError("{Line}", "GUARD-ALERT | Lab delete failed | something happened");

            var trace = Traces(provider, channel).Single(t => t.Message.StartsWith("GUARD-ALERT", StringComparison.Ordinal));
            Assert.AreEqual(SeverityLevel.Error, trace.SeverityLevel);
            Assert.AreEqual("GUARD-ALERT | Lab delete failed | something happened", trace.Message, "the whole line, nothing wrapped around it");
        }
    }

    [TestMethod]
    public async Task InformationLines_AlsoArrive_SoTheRunHistoryIsThereToo()
    {
        var (provider, channel) = Pipeline(s => s.AddGuardTelemetry());
        await using (provider)
        {
            provider.GetRequiredService<ILoggerFactory>().CreateLogger("Guard").LogInformation("{Message}", "Reaper A finished: 0 deleted");

            Assert.IsTrue(Traces(provider, channel).Any(t => t.Message == "Reaper A finished: 0 deleted"));
        }
    }

    [TestMethod]
    public async Task WithoutOurConfiguration_ApplicationInsightsDropsInformation_WhichIsWhyTheConfigurationExists()
    {
        var (provider, channel) = Pipeline(s =>
        {
            s.AddApplicationInsightsTelemetryWorkerService();
            s.ConfigureFunctionsApplicationInsights();
        });
        await using (provider)
        {
            var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Guard");
            logger.LogInformation("{Message}", "an information line");
            logger.LogError("{Message}", "GUARD-ALERT | still arrives at Error");

            var messages = Traces(provider, channel).Select(t => t.Message).ToList();
            Assert.IsFalse(messages.Contains("an information line"), "the default rule filters below Warning");
            Assert.IsTrue(messages.Contains("GUARD-ALERT | still arrives at Error"));
        }
    }

    [TestMethod]
    public async Task SamplingIsOff_SoNoAlertLineIsEverSampledAway()
    {
        var (provider, channel) = Pipeline(s => s.AddGuardTelemetry());
        await using (provider)
        {
            var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Guard.Alert");

            for (var i = 0; i < 500; i++)
            {
                logger.LogError("{Line}", "GUARD-ALERT | burst " + i);
            }

            Assert.AreEqual(500, Traces(provider, channel).Count(t => t.Message.StartsWith("GUARD-ALERT", StringComparison.Ordinal)));
            Assert.IsFalse(
                provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.ApplicationInsights.WorkerService.ApplicationInsightsServiceOptions>>().Value.EnableAdaptiveSampling,
                "adaptive sampling is switched off in the options the SDK uses");
        }
    }

    [TestMethod]
    public async Task TheGuardCategories_AreNotFilteredAtAnyLevelTheGuardUses()
    {
        var (provider, _) = Pipeline(s => s.AddGuardTelemetry());
        await using (provider)
        {
            var factory = provider.GetRequiredService<ILoggerFactory>();
            foreach (var category in new[] { "Guard", "Guard.Alert" })
            {
                var logger = factory.CreateLogger(category);
                Assert.IsTrue(logger.IsEnabled(LogLevel.Information), category + " at Information");
                Assert.IsTrue(logger.IsEnabled(LogLevel.Warning), category + " at Warning");
                Assert.IsTrue(logger.IsEnabled(LogLevel.Error), category + " at Error");
            }
        }
    }
}
