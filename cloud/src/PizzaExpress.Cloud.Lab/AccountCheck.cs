using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.ResourceManager;
using Azure.ResourceManager.Resources;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.PeLab;

/// <summary>One block of what the signed-in identity may do on the subscription (a role contributes one block).</summary>
public sealed record EffectivePermission(IReadOnlyList<string> Actions, IReadOnlyList<string> NotActions);

/// <summary>Answers "may this sign-in do X?" from the effective permission blocks Azure reports (wildcards, case-insensitive, notActions subtract).</summary>
public static class PermissionMatcher
{
    /// <summary>True when some block grants the action (an actions pattern matches) and the same block does not take it away (no notActions pattern matches).</summary>
    public static bool Allows(IEnumerable<EffectivePermission> permissions, string action)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);

        foreach (var block in permissions)
        {
            if (block.Actions.Any(pattern => Matches(pattern, action)) && !block.NotActions.Any(pattern => Matches(pattern, action)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the answer of the <c>Microsoft.Authorization/permissions</c> list call. Throws <see cref="FormatException"/> for anything else.</summary>
    public static IReadOnlyList<EffectivePermission> ParseJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("value", out var value)
                || value.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("The permissions answer has no \"value\" list.");
            }

            return value.EnumerateArray().Select(block => new EffectivePermission(Strings(block, "actions"), Strings(block, "notActions"))).ToList();
        }
        catch (JsonException ex)
        {
            throw new FormatException("The permissions answer is not valid JSON.", ex);
        }
    }

    private static List<string> Strings(JsonElement block, string property) =>
        block.ValueKind == JsonValueKind.Object && block.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
            : new List<string>();

    /// <summary>A glob where <c>*</c> matches any run of characters (including none); everything else matches itself, ignoring letter case. No regex, so no backtracking trap.</summary>
    private static bool Matches(string pattern, string text)
    {
        int p = 0, t = 0, star = -1, mark = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length && pattern[p] != '*' && char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(text[t]))
            {
                p++;
                t++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                mark = t;
            }
            else if (star >= 0)
            {
                p = star + 1;
                t = ++mark;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }
}

public sealed record SubscriptionOffer(string QuotaId, string? SpendingLimit, string State);

/// <summary>The Azure-bound facts the account check needs; each is a <see cref="Reading{T}"/> so "could not read" is never "none".</summary>
public interface IAccountProbe
{
    /// <summary>The subscriptions this sign-in can see, as "display name (state)". Never ids.</summary>
    Task<Reading<IReadOnlyList<string>>> VisibleSubscriptionsAsync(CancellationToken cancellationToken = default);

    /// <summary>The configured subscription's offer (quota id such as <c>PayAsYouGo_2014-09-01</c>), spending limit and state.</summary>
    Task<Reading<SubscriptionOffer>> OfferAsync(CancellationToken cancellationToken = default);

    /// <summary>What the signed-in identity may do on the configured subscription (its roles, as permission blocks).</summary>
    Task<Reading<IReadOnlyList<EffectivePermission>>> PermissionsAsync(CancellationToken cancellationToken = default);
}

public sealed record AccountReport(IReadOnlyList<string> Lines, IReadOnlyList<string> Problems)
{
    /// <summary>The whole report as plain ASCII text, redacted (it may be pasted into a public issue).</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        foreach (var line in Lines)
        {
            text.AppendLine(line);
        }

        text.AppendLine();
        if (Problems.Count == 0)
        {
            text.AppendLine("No problems found.");
        }
        else
        {
            text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"PROBLEMS ({Problems.Count}):"));
            foreach (var problem in Problems)
            {
                text.AppendLine("  * " + problem);
            }
        }

        return LogRedaction.Redact(text.ToString().TrimEnd());
    }
}

/// <summary>
/// <c>pe-lab check-account</c>: a read-only look at the account before anything is built on it (design section 6, rulings R-C7):
/// the subscriptions, the offer and spending limit, whether cost data can be read in NZD, what this sign-in is allowed to do, and
/// whether any paid Defender plan is on. It changes nothing.
/// </summary>
public static class AccountCheck
{
    private const string DeleteGroups = "Microsoft.Resources/subscriptions/resourceGroups/delete";
    private const string WriteGroups = "Microsoft.Resources/subscriptions/resourceGroups/write";
    private const string ReadCosts = "Microsoft.CostManagement/query/read";

