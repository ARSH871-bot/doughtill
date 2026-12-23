namespace PizzaExpress.Cloud.Guard;

/// <summary>
/// Every fixed value of the cost guardrails in one place (design section 6 and section 11).
/// Nothing here is a secret: no subscription, tenant or client IDs and no email addresses.
/// </summary>
public static class GuardSettings
{
    /// <summary>Lab resource groups are named <c>rg-pe-lab-&lt;name&gt;</c> (note the trailing dash).</summary>
    public const string LabPrefix = "rg-pe-lab-";

    public const string ProjectTagKey = "project";
    public const string ProjectTagValue = "pizza-express";

    public const string TierTagKey = "tier";
    public const string TierCore = "core";
    public const string TierGuard = "guard";
    public const string TierLab = "lab";

    /// <summary>ISO-8601 UTC instant that always ends in <c>Z</c>, for example <c>2026-12-22T05:00:00Z</c>.</summary>
    public const string ExpiresTagKey = "expires";

    public static readonly TimeSpan DefaultLabLength = TimeSpan.FromHours(2);
    public static readonly TimeSpan MaxLabLength = TimeSpan.FromHours(8);

    /// <summary>A lab started with <c>pe-lab up --manual</c> (no cost estimate, ruling R-C16) may last at most this long.</summary>
    public static readonly TimeSpan ManualLabMaxLength = TimeSpan.FromHours(2);

    /// <summary>
    /// An <c>expires</c> tag more than <see cref="MaxLabLength"/> plus this much ahead of now cannot have come from
    /// <c>lab up</c>; the group is reported as malformed (it is never deleted, but it is never silently ignored either).
    /// </summary>
    public static readonly TimeSpan ExpiryClockSkewAllowance = TimeSpan.FromMinutes(5);

    /// <summary>A lab name is <see cref="LabPrefix"/> plus 1 to this many characters from a-z, 0-9 and dash.</summary>
    public const int MaxLabNameSuffixLength = 50;

    /// <summary>Reaper A (inside Azure) runs this often.</summary>
    public static readonly TimeSpan ReaperAInterval = TimeSpan.FromMinutes(15);

    /// <summary>Reaper B (GitHub Actions) runs this often.</summary>
    public static readonly TimeSpan ReaperBInterval = TimeSpan.FromHours(1);

    /// <summary>The reapers the daily summary expects a heartbeat record from; one with no record at all is flagged.</summary>
    public static readonly IReadOnlyList<string> ExpectedReapers = new[] { ReaperAName, ReaperBName };

    /// <summary>The heartbeat name of the reaper that runs inside Azure (the Functions app).</summary>
    public const string ReaperAName = "Reaper A";

    /// <summary>The heartbeat name of the reaper that runs from GitHub Actions (<c>pe-lab reap --once</c>).</summary>
    public const string ReaperBName = "Reaper B";

    /// <summary>
    /// How long an emergency stop holds its lease at a time: longer than one resource group delete (retries plus up to 10 minutes of
    /// waiting). The stop RENEWS the lease before each delete, so a long stop keeps it, and a crashed run blocks the next emergency
    /// for no more than this. A throw when taking the lease never blocks the stop.
    /// </summary>
    public static readonly TimeSpan EmergencyLeaseDuration = TimeSpan.FromMinutes(15);

    /// <summary>The start of each emergency lease name; the level is added (<c>emergency-stop-labs-off</c>, <c>emergency-stop-core-off</c>) so one level never blocks the other.</summary>
    public const string EmergencyLeaseName = "emergency-stop";

    /// <summary>
    /// The emergency stop sends its emails with a token of its own that runs out after this long, not with the stop's token: a host that is
    /// shutting down must not cancel the one message that tells the owner what the stop did.
    /// </summary>
    public static readonly TimeSpan EmergencyAlertWindow = TimeSpan.FromSeconds(30);

    /// <summary>A reaper reads month-to-date cost itself at most this often (ruling R-C6); cost data lags, so more often only risks throttling.</summary>
    public static readonly TimeSpan CostCheckInterval = TimeSpan.FromHours(1);

    /// <summary>A reaper run starts at a fixed minute, so an hourly check can start up to this much early and still count as an hour.</summary>
    public static readonly TimeSpan CostCheckSlack = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The second notification channel (ruling R-C11): a log line that starts with this text. The guard's one log-search alert
    /// emails any line that starts with it, so an alert still arrives when the email service itself is broken.
    /// </summary>
    public const string AlertLogPrefix = "GUARD-ALERT";

    /// <summary>
    /// An alert claim is PENDING from the moment a run takes it until a channel delivered the message. A pending claim older than this is
    /// treated as free: the run that took it was killed (Flex scale-in, a crash) and the next run sends. Longer than any normal send, short
    /// enough that an emergency email is not held back for long.
    /// </summary>
    public static readonly TimeSpan AlertClaimWindow = TimeSpan.FromMinutes(10);

    /// <summary>A reaper that has not run for this long is reported as not running.</summary>
    public static readonly TimeSpan HeartbeatStaleAfter = TimeSpan.FromHours(2);

    /// <summary>The daily summary goes out at 20:00 on the wall clock of this zone (daylight saving aware).</summary>
    public const string SummaryTimeZoneId = "Pacific/Auckland";

    public const int SummaryHourLocal = 20;

    public const decimal MonthlyBudgetNzd = 10m;

    /// <summary>Budget alerts by email at these percentages of ACTUAL spend.</summary>
    public static readonly IReadOnlyList<int> ActualAlertPercents = new[] { 25, 50, 75, 90 };

    /// <summary>Budget alert at this percentage of FORECAST spend.</summary>
    public const int ForecastAlertPercent = 100;

    /// <summary>At this percentage of actual spend every lab is deleted at once (emergency labs-off).</summary>
    public const int EmergencyLabsOffPercent = 60;

    /// <summary>At this percentage of actual spend the core apps are also stopped (emergency core-off).</summary>
    public const int EmergencyCoreOffPercent = 80;

    /// <summary>Labs may spend at most this much per month in total.</summary>
    public const decimal LabAllowanceNzd = 5m;

    public const string Region = "australiaeast";
    public const string Currency = "NZD";
}
