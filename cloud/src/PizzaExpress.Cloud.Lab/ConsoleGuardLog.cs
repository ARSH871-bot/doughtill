using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.PeLab;

/// <summary>Writes what the guard says to the console (a GitHub Actions run log). Wrap it in <see cref="RedactingGuardLog"/>: that log is public.</summary>
public sealed class ConsoleGuardLog : IGuardLog
{
    private readonly TextWriter _writer;

    public ConsoleGuardLog(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
    }

    public void Info(string message) => _writer.WriteLine("[info] " + message);

    public void Warning(string message) => _writer.WriteLine("[warn] " + message);

    public void Error(string message) => _writer.WriteLine("[error] " + message);
}
