using System.Globalization;
using Azure;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>How hard <see cref="ResourceGroupService"/> tries before it reports a failure.</summary>
public sealed record ResourceGroupOptions
{
    /// <summary>Retries (after the first attempt) for throttling and transient Azure errors.</summary>
    public int ThrottleRetries { get; init; } = 3;

    /// <summary>Wait before the first retry; it doubles each time.</summary>
    public TimeSpan RetryBackoff { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How often to ask whether the group is gone.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long to wait for the group to disappear before reporting a failure (counted in poll intervals).</summary>
    public TimeSpan PollTimeout { get; init; } = TimeSpan.FromMinutes(10);
}

/// <summary>
/// The rules around Azure's resource group calls (everything the Azure call itself does not decide):
/// <list type="bullet">
/// <item>Delete refuses anything that is not provably a lab (<see cref="LabRules.HasLabIdentity"/>), whatever the caller asked.</item>
/// <item>Delete retries throttling and transient errors 3 times with doubling backoff, does not re-delete a group already in
/// ProvisioningState "Deleting", then polls until the group is gone, and reports a group that is still there as failed.</item>
/// <item>Create refuses names that fail <see cref="LabRules.IsValidLabName"/>, expiries a reaper would not accept, and an
/// existing group (it never overwrites someone else's tags); it writes exactly the three tags.</item>
/// </list>
/// </summary>
public sealed class ResourceGroupService : IResourceGroups
{
    private const string Deleting = "Deleting";
    private const string FailedState = "Failed";

    private readonly IResourceGroupApi _api;
    private readonly ResourceGroupOptions _options;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public ResourceGroupService(
        IResourceGroupApi api,
        ResourceGroupOptions? options = null,
        TimeProvider? timeProvider = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        ArgumentNullException.ThrowIfNull(api);
        _api = api;
        _options = options ?? new ResourceGroupOptions();
        _time = timeProvider ?? TimeProvider.System;
        _delay = delay ?? ((wait, token) => Task.Delay(wait, token));

        if (_options.ThrottleRetries < 0 || _options.RetryBackoff < TimeSpan.Zero || _options.PollInterval <= TimeSpan.Zero
            || _options.PollTimeout < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Retries, backoff and poll settings must not be negative (poll interval above zero).");
        }
    }

    public Task<IReadOnlyList<ResourceGroupInfo>> ListAsync(CancellationToken cancellationToken = default) =>
        WithRetryAsync(token => _api.ListAsync(token), cancellationToken);

    public async Task<DeleteResult> DeleteAsync(string name, CancellationToken cancellationToken = default)
    {
        if (!LabRules.IsValidLabName(name))
        {
            return DeleteResult.Failed($"Delete refused: '{name}' is not a valid lab group name, so it is never deleted.", DeleteFailureKind.Refused);
        }

        ResourceGroupInfo? group;
        try
        {
            group = await WithRetryAsync(token => _api.GetAsync(name, token), cancellationToken);
        }
        catch (RequestFailedException ex)
        {
            return DeleteResult.Failed(
                $"Could not read '{name}' before deleting it, so nothing was deleted: {Describe(ex)}", FailureClassifier.KindOf(ex));
        }

        if (group is null)
        {
            return DeleteResult.Success; // already gone: nothing to delete, nothing to verify
        }

        if (!LabRules.HasLabIdentity(group))
        {
            return DeleteResult.Failed(
                $"Delete refused: '{name}' fails a lab identity check (name, tag project=pizza-express, tag tier=lab), so it is never deleted.",
                DeleteFailureKind.Refused);
        }

        if (!string.Equals(group.ProvisioningState, Deleting, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                await WithRetryAsync(
                    async token =>
                    {
                        await _api.BeginDeleteAsync(name, token);
                        return true;
                    },
                    cancellationToken);
            }
            catch (RequestFailedException ex) when (ex.Status == 404)
            {
                // It vanished between the read and the delete; the verification below confirms it.
            }
            catch (RequestFailedException ex)
            {
                return DeleteResult.Failed($"Azure would not delete '{name}': {Describe(ex)}", FailureClassifier.KindOf(ex));
            }
        }

        return await WaitUntilGoneAsync(name, cancellationToken);
    }

