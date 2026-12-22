namespace PizzaExpress.Cloud.Guard.Adapters;

// Namespace note: the folder is Azure/ but the namespace is Adapters on purpose. A namespace called
// PizzaExpress.Cloud.Guard.Azure would shadow the real Azure.* SDK namespaces for every file inside
// PizzaExpress.Cloud.Guard (and its tests), so "Azure.Core.X" would stop compiling there.

/// <summary>
/// An answer that Azure may be unable to give right now (cost data for a new subscription, a missing permission,
/// throttling). It is either a real value or an explicit "unavailable" with the reason, so an outage can never be
/// mistaken for "0" or for "nothing found". Reading <see cref="Value"/> of an unavailable answer throws.
/// </summary>
public sealed class Reading<T>
{
    private readonly T? _value;

    private Reading(bool isAvailable, T? value, string? unavailableReason)
    {
        IsAvailable = isAvailable;
        _value = value;
        UnavailableReason = unavailableReason;
    }

    /// <summary>True when <see cref="Value"/> is a real answer.</summary>
    public bool IsAvailable { get; }

    /// <summary>Why there is no answer (redacted: no GUIDs, addresses or resource ids); <c>null</c> when <see cref="IsAvailable"/>.</summary>
    public string? UnavailableReason { get; }

    /// <summary>The answer. Throws <see cref="InvalidOperationException"/> when the reading is unavailable.</summary>
    public T Value => IsAvailable
        ? _value!
        : throw new InvalidOperationException("The reading is unavailable: " + UnavailableReason);

    public static Reading<T> Of(T value) => new(true, value, null);

    public static Reading<T> Unavailable(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new Reading<T>(false, default, LogRedaction.Redact(reason));
    }

    /// <summary>Gets the value when there is one.</summary>
    public bool TryGet(out T value)
    {
        value = IsAvailable ? _value! : default!;
        return IsAvailable;
    }

    public override string ToString() => IsAvailable ? $"Available({_value})" : $"Unavailable({UnavailableReason})";
}
