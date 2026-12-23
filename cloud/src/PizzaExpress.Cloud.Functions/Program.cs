using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using PizzaExpress.Cloud.Functions;
using PizzaExpress.Cloud.Guard.Operations;

// Reaper A and the emergency stop. Everything that can be wrong with the settings or the machine is checked HERE, at start-up, so a
// broken deployment fails loudly (and Reaper B reports the missing heartbeat) instead of quietly never reaping anything.
GuardStartup.VerifyTimeZone();

var builder = FunctionsApplication.CreateBuilder(args);

// The GUARD-ALERT line (the second notification channel) only reaches Log Analytics when Application Insights is connected.
if (string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    Console.Error.WriteLine(
        "WARNING: APPLICATIONINSIGHTS_CONNECTION_STRING is not set, so the GUARD-ALERT log lines will not reach Log Analytics "
        + "(email is then the only alert channel).");
}

builder.Services.AddGuardTelemetry();
builder.Services.AddGuard(GuardEnvironment.Read(name => builder.Configuration[name]));
builder.Build().Run();
