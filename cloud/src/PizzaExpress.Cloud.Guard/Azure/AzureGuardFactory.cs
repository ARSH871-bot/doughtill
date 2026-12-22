using Azure.Communication.Email;
using Azure.Core;
using Azure.Data.Tables;
using Azure.Identity;
using Azure.ResourceManager;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Settings the real Azure adapters need. Nothing here is a secret, but none of it is committed either: the hosts read it from
/// app settings, environment variables or git-ignored local files.
/// </summary>
public sealed record AzureGuardOptions
{
    /// <summary>The project's subscription id (a GUID); anything else is refused at start-up.</summary>
    public string SubscriptionId { get; init; } = string.Empty;

    /// <summary>Table endpoint of the guard storage account, <c>https://&lt;account&gt;.table.core.windows.net</c>.</summary>
    public Uri? StateTableEndpoint { get; init; }

    /// <summary>The table for heartbeats, leases and the summary log (created by the infrastructure template).</summary>
    public string StateTableName { get; init; } = "guardstate";

    /// <summary>Endpoint of the Communication Services resource, <c>https://&lt;name&gt;.&lt;geo&gt;.communication.azure.com</c>.</summary>
    public Uri? CommunicationEndpoint { get; init; }

    /// <summary>The Azure-managed sender, <c>DoNotReply@&lt;guid&gt;.azurecomm.net</c>.</summary>
    public string? MailSenderAddress { get; init; }

    /// <summary>The owner's private address; never written to a file in the repository.</summary>
    public string? MailRecipientAddress { get; init; }

    /// <summary>
    /// Says which settings are set, never their values: the generated record text would print the subscription id and the
    /// owner's address into any log line that mentions the options.
    /// </summary>
    public override string ToString() =>
        $"{nameof(AzureGuardOptions)} {{ SubscriptionId = {State(SubscriptionId)}, StateTableEndpoint = {State(StateTableEndpoint)}, "
        + $"StateTableName = {StateTableName}, CommunicationEndpoint = {State(CommunicationEndpoint)}, "
        + $"MailSenderAddress = {State(MailSenderAddress)}, MailRecipientAddress = {State(MailRecipientAddress)} }}";

    private static string State(object? value) =>
        value is null || (value is string text && string.IsNullOrWhiteSpace(text)) ? "<not set>" : "<set>";
}

/// <summary>
/// Builds the real Azure adapters. Each method checks only the settings it needs and fails loudly at start-up if one is
/// missing (a safety net that quietly turns itself off is worse than one that will not start). Building an adapter never calls Azure.
/// Sign-in is <see cref="DefaultAzureCredential"/>: the managed identity in Azure, the signed-in developer locally, workload
/// identity in GitHub Actions. Create the credential once and share it.
/// </summary>
public static class AzureGuardFactory
{
    public static TokenCredential DefaultCredential() => new DefaultAzureCredential();

    public static IResourceGroups ResourceGroups(AzureGuardOptions options, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);
        RequireSubscription(options);
        return new ResourceGroupService(new ArmResourceGroupApi(new ArmClient(credential), options.SubscriptionId));
    }

    public static ICostQuery Costs(AzureGuardOptions options, TokenCredential credential, IResourceGroups groups)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(groups);
        RequireSubscription(options);
        return new CostQuery(new ArmCostQueryApi(new ArmClient(credential), options.SubscriptionId), groups);
    }

    public static IDefenderPlans Defender(AzureGuardOptions options, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);
        RequireSubscription(options);
        return new DefenderPlans(new ArmDefenderPricingApi(new ArmClient(credential), options.SubscriptionId));
    }

    public static IAlertRuleCounter AlertRules(AzureGuardOptions options, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);
        RequireSubscription(options);
        return new ArmAlertRuleCounter(new ArmClient(credential), options.SubscriptionId);
    }

    /// <summary>The public price list needs no sign-in. The caller owns the <see cref="HttpClient"/> (share one; do not create one per call).</summary>
    public static IPriceList Prices(HttpClient http) => new RetailPriceList(http);

    /// <summary>The table under heartbeats, leases and the summary log: <c>new Heartbeats(table)</c>, <c>new Leases(table)</c>, <c>new SummaryLog(table)</c>.</summary>
    public static IStateTable StateTable(AzureGuardOptions options, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);
        RequireHttps(options.StateTableEndpoint, nameof(options.StateTableEndpoint));
        if (string.IsNullOrWhiteSpace(options.StateTableName))
        {
            throw new ArgumentException("The state table name is required.", nameof(options));
        }

        return new AzureStateTable(new TableClient(options.StateTableEndpoint!, options.StateTableName, credential));
    }

    /// <summary>
    /// The email channel through Communication Services. To add a second channel put it behind a <see cref="FallbackNotifier"/>
    /// next to this one, so a failure of this channel is reported rather than lost.
    /// </summary>
    public static INotifier EmailNotifier(AzureGuardOptions options, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);
        RequireHttps(options.CommunicationEndpoint, nameof(options.CommunicationEndpoint));
        if (string.IsNullOrWhiteSpace(options.MailSenderAddress) || string.IsNullOrWhiteSpace(options.MailRecipientAddress))
        {
            throw new ArgumentException("Both the mail sender and the mail recipient address are required.", nameof(options));
        }

        var transport = new AcsEmailTransport(
            new EmailClient(options.CommunicationEndpoint!, credential), options.MailSenderAddress, options.MailRecipientAddress);
        return new EmailNotifier(transport);
    }

    private static void RequireSubscription(AzureGuardOptions options)
    {
        if (!Guid.TryParse(options.SubscriptionId, out _))
        {
            throw new ArgumentException("The subscription id is required and must be a GUID.", nameof(options));
        }
    }

    private static void RequireHttps(Uri? endpoint, string setting)
    {
        if (endpoint is null || !endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException($"{setting} is required and must be an https address.", "options");
        }
    }
}
