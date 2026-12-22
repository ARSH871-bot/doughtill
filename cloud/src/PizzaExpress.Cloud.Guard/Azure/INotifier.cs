namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>What happened to a message: which channel delivered it (or none) and why the other channels failed.</summary>
public sealed record NotifyResult(bool Sent, string? Channel, IReadOnlyList<string> Failures)
{
    public override string ToString() =>
        (Sent ? "Sent via " + Channel : "NOT SENT") + (Failures.Count == 0 ? string.Empty : " (failures: " + string.Join("; ", Failures) + ")");
}

/// <summary>
/// Sends the owner a message (the daily summary, failure alerts). Implementations do not throw because a send failed:
/// they return <see cref="NotifyResult"/> with <c>Sent = false</c> and the reason, and the caller must look at it.
/// </summary>
public interface INotifier
{
    Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default);
}

/// <summary>The thin, SDK-bound layer under <see cref="EmailNotifier"/>: sends one plain-text email to the owner or throws.</summary>
public interface IEmailTransport
{
    Task SendAsync(string subject, string plainText, CancellationToken cancellationToken);
}