    public static async Task<AccountReport> RunAsync(
        IAccountProbe probe, ICostQuery costs, IDefenderPlans defender, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(costs);
        ArgumentNullException.ThrowIfNull(defender);

        var lines = new List<string> { "Pizza Express Cloud - account check (read-only; nothing was changed)", string.Empty };
        var problems = new List<string>();

        // ---- subscriptions
        var subscriptions = await ReadAsync(() => probe.VisibleSubscriptionsAsync(cancellationToken), "Listing the subscriptions");
        lines.Add("Subscriptions this sign-in can see");
        if (subscriptions.TryGet(out var names))
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"  {names.Count} found"));
            lines.AddRange(names.Select(n => "  - " + n));
            if (names.Count == 0)
            {
                problems.Add("This sign-in sees no subscriptions at all.");
            }
        }
        else
        {
            lines.Add("  UNAVAILABLE - " + subscriptions.UnavailableReason);
            problems.Add("The subscriptions could not be listed: " + subscriptions.UnavailableReason);
        }

        // ---- offer and spending limit
        lines.Add(string.Empty);
        lines.Add("The project's subscription");
        var offer = await ReadAsync(() => probe.OfferAsync(cancellationToken), "Reading the offer");
        if (offer.TryGet(out var o))
        {
            lines.Add("  Offer: " + FriendlyOffer(o.QuotaId) + " (" + o.QuotaId + ")");
            lines.Add("  State: " + o.State);
            lines.Add("  Spending limit: " + (o.SpendingLimit ?? "not reported"));
            if (!string.Equals(o.State, "Enabled", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add("The subscription is not Enabled (it is " + o.State + ").");
            }

            var freeCredit = o.QuotaId.Contains("FreeTrial", StringComparison.OrdinalIgnoreCase)
                || o.QuotaId.Contains("Student", StringComparison.OrdinalIgnoreCase);
            if (freeCredit && !string.Equals(o.SpendingLimit, "On", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add("The spending limit is " + (o.SpendingLimit ?? "not reported") + " on a free-credit subscription; keep it On.");
            }
        }
        else
        {
            lines.Add("  UNAVAILABLE - " + offer.UnavailableReason);
            problems.Add("The offer and spending limit could not be read: " + offer.UnavailableReason);
        }

        // ---- cost data and currency
        lines.Add(string.Empty);
        lines.Add("Cost data");
        var cost = await ReadAsync(() => costs.MonthToDateNzdAsync(cancellationToken), "Reading the month's cost");
        if (cost.TryGet(out var spent))
        {
            lines.Add("  Cost Management: readable (month to date NZ$" + spent.ToString("0.00", CultureInfo.InvariantCulture) + ")");
            lines.Add("  Billing currency: NZD");
        }
        else
        {
            lines.Add("  Cost Management: UNAVAILABLE - " + cost.UnavailableReason);
            lines.Add("  Billing currency: not confirmed (it needs cost data)");
            lines.Add("  A new subscription can take up to 48 hours before cost data and budgets work.");
            problems.Add("Cost data is not available (" + cost.UnavailableReason + "). Budgets and the emergency stop need it; a new subscription can take up to 48 hours.");
        }

        // ---- what this sign-in may do
        lines.Add(string.Empty);
        lines.Add("What this sign-in may do on the subscription (from its roles)");
        var permissions = await ReadAsync(() => probe.PermissionsAsync(cancellationToken), "Reading the permissions");
        if (permissions.TryGet(out var blocks))
        {
            var canDelete = PermissionMatcher.Allows(blocks, DeleteGroups);
            var canCreate = PermissionMatcher.Allows(blocks, WriteGroups);
            var canReadCosts = PermissionMatcher.Allows(blocks, ReadCosts);
            lines.Add("  Can create resource groups: " + YesNo(canCreate));
            lines.Add("  Can delete resource groups: " + YesNo(canDelete));
            lines.Add("  Can read cost data: " + YesNo(canReadCosts));
            if (!canDelete)
            {
                problems.Add("This sign-in cannot delete resource groups, so it cannot run the reaper or `pe-lab down`.");
            }

            if (!canCreate)
            {
                problems.Add("This sign-in cannot create resource groups, so it cannot run `pe-lab up`.");
            }

            if (!canReadCosts)
            {
                problems.Add("This sign-in cannot read cost data (it needs the Cost Management Reader role).");
            }
        }
        else
        {
            lines.Add("  UNAVAILABLE - " + permissions.UnavailableReason);
            problems.Add("The permissions could not be read: " + permissions.UnavailableReason);
        }

        // ---- Defender
        lines.Add(string.Empty);
        lines.Add("Microsoft Defender for Cloud");
        var plans = await ReadAsync(() => defender.PaidPlansOnAsync(cancellationToken), "Checking Defender for Cloud");
        if (plans.TryGet(out var paid))
        {
            if (paid.Count == 0)
            {
                lines.Add("  no paid plans on");
            }
            else
            {
                lines.Add("  PAID plans on: " + string.Join(", ", paid));
                problems.Add("Paid Defender for Cloud plans are on: " + string.Join(", ", paid) + ". They cost money; turn them off.");
            }
        }
        else
        {
            lines.Add("  NOT CHECKED - " + plans.UnavailableReason);
            problems.Add("Defender for Cloud could not be checked: " + plans.UnavailableReason);
        }

        return new AccountReport(lines, problems);
    }

    private static string YesNo(bool value) => value ? "yes" : "NO";

    private static string FriendlyOffer(string quotaId) =>
        quotaId.Contains("FreeTrial", StringComparison.OrdinalIgnoreCase) ? "Free trial"
        : quotaId.Contains("PayAsYouGo", StringComparison.OrdinalIgnoreCase) ? "Pay-As-You-Go"
        : quotaId.Contains("Student", StringComparison.OrdinalIgnoreCase) ? "Azure for Students (cost analysis may not work on this offer)"
        : quotaId;

    private static async Task<Reading<T>> ReadAsync<T>(Func<Task<Reading<T>>> read, string what)
    {
        try
        {
            return await read();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Reading<T>.Unavailable($"{what} failed: {LogRedaction.Describe(ex)}");
        }
    }
}

