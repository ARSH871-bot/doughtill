using Microsoft.ApplicationInsights.WorkerService;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace PizzaExpress.Cloud.Functions;

/// <summary>
/// Worker-side logging to Application Insights, so the GUARD-ALERT line (the second notification channel, ruling R-C11) really reaches
/// the guard's Log Analytics workspace. In the isolated worker, logs only go to Application Insights by themselves when the worker
/// SDK is added (Microsoft's guide), and the SDK comes with two defaults that would break the channel:
/// <list type="bullet">
/// <item>a logging rule that drops everything below Warning for its provider (the run history lines vanish; removed here);</item>
/// <item>adaptive sampling, which may discard telemetry when it is busy (switched off: the guard sends a handful of lines a day,
/// and an alert line that was sampled away would be a silent failure).</item>
/// </list>
/// It needs <c>APPLICATIONINSIGHTS_CONNECTION_STRING</c> (an app setting set by the infrastructure template) and nothing else.
/// </summary>
public static class GuardTelemetry
{
    private const string ApplicationInsightsProvider = "Microsoft.Extensions.Logging.ApplicationInsights.ApplicationInsightsLoggerProvider";

    public static IServiceCollection AddGuardTelemetry(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddApplicationInsightsTelemetryWorkerService(
            (ApplicationInsightsServiceOptions options) =>
            {
                options.EnableAdaptiveSampling = false;
            });
        services.ConfigureFunctionsApplicationInsights();

        // Registered after the SDK's own configuration, so it runs after it and sees the rule it added.
        services.Configure<LoggerFilterOptions>(options =>
        {
            var defaultRule = options.Rules.FirstOrDefault(rule => rule.ProviderName == ApplicationInsightsProvider);
            if (defaultRule is not null)
            {
                options.Rules.Remove(defaultRule);
            }
        });

        return services;
    }
}
