using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>
/// Where the operations write what they do. The Functions host maps it to its logger and the pe-lab command to the console
/// (a public GitHub Actions log). Implementations must never print a secret; wrap them in <see cref="RedactingGuardLog"/>.
/// </summary>
public interface IGuardLog
{
    void Info(string message);

    void Warning(string message);

    void Error(string message);
}

/// <summary>Masks GUIDs, addresses, resource ids and tokens (<see cref="LogRedaction"/>) before anything reaches the real log.</summary>
public sealed class RedactingGuardLog : IGuardLog
{
    private readonly IGuardLog _inner;

    public RedactingGuardLog(IGuardLog inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public void Info(string message) => _inner.Info(LogRedaction.Redact(message));

    public void Warning(string message) => _inner.Warning(LogRedaction.Redact(message));

    public void Error(string message) => _inner.Error(LogRedaction.Redact(message));
}