/// <summary>
/// The Azure calls under <see cref="AccountCheck"/>: subscription list, offer and spending limit, and the identity's effective permissions
/// (the <c>Microsoft.Authorization/permissions</c> list, which needs no extra package). Not unit-tested (it needs Azure); the parsing
/// and the permission matching are.
/// </summary>
public sealed class ArmAccountProbe : IAccountProbe
{
    private static readonly string[] ArmScope = { "https://management.azure.com/.default" };

    private readonly ArmClient _client;
    private readonly string _subscriptionId;
    private readonly TokenCredential _credential;
    private readonly HttpClient _http;

    public ArmAccountProbe(ArmClient client, string subscriptionId, TokenCredential credential, HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionId);
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(http);
        _client = client;
        _subscriptionId = subscriptionId;
        _credential = credential;
        _http = http;
    }

    public async Task<Reading<IReadOnlyList<string>>> VisibleSubscriptionsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var found = new List<string>();
            await foreach (var subscription in _client.GetSubscriptions().GetAllAsync(cancellationToken))
            {
                found.Add($"{subscription.Data.DisplayName} ({subscription.Data.State})");
            }

            return Reading<IReadOnlyList<string>>.Of(found);
        }
        catch (RequestFailedException ex)
        {
            return Reading<IReadOnlyList<string>>.Unavailable($"The subscriptions could not be listed (HTTP {ex.Status}): {ex.Message}");
        }
    }

    public async Task<Reading<SubscriptionOffer>> OfferAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var subscription = _client.GetSubscriptionResource(SubscriptionResource.CreateResourceIdentifier(_subscriptionId));
            var data = (await subscription.GetAsync(cancellationToken)).Value.Data;
            return Reading<SubscriptionOffer>.Of(
                new SubscriptionOffer(
                    data.SubscriptionPolicies?.QuotaId ?? "unknown",
                    data.SubscriptionPolicies?.SpendingLimit?.ToString(),
                    data.State?.ToString() ?? "unknown"));
        }
        catch (RequestFailedException ex)
        {
            return Reading<SubscriptionOffer>.Unavailable($"The subscription could not be read (HTTP {ex.Status}): {ex.Message}");
        }
    }

    public async Task<Reading<IReadOnlyList<EffectivePermission>>> PermissionsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var token = await _credential.GetTokenAsync(new TokenRequestContext(ArmScope), cancellationToken);
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                new Uri($"https://management.azure.com/subscriptions/{_subscriptionId}/providers/Microsoft.Authorization/permissions?api-version=2022-04-01"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Reading<IReadOnlyList<EffectivePermission>>.Unavailable(
                    string.Create(CultureInfo.InvariantCulture, $"The permissions could not be read (HTTP {(int)response.StatusCode})."));
            }

            return Reading<IReadOnlyList<EffectivePermission>>.Of(PermissionMatcher.ParseJson(await response.Content.ReadAsStringAsync(cancellationToken)));
        }
        catch (Exception ex) when (ex is RequestFailedException or HttpRequestException or FormatException or AuthenticationFailedException)
        {
            return Reading<IReadOnlyList<EffectivePermission>>.Unavailable("The permissions could not be read: " + LogRedaction.Describe(ex));
        }
    }
}
