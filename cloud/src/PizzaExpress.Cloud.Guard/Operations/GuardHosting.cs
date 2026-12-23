using Azure.Core;
using PizzaExpress.Cloud.Guard.Adapters;

namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>
/// The names of the settings both hosts (the Functions app and <c>pe-lab</c>) read, and the one place that checks them. They are
/// app settings in Azure, environment variables in GitHub Actions and in <c>local.settings.json</c> (git-ignored) on a laptop.
/// A bad value fails at start-up naming the SETTING, never echoing its value.
/// </summary>
public static class GuardEnvironment
{
    public const string SubscriptionId = "GUARD_SUBSCRIPTION_ID";
    public const string StateTableEndpoint = "GUARD_STATE_TABLE_ENDPOINT";
    public const string StateTableName = "GUARD_STATE_TABLE_NAME";
    public const string CommunicationEndpoint = "GUARD_COMMUNICATION_ENDPOINT";
    public const string MailSender = "GUARD_MAIL_SENDER";
    public const string MailRecipient = "GUARD_MAIL_RECIPIENT";

    /// <summary>
    /// Reads and checks the settings. The subscription id (a GUID) and the table endpoint (https) are required. The mail settings are
    /// all-or-nothing: with none the guard still works (alerts use the log channel), with some it refuses to start.
    /// </summary>
    public static AzureGuardOptions Read(Func<string, string?> get)
    {
        ArgumentNullException.ThrowIfNull(get);

        var subscription = ReadSubscriptionId(get);
        var table = Endpoint(get, StateTableEndpoint) ?? throw new ArgumentException($"{StateTableEndpoint} is required and must be an https address.");

        var mailEndpointText = Value(get, CommunicationEndpoint);
        var sender = Value(get, MailSender);
        var recipient = Value(get, MailRecipient);
        Uri? mailEndpoint = null;
        if (mailEndpointText is not null || sender is not null || recipient is not null)
        {
            var missing = new List<string>();
            mailEndpoint = Endpoint(get, CommunicationEndpoint);
            if (mailEndpoint is null)
            {
                missing.Add(CommunicationEndpoint + " (an https address)");
            }

            if (sender is null)
            {
                missing.Add(MailSender);
            }

            if (recipient is null)
            {
                missing.Add(MailRecipient);
            }

            if (missing.Count > 0)
            {
                throw new ArgumentException("Email is only partly set up; these are missing or invalid: " + string.Join(", ", missing) + ".");
            }
        }

        return new AzureGuardOptions
        {
            SubscriptionId = subscription,
            StateTableEndpoint = table,
            StateTableName = Value(get, StateTableName) ?? "guardstate",
            CommunicationEndpoint = mailEndpoint,
            MailSenderAddress = sender,
            MailRecipientAddress = recipient,
        };
    }

    /// <summary>Just the subscription id (a GUID): all that <c>pe-lab up</c>, <c>down</c>, <c>status</c> and <c>check-account</c> need. Fails naming the setting, never echoing its value.</summary>
    public static string ReadSubscriptionId(Func<string, string?> get)
    {
        ArgumentNullException.ThrowIfNull(get);

        var subscription = Value(get, SubscriptionId);
        return subscription is not null && Guid.TryParse(subscription, out _)
            ? subscription
            : throw new ArgumentException($"{SubscriptionId} is required and must be a GUID.");
    }

    /// <summary>True when email is configured (any of its settings is set; <see cref="Read"/> has already refused a partial set).</summary>
    public static bool HasEmail(AzureGuardOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.CommunicationEndpoint is not null
            || !string.IsNullOrWhiteSpace(options.MailSenderAddress)
            || !string.IsNullOrWhiteSpace(options.MailRecipientAddress);
    }

    private static string? Value(Func<string, string?> get, string name)
    {
        var value = get(name);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static Uri? Endpoint(Func<string, string?> get, string name)
    {
        var text = Value(get, name);
        return text is not null && Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
    }
}

/// <summary>Checks the host makes once when it starts; a failure stops the host with a clear message.</summary>
public static class GuardStartup
{
    /// <summary>
    /// The 8 pm summary and the once-a-day alert rule use the <see cref="GuardSettings.SummaryTimeZoneId"/> zone. A machine without it
    /// (a container with no time zone data) would fail on the first summary, or worse send it at the wrong hour, so the host refuses to start.
    /// The zone must also behave like New Zealand: +13 in January (daylight saving), +12 in July.
    /// </summary>
    public static void VerifyTimeZone(Func<string, TimeZoneInfo>? resolve = null)
    {
        TimeZoneInfo zone;
        try
        {
            zone = (resolve ?? TimeZoneInfo.FindSystemTimeZoneById)(GuardSettings.SummaryTimeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new InvalidOperationException(
                $"The time zone '{GuardSettings.SummaryTimeZoneId}' cannot be found on this machine, so the 8 pm summary cannot be timed. "
                + "Install the time zone data (tzdata) for this host.",
                ex);
        }

        var summer = zone.GetUtcOffset(new DateTimeOffset(2027, 1, 15, 12, 0, 0, TimeSpan.Zero));
        var winter = zone.GetUtcOffset(new DateTimeOffset(2027, 7, 15, 12, 0, 0, TimeSpan.Zero));
        if (summer != TimeSpan.FromHours(13) || winter != TimeSpan.FromHours(12))
        {
            throw new InvalidOperationException(
                $"The time zone '{GuardSettings.SummaryTimeZoneId}' on this machine does not follow New Zealand time "
                + "(expected UTC+13 in January and UTC+12 in July), so the 8 pm summary would go out at the wrong hour.");
        }
    }
}

/// <summary>
/// Phase 0 has no core apps yet, so core-off has nothing to stop. It says so (the owner reads that in the emergency email) rather
/// than pretending; the phase that creates the first core app replaces this with a real stopper.
/// </summary>
public sealed class NoCoreApps : ICoreApps
{
    public Task<CoreAppsResult> StopAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new CoreAppsResult(Array.Empty<string>(), Array.Empty<string>(), "No core apps exist yet (phase 0), so there was nothing to stop."));
}

public enum NotifyMode
{
    /// <summary>Azure Functions: email first, the GUARD-ALERT log line only if the email fails.</summary>
    Functions,

