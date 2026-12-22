using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

/// <summary>
/// Values that must never reach a log, built at run time so no id or address is ever written into a source file.
/// </summary>
internal static class Sensitive
{
    public static readonly string SubscriptionId = Guid.NewGuid().ToString();

    public static readonly string ObjectId = Guid.NewGuid().ToString();

    public static readonly string Email = string.Concat("owner", "@", "mail.test");

    /// <summary>The shape of a real Azure authorization failure: it names the caller, the object id and the whole scope.</summary>
    public static string AuthorizationFailedMessage() =>
        $"AuthorizationFailed: The client '{Email}' with object id '{ObjectId}' does not have authorization to perform action "
        + $"'Microsoft.Resources/subscriptions/resourceGroups/delete' over scope '/subscriptions/{SubscriptionId}/resourceGroups/rg-pe-lab-demo' "
        + "or the scope is invalid.";

    public static void AssertClean(string? text)
    {
        Assert.IsNotNull(text);
        Assert.IsFalse(text.Contains(SubscriptionId, StringComparison.OrdinalIgnoreCase), "subscription id leaked: " + text);
        Assert.IsFalse(text.Contains(ObjectId, StringComparison.OrdinalIgnoreCase), "object id leaked: " + text);
        Assert.IsFalse(text.Contains(Email, StringComparison.OrdinalIgnoreCase), "email leaked: " + text);
        Assert.IsFalse(text.Contains('@', StringComparison.Ordinal), "an address leaked: " + text);
        Assert.IsFalse(
            Regex.IsMatch(text, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.CultureInvariant),
            "a GUID leaked: " + text);
    }
}