    public async Task<ResourceGroupInfo> CreateLabAsync(string name, DateTimeOffset expiresUtc, CancellationToken cancellationToken = default)
    {
        if (!LabRules.IsValidLabName(name))
        {
            throw new ArgumentException(
                $"'{name}' is not a valid lab name: it must be '{GuardSettings.LabPrefix}' plus 1 to {GuardSettings.MaxLabNameSuffixLength} "
                + "characters (a-z, 0-9 or dash, starting and ending with a letter or digit).",
                nameof(name));
        }

        var now = _time.GetUtcNow();
        var latest = now + GuardSettings.MaxLabLength + GuardSettings.ExpiryClockSkewAllowance;
        if (expiresUtc <= now || expiresUtc > latest)
        {
            throw new ArgumentOutOfRangeException(
                nameof(expiresUtc),
                expiresUtc,
                $"A lab must expire after now and no later than {GuardSettings.MaxLabLength.TotalHours.ToString("0", CultureInfo.InvariantCulture)} hours ahead; "
                + "a later expiry could never be reaped.");
        }

        var existing = await WithRetryAsync(token => _api.GetAsync(name, token), cancellationToken);
        if (existing is not null)
        {
            throw new InvalidOperationException($"A resource group named '{name}' already exists; its tags are never overwritten. Pick another name or run `down` first.");
        }

        var tags = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [GuardSettings.ProjectTagKey] = GuardSettings.ProjectTagValue,
            [GuardSettings.TierTagKey] = GuardSettings.TierLab,
            [GuardSettings.ExpiresTagKey] = LabRules.FormatExpires(expiresUtc),
        };

        return await WithRetryAsync(token => _api.CreateOrUpdateAsync(name, GuardSettings.Region, tags, token), cancellationToken);
    }

    /// <summary>
    /// Asks every poll interval whether the group is gone. A group that reports "Failed" is a failed delete at once;
    /// "Deleting" (or anything else) is in progress until the timeout, then it is reported as still there.
    /// </summary>
    private async Task<DeleteResult> WaitUntilGoneAsync(string name, CancellationToken cancellationToken)
    {
        var checks = (int)Math.Min(int.MaxValue - 1, (_options.PollTimeout.Ticks / _options.PollInterval.Ticks) + 1);
        string? lastState = null;

        for (var check = 1; check <= checks; check++)
        {
            ResourceGroupInfo? group;
            try
            {
                group = await WithRetryAsync(token => _api.GetAsync(name, token), cancellationToken);
            }
            catch (RequestFailedException ex)
            {
                return DeleteResult.Failed($"Could not confirm whether '{name}' is gone: {Describe(ex)}", FailureClassifier.KindOf(ex));
            }

            if (group is null)
            {
                return DeleteResult.Success;
            }

            lastState = group.ProvisioningState;
            if (string.Equals(lastState, FailedState, StringComparison.OrdinalIgnoreCase))
            {
                return DeleteResult.Failed(
                    $"Azure reports '{name}' in state '{lastState}' after the delete; it is still there.", DeleteFailureKind.StillThere);
            }

            if (check < checks)
            {
                await _delay(_options.PollInterval, cancellationToken);
            }
        }

        return DeleteResult.Failed(
            $"'{name}' is still there after {_options.PollTimeout.TotalMinutes.ToString("0.#", CultureInfo.InvariantCulture)} minutes "
            + $"(Azure state '{lastState ?? "unknown"}'); it will be checked again on the next pass.",
            DeleteFailureKind.StillThere);
    }

    /// <summary>Runs an Azure call; throttling and transient server errors are retried with doubling backoff, anything else is rethrown.</summary>
    private async Task<T> WithRetryAsync<T>(Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        var wait = _options.RetryBackoff;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await call(cancellationToken);
            }
            catch (RequestFailedException ex) when (IsTransient(ex.Status) && attempt < _options.ThrottleRetries)
            {
                await _delay(wait, cancellationToken);
                wait += wait;
            }
        }
    }

    /// <summary>Throttling (429), request timeout (408) and server-side errors that normally clear by themselves.</summary>
    internal static bool IsTransient(int status) => status is 408 or 429 or 500 or 502 or 503 or 504;

    private static string Describe(RequestFailedException ex)
    {
        var code = string.IsNullOrWhiteSpace(ex.ErrorCode) ? string.Empty : " " + ex.ErrorCode;
        var kind = ex.Status == 429 ? " (throttled)" : string.Empty;
        return $"HTTP {ex.Status.ToString(CultureInfo.InvariantCulture)}{code}{kind}: {ex.Message}";
    }
}
