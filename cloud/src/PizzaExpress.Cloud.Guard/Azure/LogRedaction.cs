using System.Text;
using System.Text.RegularExpressions;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Masks what must never reach a log or the console: GUIDs (subscription, tenant, client and object ids), email addresses,
/// whole Azure resource ids, bearer tokens, shared-access signatures and account keys. The reasons these adapters return
/// (<see cref="DeleteResult"/>, <see cref="Reading{T}"/>, <see cref="NotifyResult"/>) go through <see cref="Redact"/> when they are
/// made, and a host that logs an exception itself should use <see cref="Describe"/>. The workflows run in a public repository
/// with public logs, and Azure's own error text (for example "AuthorizationFailed") names the caller and the whole scope.
/// </summary>
public static partial class LogRedaction
{
    private const int MatchTimeoutMs = 1000;

    // Order matters: the whole resource id first (so the group name and ids inside it go together), then the single values.
    [GeneratedRegex(@"/subscriptions/[^\s""'<>,;)\]}]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeoutMs)]
    private static partial Regex ResourceIdPattern();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}", RegexOptions.CultureInvariant, MatchTimeoutMs)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeoutMs)]
    private static partial Regex GuidPattern();

    [GeneratedRegex(@"\bBearer\s+[A-Za-z0-9._~+/=\-]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeoutMs)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"\bsig=[^&\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeoutMs)]
    private static partial Regex SignaturePattern();

    [GeneratedRegex(@"\b(AccountKey|SharedAccessKey|SharedAccessSignature)=[^;\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeoutMs)]
    private static partial Regex KeyPattern();

    /// <summary>The text with every sensitive value replaced by a marker such as <c>&lt;guid&gt;</c>. Safe to call twice; <c>null</c> is empty.</summary>
    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = ResourceIdPattern().Replace(text, "<resource-id>");
        result = EmailPattern().Replace(result, "<email>");
        result = GuidPattern().Replace(result, "<guid>");
        result = BearerPattern().Replace(result, "Bearer <token>");
        result = SignaturePattern().Replace(result, "sig=<redacted>");
        return KeyPattern().Replace(result, "$1=<redacted>");
    }

    /// <summary>"Type: message" for the exception and each inner exception, redacted. For hosts that log an exception from these adapters.</summary>
    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var text = new StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (text.Length > 0)
            {
                text.Append(" <- ");
            }

            text.Append(current.GetType().Name).Append(": ").Append(Redact(current.Message));
        }

        return text.ToString();
    }
}