    /// <summary>GitHub Actions: the email AND the GUARD-ALERT log line (the run log), and the command exits non-zero on an alert.</summary>
    GitHub,
}

/// <summary>
/// The real guard, built from the settings: every adapter, the notifier chain and the runners. Building it never calls Azure.
/// The Functions app and <c>pe-lab</c> both start here, so they cannot drift apart.
/// </summary>
public sealed class GuardRuntime
{
    private readonly IResourceGroups _groups;
    private readonly ICostQuery _costs;
    private readonly IDefenderPlans _defender;
    private readonly IAlertRuleCounter _alertRules;
    private readonly IHeartbeats _heartbeats;
    private readonly ISummaryLog _summaryLog;
    private readonly INotifier _notifier;
    private readonly AlertCenter _alerts;
    private readonly ICostCheckSchedule _schedule;
    private readonly TimeProvider _time;
    private readonly IGuardLog _log;

    private GuardRuntime(
        IResourceGroups groups, ICostQuery costs, IDefenderPlans defender, IAlertRuleCounter alertRules, IHeartbeats heartbeats,
        ISummaryLog summaryLog, INotifier notifier, AlertCenter alerts, EmergencyStopper emergency, ICostCheckSchedule schedule, IPriceList prices,
        ILabNotes labNotes, TimeProvider time, IGuardLog log)
    {
        LabNotes = labNotes;
        _groups = groups;
        _costs = costs;
        _defender = defender;
        _alertRules = alertRules;
        _heartbeats = heartbeats;
        _summaryLog = summaryLog;
        _notifier = notifier;
        _alerts = alerts;
        Emergency = emergency;
        _schedule = schedule;
        Prices = prices;
        _time = time;
        _log = log;
    }

    public EmergencyStopper Emergency { get; }

    public IResourceGroups Groups => _groups;

    public ICostQuery Costs => _costs;

    public IDefenderPlans Defender => _defender;

    public IPriceList Prices { get; }

    /// <summary>Notes about labs (started with <c>--manual</c>, so unestimated); the daily summary shows them.</summary>
    public ILabNotes LabNotes { get; }

    public INotifier Notifier => _notifier;

    /// <param name="alertLine">Where the GUARD-ALERT log line goes (the Functions logger, or the console).</param>
    public static GuardRuntime Create(
        AzureGuardOptions options, TokenCredential credential, HttpClient http, IGuardLog log, Action<string> alertLine, NotifyMode mode,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(alertLine);
        var clock = time ?? TimeProvider.System;

        var groups = AzureGuardFactory.ResourceGroups(options, credential);
        var costs = AzureGuardFactory.Costs(options, credential, groups);
        var defender = AzureGuardFactory.Defender(options, credential);
        var rules = AzureGuardFactory.AlertRules(options, credential);
        var prices = AzureGuardFactory.Prices(http);
        var table = AzureGuardFactory.StateTable(options, credential);

        INotifier logChannel = new LogAlertNotifier(alertLine);
        INotifier notifier = logChannel;
        if (GuardEnvironment.HasEmail(options))
        {
            var email = AzureGuardFactory.EmailNotifier(options, credential);
            notifier = mode == NotifyMode.GitHub ? new BroadcastNotifier(email, logChannel) : new FallbackNotifier(email, logChannel);
        }
        else
        {
            log.Warning(
                "No email settings are configured: alerts and the daily summary go to the GUARD-ALERT log channel only. "
                + $"Set {GuardEnvironment.CommunicationEndpoint}, {GuardEnvironment.MailSender} and {GuardEnvironment.MailRecipient} to enable email.");
        }

        var alerts = new AlertCenter(notifier, new AlertGate(table, clock), log);
        var emergency = new EmergencyStopper(groups, new NoCoreApps(), new Leases(table, clock), new EmergencyRequests(table), alerts, clock, log);
        return new GuardRuntime(
            groups, costs, defender, rules, new Heartbeats(table), new SummaryLog(table), notifier, alerts, emergency, new CostCheckSchedule(table),
            prices, new LabNotes(table), clock, log);
    }

    public ReaperRunner NewReaper(string reaperName) =>
        new(
            reaperName, _groups, _heartbeats, _alerts, Emergency, new CostWatch(_costs, _schedule, Emergency, _alerts, _time, _log, reaperName),
            _time, _log);

    public DailySummaryRunner NewSummary() =>
        new(_groups, _costs, _defender, _alertRules, _heartbeats, _summaryLog, _notifier, _time, _log, LabNotes);
}
