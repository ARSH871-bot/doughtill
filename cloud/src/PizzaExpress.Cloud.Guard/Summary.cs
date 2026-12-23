using System.Globalization;
using System.Text;

namespace PizzaExpress.Cloud.Guard;

/// <summary>A lab that is running right now.</summary>
public sealed record RunningLab(string Name, DateTimeOffset ExpiresUtc, decimal? CostSoFarNzd)
{
    /// <summary>True for a lab started with <c>pe-lab up --manual</c>: its cost was never estimated (ruling R-C16), so the summary says so.</summary>
    public bool Unestimated { get; init; }
}

/// <summary>When a reaper last ran; <c>null</c> means it has never reported in.</summary>
public sealed record ReaperHeartbeat(string Name, DateTimeOffset? LastRunUtc);

/// <summary>A resource group that is not part of this project, with what it costs this month.</summary>
public sealed record ForeignGroup(string Name, decimal CostNzd);

/// <summary>One line of "what cost the most this month": a service and meter (or a resource) with its month-to-date cost.</summary>
public sealed record CostItem(string Name, decimal CostNzd);

/// <summary>Everything the daily summary reports. All times are UTC instants; the text shows New Zealand time.</summary>
public sealed record SummaryInput(
    DateTimeOffset NowUtc,
    IReadOnlyList<RunningLab> RunningLabs,
    decimal MonthToDateNzd,
    decimal ForecastNzd,
    IReadOnlyList<ReaperHeartbeat> Heartbeats,
    IReadOnlyList<string> PaidDefenderPlans,
    int AlertRuleCount,
    IReadOnlyList<(string Name, string Reason)> MalformedGroups,
    IReadOnlyList<ForeignGroup> ForeignGroups,
    DateOnly? LastSentNzDate = null)
{
    /// <summary>Why the cost figures are not known (cost data lags or is missing). When set, <see cref="MonthToDateNzd"/> and <see cref="ForecastNzd"/> are ignored: the summary says "unavailable", never 0.</summary>
    public string? CostUnavailableReason { get; init; }

    /// <summary>Why the Defender for Cloud check could not be made; when set the summary says "not checked", never "no paid plans".</summary>
    public string? DefenderUnavailableReason { get; init; }

    /// <summary>Why the alert rules could not be counted; when set the summary says "not counted", never a number.</summary>
    public string? AlertRulesUnavailableReason { get; init; }

    /// <summary>The month's biggest cost items, largest first, so an unexpected meter shows within a day (ruling R-C10). <c>null</c> = not read, no section.</summary>
    public IReadOnlyList<CostItem>? TopCostItems { get; init; }

    /// <summary>Why the biggest-cost list could not be read (never shown as an empty list).</summary>
    public string? TopCostItemsUnavailableReason { get; init; }

    /// <summary>Why the cost of other resource groups could not be read (never shown as "no other groups").</summary>
    public string? ForeignGroupsUnavailableReason { get; init; }

    /// <summary>Why the running labs are not known (the resource group list could not be read); never shown as "No labs are running".</summary>
    public string? RunningLabsUnknownReason { get; init; }

    /// <summary>Why the reaper heartbeats could not be read (never shown as "no heartbeat record").</summary>
    public string? HeartbeatsUnavailableReason { get; init; }

    /// <summary>Other data gaps the owner should know about (a list that could not be read); each becomes an ATTENTION line.</summary>
    public IReadOnlyList<string>? Notes { get; init; }
}

/// <summary>The 8 pm New Zealand daily summary: when it is due and what it says.</summary>
public static class Summary
{
    private static TimeZoneInfo NzZone => TimeZoneInfo.FindSystemTimeZoneById(GuardSettings.SummaryTimeZoneId);

    /// <summary>
    /// True when the summary should be sent now: it is 20:00 or later on the New Zealand wall clock AND no summary has
    /// been recorded as sent for that New Zealand date. A last-sent date AFTER today never suppresses the summary (a
    /// clock step back or a damaged record must not silence the daily safety email); <see cref="Build"/> reports it.
    /// Daylight saving is handled by the time zone rules.
    /// </summary>
    public static bool IsDue(DateTimeOffset nowUtc, DateOnly? lastSentNzDate)
    {
        var local = TimeZoneInfo.ConvertTime(nowUtc, NzZone);
        if (local.Hour < GuardSettings.SummaryHourLocal)
        {
            return false;
        }

        return lastSentNzDate != DateOnly.FromDateTime(local.DateTime);
    }

