using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

public sealed record CoreAppsResult(IReadOnlyList<string> Stopped, IReadOnlyList<string> Failed, string Note);

public interface ICoreApps
{
    Task<CoreAppsResult> StopAsync(CancellationToken cancellationToken = default);
}

public interface IAlertRuleCounter
{
    Task<Reading<int>> CountAsync(CancellationToken cancellationToken = default);
}
