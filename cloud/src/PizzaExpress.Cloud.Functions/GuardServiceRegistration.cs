using Azure.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PizzaExpress.Cloud.Guard;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.Functions;

/// <summary>
/// Registers the guard for the Functions host: the runtime (built from the settings, never calling Azure while it is built) and the
/// three things the functions are created from. In Azure the credential is the app's managed identity.
/// </summary>
public static class GuardServiceRegistration
{
    public static IServiceCollection AddGuard(this IServiceCollection services, AzureGuardOptions options, TokenCredential? credential = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services.AddSingleton(provider =>
        {
            var loggers = provider.GetRequiredService<ILoggerFactory>();
            var log = new RedactingGuardLog(new LoggerGuardLog(loggers.CreateLogger("Guard")));
            var alertLogger = loggers.CreateLogger("Guard.Alert");
            return GuardRuntime.Create(
                options,
                credential ?? AzureGuardFactory.DefaultCredential(),
                new HttpClient(),
                log,
                line => alertLogger.LogError("{Line}", line),
                NotifyMode.Functions);
        });
        services.AddSingleton(provider => provider.GetRequiredService<GuardRuntime>().NewReaper(GuardSettings.ReaperAName));
        services.AddSingleton(provider => provider.GetRequiredService<GuardRuntime>().NewSummary());
        services.AddSingleton(provider => provider.GetRequiredService<GuardRuntime>().Emergency);
        return services;
    }
}
