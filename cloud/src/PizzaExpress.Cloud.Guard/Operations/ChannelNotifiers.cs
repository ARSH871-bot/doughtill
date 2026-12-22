using System.Text;
using System.Text.RegularExpressions;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>
/// The second notification channel (ruling R-C11): one structured log line that starts with <c>GUARD-ALERT</c>. In Azure the
/// Functions logger carries it to the guard's Log Analytics workspace, where the one log-search alert emails it; in GitHub Actions
/// it lands in the run log. It cannot fail the way an email service can, so it is always the last channel. The line is redacted,
/// has no line breaks and is cut to <c>maxLength</c> characters.
/// </summary>
public sealed partial class LogAlertNotifier : INotifier
{
    public const string ChannelName = "Guard alert log line";

    private readonly Action<string> _write;
    private readonly int _maxLength;

    public LogAlertNotifier(Action<string> write, int maxLength = 1800)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 64);
        _write = write;
        _maxLength = maxLength;
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WhiteSpace();

    public Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var line = new StringBuilder(GuardSettings.AlertLogPrefix)
            .Append(" | ").Append(OneLine(subject))
            .Append(" | ").Append(OneLine(text))
            .ToString();
        if (line.Length > _maxLength)
        {
            const string cut = "...(cut)";
            line = line[..(_maxLength - cut.Length)] + cut;
        }

        try
        {
            _write(line);
            return Task.FromResult(new NotifyResult(true, ChannelName, Array.Empty<string>()));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Task.FromResult(new NotifyResult(false, null, new[] { $"{ChannelName}: {LogRedaction.Describe(ex)}" }));
        }
    }

    private static string OneLine(string text) => WhiteSpace().Replace(LogRedaction.Redact(text), " ").Trim();
}

/// <summary>
/// Sends to EVERY channel (unlike <see cref="FallbackNotifier"/>, which stops at the first that delivers). GitHub mode uses it so
/// the Actions log always carries the alert line next to the email. It counts as sent when at least one channel delivered.
/// </summary>
public sealed class BroadcastNotifier : INotifier
{
    private readonly INotifier[] _channels;

    public BroadcastNotifier(params INotifier[] channels)
    {
        if (channels is null || channels.Length == 0 || channels.Any(c => c is null))
        {
            throw new ArgumentException("A broadcast notifier needs at least one channel, and none may be null.", nameof(channels));
        }

        _channels = channels.ToArray();
    }

    public async Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default)
    {
        var failures = new List<string>();
        string? firstDelivered = null;
        foreach (var channel in _channels)
        {
            try
            {
                var result = await channel.SendAsync(subject, text, cancellationToken);
                failures.AddRange(result.Failures);
                if (result.Sent)
                {
                    firstDelivered ??= result.Channel;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures.Add($"{channel.GetType().Name}: {LogRedaction.Describe(ex)}");
            }
        }

        return new NotifyResult(firstDelivered is not null, firstDelivered, failures);
    }
}
