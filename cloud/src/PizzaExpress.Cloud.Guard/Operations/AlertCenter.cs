using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>What happened to one alert: <see cref="Raised"/> is false when the same alert was already reported today.</summary>
public sealed record AlertOutcome(bool Raised, NotifyResult? Delivery);

/// <summary>
/// The one way the guard tells the owner something is wrong. A problem is keyed (a group name, a reaper, a level) and each key is
/// reported once per New Zealand day, so a delete that keeps failing does not send an email every 15 minutes. The text is redacted
/// before it goes out, and a channel that fails or throws is returned in the outcome, never thrown into the work that raised it.
/// The day's slot is two-phase: PENDING when a run takes it, DELIVERED only after a channel succeeded; a run killed in between leaves a
/// pending claim that the next run takes over after <see cref="GuardSettings.AlertClaimWindow"/>. Accepted trade-off: a cancellation that
/// arrives after the email left gives the slot back, so the next run can send ONE extra email (better than silence).
/// </summary>
public sealed class AlertCenter
{
    private readonly INotifier _notifier;
    private readonly IAlertGate _gate;
    private readonly IGuardLog _log;

    public AlertCenter(INotifier notifier, IAlertGate gate, IGuardLog log)
    {
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(log);
        _notifier = notifier;
        _gate = gate;
        _log = log;
    }

    /// <summary>
    /// Counts the key as reported today without sending anything, so a later, less important notice with the same key is
    /// suppressed (for example "nothing to delete" after "labs were deleted" the same day).
    /// </summary>
    public async Task ConsumeAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (await _gate.ClaimAsync(key, cancellationToken))
        {
            await _gate.ConfirmAsync(key, CancellationToken.None); // nothing is sent for it, so it is delivered at once and never goes stale
        }
    }

    public async Task<AlertOutcome> RaiseAsync(string key, string subject, string text, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var safeSubject = LogRedaction.Redact(subject);
        var safeText = LogRedaction.Redact(text);

        if (!await _gate.ClaimAsync(key, cancellationToken))
        {
            _log.Info($"Alert '{safeSubject}' was already reported today; not sent again.");
            return new AlertOutcome(false, null);
        }

        NotifyResult delivery;
        try
        {
            delivery = await _notifier.SendAsync(safeSubject, safeText, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Cancelled mid-send (the host is shutting down): nobody was told, so the day's slot is given back, on a token that this
            // same cancellation cannot cancel, and the cancellation carries on. The run that finishes the job can then send the alert.
            await _gate.ReleaseAsync(key, CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            delivery = new NotifyResult(false, null, new[] { "The notifier failed: " + LogRedaction.Describe(ex) });
        }

        _log.Warning($"ALERT: {safeSubject} ({delivery})");
        if (delivery.Sent)
        {
            // At least one channel reached the owner: the claim becomes DELIVERED (once for the day). Until now it was only PENDING, so a
            // run killed before this line leaves a claim that the next run takes over once the window has passed.
            await _gate.ConfirmAsync(key, CancellationToken.None);
        }
        else
        {
            // Nobody was told, so the day's slot must not be used up: the next run tries again.
            await _gate.ReleaseAsync(key, CancellationToken.None);
            _log.Error($"ALERT NOT DELIVERED: {safeSubject}. The owner was not told by any channel; it will be tried again on the next run.");
        }

        return new AlertOutcome(true, delivery);
    }
}
