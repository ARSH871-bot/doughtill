using Azure;
using Azure.Identity;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Decides what an Azure or credential exception means, from its TYPE and status (never from its message text). The adapters use it
/// to set <see cref="DeleteFailureKind"/>; the hosts use it for exceptions that did not come through an adapter result.
/// </summary>
public static class FailureClassifier
{
    /// <summary>
    /// True when the identity is not allowed (HTTP 401 or 403) or has no usable credential (<see cref="AuthenticationFailedException"/>,
    /// <see cref="CredentialUnavailableException"/>), anywhere in the exception chain. A reaper in this state cannot delete anything.
    /// </summary>
    public static bool IsPermission(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        switch (exception)
        {
            case RequestFailedException { Status: 401 or 403 }:
            case AuthenticationFailedException:
                return true;
            case AggregateException aggregate:
                return aggregate.InnerExceptions.Any(IsPermission);
            default:
                return exception.InnerException is not null && IsPermission(exception.InnerException);
        }
    }

    /// <summary>The delete failure kind for an Azure answer.</summary>
    public static DeleteFailureKind KindOf(RequestFailedException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception.Status switch
        {
            401 or 403 => DeleteFailureKind.Permission,
            409 => DeleteFailureKind.Conflict,
            408 or 429 or 500 or 502 or 503 or 504 => DeleteFailureKind.Throttled,
            _ => DeleteFailureKind.Other,
        };
    }
}
