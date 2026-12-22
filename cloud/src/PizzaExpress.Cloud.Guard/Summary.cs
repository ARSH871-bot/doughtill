using System.Globalization;
using System.Text;

namespace PizzaExpress.Cloud.Guard;

/// <summary>A lab that is running right now.</summary>
public sealed record RunningLab(string Name, DateTimeOffset ExpiresUtc, decimal? CostSoFarNzd);

/// <summary>When a reaper last ran; <c>null</c> means it has never reported in.</summary>
public sealed record ReaperHeartbeat(string Name, DateTimeOffset? LastRunUtc);

/// <summary>A resource group that is not part of this project, with what it costs this month.</summary>
public sealed record ForeignGroup(string Name, decimal CostNzd);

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
    IReadOnlyList<ForeignGroup> ForeignGroups);

/// <summary>The 8 pm New Zealand daily summary: when it is due and what it says.</summary>
public static class Summary
{
    private static TimeZoneInfo NzZone => TimeZoneInfo.FindSystemTimeZoneById(GuardSettings.SummaryTimeZoneId);

    /// <summary>
    /// True when the summary should be sent now: it is 20:00 or later on the New Zealand wall clock AND no summary has
    /// been sent for that New Zealand date. A last-sent date that is today or later (for example after a clock change)
    /// counts as already sent, so a duplicate email is never sent. Daylight saving is handled by the time zone rules.
    /// </summary>
    public static bool IsDue(DateTimeOffset nowUtc, DateOnly? lastSentNzDate)
    {
        var local = TimeZoneInfo.ConvertTime(nowUtc, NzZone);
        if (local.Hour < GuardSettings.SummaryHourLocal)
        {
            return false;
        }

        var today = DateOnly.FromDateTime(local.DateTime);
        return lastSentNzDate is null || lastSentNzDate.Value < today;
    }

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
        sb.AppendLine($"Running labs: {input.RunningLabs.Count}");
        if (input.RunningLabs.Count == 0)
        {
            sb.AppendLine("  No labs are running.");
        }

        foreach (var lab in input.RunningLabs)
        {
            var remaining = lab.ExpiresUtc - now;
            var when = remaining > TimeSpan.Zero
                ? "in " + Span(remaining)
                : "overdue by " + Span(-remaining) + " - a reaper should delete it";
            var cost = lab.CostSoFarNzd is { } c ? ", cost so far " + CostGate.Nzd(c) : string.Empty;
            sb.AppendLine($"  - {lab.Name} expires {FormatNz(lab.ExpiresUtc, zone, "yyyy-MM-dd HH:mm")} {ZoneName(lab.ExpiresUtc, zone)} ({when}){cost}");
            if (remaining <= TimeSpan.Zero)
            {
                attention.Add($"Lab {lab.Name} is past its expiry and still running.");
            }
        }

        sb.AppendLine();

        // ---- spend
        var percent = GuardSettings.MonthlyBudgetNzd == 0
            ? 0
            : (int)Math.Round(input.MonthToDateNzd / GuardSettings.MonthlyBudgetNzd * 100m, MidpointRounding.AwayFromZero);
        sb.AppendLine("Spend this month");
        sb.AppendLine($"  Month to date: {CostGate.Nzd(input.MonthToDateNzd)} of {CostGate.Nzd(GuardSettings.MonthlyBudgetNzd)} ({percent}%)");
        sb.AppendLine($"  Forecast for the month: {CostGate.Nzd(input.ForecastNzd)}");
        if (input.ForecastNzd > GuardSettings.MonthlyBudgetNzd)
        {
            attention.Add($"The forecast {CostGate.Nzd(input.ForecastNzd)} is over the {CostGate.Nzd(GuardSettings.MonthlyBudgetNzd)} monthly budget.");
        }

        sb.AppendLine();

        // ---- the safety net itself
        sb.AppendLine("Safety net");
        foreach (var beat in input.Heartbeats)
        {
            if (beat.LastRunUtc is not { } last)
            {
                sb.AppendLine($"  {beat.Name}: NEVER RUN");
                attention.Add($"{beat.Name} has never reported in.");
                continue;
            }

            var age = now - last;
            if (age >= GuardSettings.HeartbeatStaleAfter)
            {
                sb.AppendLine($"  {beat.Name}: STALE - last ran {Span(age)} ago (limit {Span(GuardSettings.HeartbeatStaleAfter)})");
                attention.Add($"{beat.Name} has not run for {Span(age)}.");
            }
            else
            {
                sb.AppendLine($"  {beat.Name}: last ran {Span(age < TimeSpan.Zero ? TimeSpan.Zero : age)} ago");
            }
        }

        if (input.PaidDefenderPlans.Count == 0)
        {
            sb.AppendLine("  Defender for Cloud: no paid plans on");
        }
        else
        {
            sb.AppendLine("  Defender for Cloud: PAID plans on: " + string.Join(", ", input.PaidDefenderPlans));
            attention.Add("Paid Defender for Cloud plans are on: " + string.Join(", ", input.PaidDefenderPlans) + ".");
        }

        sb.AppendLine($"  Alert rules: {input.AlertRuleCount}");
        sb.AppendLine();

        // ---- look-alikes and other projects
        if (input.MalformedGroups.Count > 0)
        {
            sb.AppendLine("Resource groups that look like labs but fail a check (never deleted)");
            foreach (var (name, reason) in input.MalformedGroups)
            {
                sb.AppendLine($"  - {name}: {reason}");
            }

            sb.AppendLine();
            attention.Add($"{input.MalformedGroups.Count} resource group(s) look like labs but fail a check; look at them by hand.");
        }

        if (input.ForeignGroups.Count > 0)
        {
            sb.AppendLine("Other resource groups in this subscription (not this project, only reported)");
            foreach (var group in input.ForeignGroups)
            {
                sb.AppendLine($"  - {group.Name}: {CostGate.Nzd(group.CostNzd)} this month");
            }

            var costing = input.ForeignGroups.Count(g => g.CostNzd > 0);
            if (costing > 0)
            {
                attention.Add($"{costing} resource group(s) outside this project are costing money.");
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

    private static string Span(TimeSpan span)
    {
        var totalMinutes = (int)Math.Round(span.TotalMinutes, MidpointRounding.AwayFromZero);
        if (totalMinutes < 60)
        {
            return $"{totalMinutes} min";
        }

        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        return minutes == 0 ? $"{hours} h" : $"{hours} h {minutes} min";
    }
}
