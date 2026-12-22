using System.Globalization;
using Azure;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Sends the owner a plain-text email through an <see cref="IEmailTransport"/> (in Azure: Communication Services Email).
/// A failed send is returned as <see cref="NotifyResult"/> with <c>Sent = false</c> and the reason, never thrown, so one
/// broken channel cannot stop the work that wanted to report something.
/// </summary>
public sealed class EmailNotifier : INotifier
{
    public const string AcsChannelName = "Azure Communication Services Email";

    private readonly IEmailTransport _transport;
    private readonly string _channelName;

    public EmailNotifier(IEmailTransport transport, string channelName = AcsChannelName)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentException.ThrowIfNullOrWhiteSpace(channelName);
        _transport = transport;
        _channelName = channelName;
    }

    public async Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        // One line only: a newline in a subject would let text start a new mail header.
        var oneLine = subject.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

        try
        {
            await _transport.SendAsync(oneLine, text, cancellationToken);
            return new NotifyResult(true, _channelName, Array.Empty<string>());
        }
        catch (RequestFailedException ex)
        {
            return Failed($"HTTP {ex.Status.ToString(CultureInfo.InvariantCulture)}: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failed(ex.Message);
        }
    }

    private NotifyResult Failed(string reason) => new(false, null, new[] { $"{_channelName}: {reason}" });
}

/// <summary>
/// Tries each channel in order and stops at the first that delivers, so a message is never sent twice. The result says
/// which channel worked and what the earlier ones reported. If none delivers, <c>Sent</c> is false and every reason is kept.
/// </summary>
public sealed class FallbackNotifier : INotifier
{
    private readonly INotifier[] _channels;

    public FallbackNotifier(params INotifier[] channels)
    {
        if (channels is null || channels.Length == 0 || channels.Any(c => c is null))
        {
            throw new ArgumentException("A fallback notifier needs at least one channel, and none may be null.", nameof(channels));
        }

        _channels = channels.ToArray();
    }

    public async Task<NotifyResult> SendAsync(string subject, string text, CancellationToken cancellationToken = default)
    {
        var failures = new List<string>();
        foreach (var channel in _channels)
        {
            NotifyResult result;
            try
            {
                result = await channel.SendAsync(subject, text, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures.Add($"{channel.GetType().Name}: {ex.Message}");
                continue;
            }

            if (result.Sent)
            {
                failures.AddRange(result.Failures);
                return new NotifyResult(true, result.Channel, failures);
            }

            failures.AddRange(result.Failures);
        }

        return new NotifyResult(false, null, failures);
    }
}