    /// <summary>
    /// True during the first 15 minutes of the summary hour (20:00 to 20:14 New Zealand time). Used only when the last-sent record
    /// cannot be read: the summary then goes out in this one window (once, by the first timer run in it) instead of on every run.
    /// </summary>
    public static bool IsInFirstWindow(DateTimeOffset nowUtc)
    {
        var local = TimeZoneInfo.ConvertTime(nowUtc, NzZone);
        return local.Hour == GuardSettings.SummaryHourLocal && local.Minute < 15;
    }

    /// <summary>True when the recorded last-sent date is later than today's New Zealand date (an anomaly worth reporting).</summary>
    public static bool IsFutureDated(DateTimeOffset nowUtc, DateOnly? lastSentNzDate) =>
        lastSentNzDate is { } last && last > NzDateOf(nowUtc);

    /// <summary>The New Zealand calendar date of an instant (what to record after sending the summary).</summary>
    public static DateOnly NzDateOf(DateTimeOffset nowUtc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, NzZone).DateTime);

    /// <summary>Builds the plain-text (ASCII) summary email body.</summary>
    public static string Build(SummaryInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var zone = NzZone;
        var now = input.NowUtc;
        var attention = new List<string>();
        var sb = new StringBuilder();

        sb.AppendLine("Pizza Express Cloud - daily summary");
        sb.AppendLine(FormatNz(now, zone, "dddd d MMMM yyyy, HH:mm") + " " + ZoneName(now, zone));
        sb.AppendLine();

        // ---- running labs
        var labsUnknown = !string.IsNullOrWhiteSpace(input.RunningLabsUnknownReason);
        if (labsUnknown)
        {
            // Never "No labs are running" for a list that could not be read.
            var reason = Adapters.LogRedaction.Redact(input.RunningLabsUnknownReason);
            sb.AppendLine("Running labs: UNKNOWN - " + reason);
            attention.Add("Which labs are running is not known (" + reason + "); a lab could be costing money.");
        }
        else
        {
            sb.AppendLine(Inv($"Running labs: {input.RunningLabs.Count}"));
            if (input.RunningLabs.Count == 0)
            {
                sb.AppendLine("  No labs are running.");
            }
        }

        foreach (var lab in input.RunningLabs)
        {
            var remaining = lab.ExpiresUtc - now;
            var when = remaining > TimeSpan.Zero
                ? "in " + Span(remaining)
                : "overdue by " + Span(-remaining) + " - a reaper should delete it";
            var cost = (lab.CostSoFarNzd is { } c ? ", cost so far " + CostGate.Nzd(c) : ", cost so far unknown")
                + (lab.Unestimated ? ", UNESTIMATED (started with --manual)" : string.Empty);
            sb.AppendLine(Inv($"  - {lab.Name} expires {FormatNz(lab.ExpiresUtc, zone, "yyyy-MM-dd HH:mm")} {ZoneName(lab.ExpiresUtc, zone)} ({when}){cost}"));
            if (remaining <= TimeSpan.Zero)
            {
                attention.Add(Inv($"Lab {lab.Name} is past its expiry and still running."));
            }
        }

        sb.AppendLine();

        // ---- spend
        sb.AppendLine("Spend this month");
        if (!string.IsNullOrWhiteSpace(input.CostUnavailableReason))
        {
            // Never print 0 for a figure that is not known: an outage must not look like "nothing spent".
            var reason = Adapters.LogRedaction.Redact(input.CostUnavailableReason);
            sb.AppendLine("  Month to date: UNAVAILABLE - " + reason);
            sb.AppendLine("  Forecast for the month: UNAVAILABLE");
            attention.Add("Cost data is unavailable (" + reason + "), so spend is not known. Time-based reaping still protects; the budget alerts may be late.");
        }
        else
        {
            var percent = GuardSettings.MonthlyBudgetNzd == 0
                ? 0
                : (int)Math.Round(input.MonthToDateNzd / GuardSettings.MonthlyBudgetNzd * 100m, MidpointRounding.AwayFromZero);
            sb.AppendLine(Inv($"  Month to date: {CostGate.Nzd(input.MonthToDateNzd)} of {CostGate.Nzd(GuardSettings.MonthlyBudgetNzd)} ({percent}%)"));
            sb.AppendLine(Inv($"  Forecast for the month: {CostGate.Nzd(input.ForecastNzd)}"));
            if (input.ForecastNzd > GuardSettings.MonthlyBudgetNzd)
            {
                attention.Add(Inv($"The forecast {CostGate.Nzd(input.ForecastNzd)} is over the {CostGate.Nzd(GuardSettings.MonthlyBudgetNzd)} monthly budget."));
            }
        }

        if (!string.IsNullOrWhiteSpace(input.TopCostItemsUnavailableReason))
        {
            var reason = Adapters.LogRedaction.Redact(input.TopCostItemsUnavailableReason);
            sb.AppendLine();
            sb.AppendLine("Biggest costs this month: UNAVAILABLE - " + reason);
            attention.Add("The biggest costs this month could not be listed (" + reason + "); an unexpected meter would not be seen today.");
        }
        else if (input.TopCostItems is { } top)
        {
            sb.AppendLine();
            sb.AppendLine("Biggest costs this month");
            if (top.Count == 0)
            {
                sb.AppendLine("  (nothing billed yet)");
            }

            foreach (var item in top)
            {
                sb.AppendLine(Inv($"  - {Adapters.LogRedaction.Redact(item.Name)}: {CostGate.Nzd(item.CostNzd)}"));
            }
        }

        sb.AppendLine();

        // ---- the safety net itself
        sb.AppendLine("Safety net");
        // Every expected reaper is listed, so one with no record at all cannot hide behind an empty or short list.
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var beats = new List<(string Name, ReaperHeartbeat? Beat)>();
        foreach (var expected in GuardSettings.ExpectedReapers)
        {
            listed.Add(expected);
            beats.Add((expected, LatestBeat(input.Heartbeats, expected)));
        }

        foreach (var beat in input.Heartbeats)
        {
            if (listed.Add(beat.Name))
            {
                beats.Add((beat.Name, LatestBeat(input.Heartbeats, beat.Name)));
            }
        }

        if (!string.IsNullOrWhiteSpace(input.HeartbeatsUnavailableReason))
        {
            var reason = Adapters.LogRedaction.Redact(input.HeartbeatsUnavailableReason);
            sb.AppendLine("  Reaper heartbeats: NOT CHECKED - " + reason);
            attention.Add("The reaper heartbeats could not be read (" + reason + "); a stopped reaper would not be seen today.");
            beats.Clear();
        }

        foreach (var (name, beat) in beats)
        {
            if (beat is null)
            {
                sb.AppendLine(Inv($"  {name}: NO HEARTBEAT RECORD"));
                attention.Add(Inv($"{name} has no heartbeat record at all (never set up, or the record could not be read)."));
            }
            else if (beat.LastRunUtc is not { } last)
            {
                sb.AppendLine(Inv($"  {name}: NEVER RUN"));
                attention.Add(Inv($"{name} has never reported in."));
            }
            else
            {
                var age = now - last;
                if (age >= GuardSettings.HeartbeatStaleAfter)
                {
                    sb.AppendLine(Inv($"  {name}: STALE - last ran {Span(age)} ago (limit {Span(GuardSettings.HeartbeatStaleAfter)})"));
                    attention.Add(Inv($"{name} has not run for {Span(age)}."));
                }
                else
                {
                    sb.AppendLine(Inv($"  {name}: last ran {Span(age < TimeSpan.Zero ? TimeSpan.Zero : age)} ago"));
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(input.DefenderUnavailableReason))
        {
            var reason = Adapters.LogRedaction.Redact(input.DefenderUnavailableReason);
            sb.AppendLine("  Defender for Cloud: NOT CHECKED - " + reason);
            attention.Add("Defender for Cloud could not be checked (" + reason + "); a paid plan would not be seen.");
        }
        else if (input.PaidDefenderPlans.Count == 0)
        {
            sb.AppendLine("  Defender for Cloud: no paid plans on");
        }
        else
        {
            sb.AppendLine("  Defender for Cloud: PAID plans on: " + string.Join(", ", input.PaidDefenderPlans));
            attention.Add("Paid Defender for Cloud plans are on: " + string.Join(", ", input.PaidDefenderPlans) + ".");
        }

        if (!string.IsNullOrWhiteSpace(input.AlertRulesUnavailableReason))
        {
            sb.AppendLine("  Alert rules: NOT COUNTED - " + Adapters.LogRedaction.Redact(input.AlertRulesUnavailableReason));
        }
        else
        {
            sb.AppendLine(Inv($"  Alert rules: {input.AlertRuleCount}"));
        }

        if (IsFutureDated(now, input.LastSentNzDate))
        {
            attention.Add(
                Inv($"The recorded last-sent date {input.LastSentNzDate:yyyy-MM-dd} is in the future (clock change or damaged record); ")
                + "it was ignored and this summary was sent anyway.");
        }

        sb.AppendLine();

        // ---- look-alikes and other projects
        if (input.MalformedGroups.Count > 0)
        {
            sb.AppendLine("Resource groups that look like labs but fail a check (never deleted)");
            foreach (var (name, reason) in input.MalformedGroups)
            {
                sb.AppendLine(Inv($"  - {name}: {reason}"));
            }

            sb.AppendLine();
            attention.Add(Inv($"{input.MalformedGroups.Count} resource group(s) look like labs but fail a check; look at them by hand."));
        }

        if (!string.IsNullOrWhiteSpace(input.ForeignGroupsUnavailableReason))
        {
            var reason = Adapters.LogRedaction.Redact(input.ForeignGroupsUnavailableReason);
            sb.AppendLine("Other resource groups: NOT CHECKED - " + reason);
            attention.Add("Other resource groups in the subscription could not be checked (" + reason + "); a cost outside this project would not be seen today.");
        }
        else if (input.ForeignGroups.Count > 0)
        {
            sb.AppendLine("Other resource groups in this subscription (not this project, only reported)");
            foreach (var group in input.ForeignGroups)
            {
                sb.AppendLine(Inv($"  - {group.Name}: {CostGate.Nzd(group.CostNzd)} this month"));
            }

            var costing = input.ForeignGroups.Count(g => g.CostNzd > 0);
            if (costing > 0)
            {
                attention.Add(Inv($"{costing} resource group(s) outside this project are costing money."));
            }
        }

        foreach (var note in input.Notes ?? Array.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(note))
            {
                attention.Add(Adapters.LogRedaction.Redact(note));
            }
        }

        if (attention.Count == 0)
        {
            return sb.ToString().TrimEnd() + Environment.NewLine;
        }

        var head = new StringBuilder();
        head.AppendLine("ATTENTION");
        foreach (var line in attention)
        {
            head.AppendLine("  * " + line);
        }

        head.AppendLine();
        return Insert(sb, head);
    }

    // The title and date stay on top; the ATTENTION block follows them so the email opens with what matters.
    private static string Insert(StringBuilder body, StringBuilder attention)
    {
        var text = body.ToString();
        var firstBlank = text.IndexOf(Environment.NewLine + Environment.NewLine, StringComparison.Ordinal);
        var cut = firstBlank < 0 ? 0 : firstBlank + (2 * Environment.NewLine.Length);
        return (text[..cut] + attention + text[cut..]).TrimEnd() + Environment.NewLine;
    }

    private static string FormatNz(DateTimeOffset instant, TimeZoneInfo zone, string format) =>
        TimeZoneInfo.ConvertTime(instant, zone).ToString(format, CultureInfo.InvariantCulture);

    private static string ZoneName(DateTimeOffset instant, TimeZoneInfo zone) =>
        zone.IsDaylightSavingTime(TimeZoneInfo.ConvertTime(instant, zone)) ? "NZDT" : "NZST";

    /// <summary>Formats with the invariant culture, so the text is the same on every machine (plain ASCII digits and dates).</summary>
    private static string Inv(FormattableString text) => FormattableString.Invariant(text);

    private static ReaperHeartbeat? LatestBeat(IReadOnlyList<ReaperHeartbeat> beats, string name)
    {
        ReaperHeartbeat? best = null;
        foreach (var beat in beats)
        {
            if (string.Equals(beat.Name, name, StringComparison.OrdinalIgnoreCase)
                && (best is null || (beat.LastRunUtc ?? DateTimeOffset.MinValue) > (best.LastRunUtc ?? DateTimeOffset.MinValue)))
            {
                best = beat;
            }
        }

        return best;
    }

    /// <summary>A short, plain description of a length of time: "45 min", "2 h", "1 h 30 min" (rounded to the minute).</summary>
    public static string Span(TimeSpan span)
    {
        var totalMinutes = (int)Math.Round(span.TotalMinutes, MidpointRounding.AwayFromZero);
        if (totalMinutes < 60)
        {
            return Inv($"{totalMinutes} min");
        }

        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        return minutes == 0 ? Inv($"{hours} h") : Inv($"{hours} h {minutes} min");
    }
}
