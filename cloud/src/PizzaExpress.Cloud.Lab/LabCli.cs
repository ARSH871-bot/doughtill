using System.Globalization;
using Azure;
using PizzaExpress.Cloud.Guard;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.PeLab;

/// <summary>Everything the commands need from the outside world; the real ones are built in <c>Program</c>, tests pass fakes.</summary>
public sealed class LabServices
{
    public required IResourceGroups Groups { get; init; }

    public required ICostQuery Costs { get; init; }

    public required IPriceList Prices { get; init; }

    public required IAzureClock Clock { get; init; }

    public required TimeProvider Time { get; init; }

    public required IDefenderPlans Defender { get; init; }

    public required IAccountProbe Probe { get; init; }

    /// <summary>Notes about labs (started with <c>--manual</c>, so unestimated). Optional: without the guard's table settings there is none, and the ledger line is printed anyway.</summary>
    public ILabNotes? Notes { get; init; }

    /// <summary>Builds Reaper B (needs the guard's table and mail settings, so it is only built when <c>reap</c> runs).</summary>
    public required Func<ReaperRunner> NewReaper { get; init; }

    public required Func<string, Task<string>> ReadFile { get; init; }
}

/// <summary>
/// <c>pe-lab</c>: <c>up</c>, <c>down</c>, <c>status</c>, <c>reap --once [--dry-run]</c> and <c>check-account</c>. Exit codes: 0 done, 1 refused or
/// failed (something needs attention; for <c>reap</c> this is what makes GitHub email the owner), 2 the command line was wrong.
/// Everything printed is redacted, because GitHub Actions logs of a public repository are public.
/// </summary>
public sealed class LabCli
{
    private const int Ok = 0;
    private const int Refused = 1;
    private const int Usage = 2;

    private readonly LabServices _services;
    private readonly TextWriter _out;
    private readonly TextWriter _err;

    public LabCli(LabServices services, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        _services = services;
        _out = output;
        _err = error;
    }

    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length == 0)
        {
            Say(_err, UsageText);
            return Usage;
        }

        var command = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToArray();
        try
        {
            return command switch
            {
                "up" => await UpAsync(rest, cancellationToken),
                "down" => await DownAsync(rest, cancellationToken),
                "status" => await StatusAsync(rest, cancellationToken),
                "reap" => await ReapAsync(rest, cancellationToken),
                "check-account" => await CheckAccountAsync(rest, cancellationToken),
                "help" or "--help" or "-h" => Help(),
                _ => Fail(Usage, $"Unknown command '{args[0]}'." + Environment.NewLine + UsageText),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Fail(Refused, "Cancelled.");
        }
        catch (Exception ex)
        {
            return Fail(Refused, "Failed: " + LogRedaction.Describe(ex));
        }
    }

    /// <summary>What <c>pe-lab help</c> prints.</summary>
    public const string UsageText =
        "pe-lab - start, stop and watch Pizza Express cloud labs (every lab expires; a reaper deletes it)\n"
        + "\n"
        + "  pe-lab up <name> (--estimate lab-costs.json | --manual) [--hours N] [--ledger-spend NZD]\n"
        + "      Check the cost gate, then create rg-pe-lab-<name> tagged to expire in N hours (default 2, at most 8).\n"
        + "      --estimate prices the lab from its lab-costs.json. --manual is for a lab built by hand in the portal: no estimate,\n"
        + "      at most 2 hours, recorded as UNESTIMATED in the ledger and the daily summary. One of the two is required.\n"
        + "      No lab is started once this month's spend is at 60% of the budget (the hourly check would delete it).\n"
        + "  pe-lab down <name>\n"
        + "      Delete the lab now and check that it is gone.\n"
        + "  pe-lab status\n"
        + "      Running labs, when each expires, what it cost so far, and this month's spend.\n"
        + "  pe-lab reap --once [--dry-run]\n"
        + "      One pass of Reaper B (GitHub): delete expired labs, report problems. --dry-run changes and sends nothing.\n"
        + "  pe-lab check-account\n"
        + "      Read-only report: subscriptions, offer, spending limit, cost data, permissions, Defender plans.\n"
        + "\n"
        + "Exit code: 0 done, 1 refused or something needs attention, 2 wrong command line.";

    // ---- up -------------------------------------------------------------------------------------------------

    private async Task<int> UpAsync(string[] args, CancellationToken cancellationToken)
    {
        if (!TryParse(args, new[] { "--hours", "--estimate", "--ledger-spend" }, new[] { "--manual" }, 1, out var parsed, out var error))
        {
            return Fail(Usage, error + Environment.NewLine + UsageText);
        }

        if (!TryResolveName(parsed.Positionals[0], out var group, out error))
        {
            return Fail(Usage, error);
        }

        // Ruling R-C16: a lab is either priced (--estimate) or explicitly started by hand (--manual); never silently unpriced.
        var manual = parsed.Flags.Contains("--manual");
        var hasEstimate = parsed.Options.ContainsKey("--estimate");
        if (manual == hasEstimate)
        {
            return Fail(
                Usage,
                (manual
                    ? "Use either --estimate or --manual, not both."
                    : "A lab needs a cost estimate or an explicit --manual: pass --estimate <lab-costs.json> so its cost is checked before it starts, "
                    + "or --manual for a lab you will build by hand in the portal (at most 2 hours, recorded as UNESTIMATED).")
                + Environment.NewLine + UsageText);
        }

        var length = GuardSettings.DefaultLabLength;
        if (parsed.Options.TryGetValue("--hours", out var hoursText))
        {
            if (!double.TryParse(hoursText, NumberStyles.Float, CultureInfo.InvariantCulture, out var hours)
                || !double.IsFinite(hours) || hours <= 0 || hours > GuardSettings.MaxLabLength.TotalHours)
            {
                return Fail(Usage, $"--hours must be a number above 0 and at most {GuardSettings.MaxLabLength.TotalHours.ToString("0", CultureInfo.InvariantCulture)}.");
            }

            length = TimeSpan.FromHours(hours);
        }

        if (manual && length > GuardSettings.ManualLabMaxLength)
        {
            return Fail(
                Usage,
                $"A --manual lab lasts at most {GuardSettings.ManualLabMaxLength.TotalHours.ToString("0", CultureInfo.InvariantCulture)} hours because its cost is not estimated. "
                + "Use --estimate <lab-costs.json> for a longer lab.");
        }

        decimal? ledger = null;
        if (parsed.Options.TryGetValue("--ledger-spend", out var ledgerText))
        {
            if (!decimal.TryParse(ledgerText, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || value < 0)
            {
                return Fail(Usage, "--ledger-spend must be an amount in NZD, zero or more (for example 1.25).");
            }

            ledger = value;
        }

        // 1. The local clock must agree with Azure's: the expiry tag is written from it and read by a reaper using Azure's time.
        var local = _services.Time.GetUtcNow();
        var azure = await _services.Clock.GetAzureTimeAsync(cancellationToken);
        if (azure is null)
        {
            return Fail(Refused, "Lab refused: Azure's clock could not be read, so this computer's clock cannot be checked. Check the internet connection and try again.");
        }

        if ((local - azure.Value).Duration() > GuardSettings.ExpiryClockSkewAllowance)
        {
            return Fail(
                Refused,
                $"Lab refused: this computer's clock differs from Azure's by more than {GuardSettings.ExpiryClockSkewAllowance.TotalMinutes.ToString("0", CultureInfo.InvariantCulture)} minutes, "
                + "so the lab's expiry time would be wrong. Fix the clock (sync the time) and try again.");
        }

        // 2. What will the lab cost?
        LabCostEstimate estimate;
        if (parsed.Options.TryGetValue("--estimate", out var estimatePath))
        {
            LabCostsFile file;
            try
            {
                file = LabCostsFile.Parse(await _services.ReadFile(estimatePath));
            }
            catch (LabCostsException ex)
            {
                return Fail(Usage, "Cannot use " + estimatePath + ": " + ex.Message);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Fail(Usage, "Cannot read " + estimatePath + ": " + LogRedaction.Describe(ex));
            }

            var priced = await LabEstimator.EstimateAsync(file, length, _services.Prices, cancellationToken);
            estimate = priced.Estimate;
            Say(_out, "Estimated cost of the lab (" + FormatLength(length) + "):");
            foreach (var line in priced.Lines)
            {
                Say(_out, line);
            }

            if (estimate.Missing.Count > 0)
            {
                Say(_out, "  No price found for: " + string.Join(", ", estimate.Missing));
            }
        }
        else
        {
            estimate = new LabCostEstimate(0m, Array.Empty<string>());
            Say(_out, "No --estimate (--manual): this lab's cost is NOT estimated. Only what is already spent this month is checked against the limits.");
        }

        // 3. What has already been spent? Unknown spend is never counted as zero.
        var month = await ReadAsync(() => _services.Costs.MonthToDateNzdAsync(cancellationToken), "Reading the month's cost");
        var labs = await ReadAsync(() => _services.Costs.LabSpendThisMonthNzdAsync(cancellationToken), "Reading the labs' cost");
        decimal monthSpent;
        decimal labSpent;
        if (month.TryGet(out var m) && labs.TryGet(out var l))
        {
            monthSpent = m;
            labSpent = l;
        }
        else if (ledger is { } fromLedger)
        {
            monthSpent = month.TryGet(out var mm) ? mm : fromLedger;
            labSpent = labs.TryGet(out var ll) ? ll : fromLedger;
            Say(_out, $"Cost data is unavailable, so the ledger figure NZ${fromLedger.ToString("0.00", CultureInfo.InvariantCulture)} is used for the month's spend.");
        }
        else
        {
            var reason = month.IsAvailable ? labs.UnavailableReason : month.UnavailableReason;
            return Fail(
                Refused,
                $"Lab refused: the month's cost is unavailable ({reason}). A lab is never started on a guess. "
                + "If you are sure, look up the month's spend in docs/cloud/cost-ledger.md and pass it with --ledger-spend <NZD>.");
        }

        var decision = CostGate.CheckNewLab(estimate, monthSpent, labSpent);
        if (!decision.IsAllowed)
        {
            return Fail(Refused, decision.Message);
        }

        Say(_out, decision.Message);

        // 4. Create it, tagged to expire.
        var expires = LabRules.ExpiryFor(local, length);
        try
        {
            await _services.Groups.CreateLabAsync(group, expires, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Fail(Refused, "Lab refused: " + ex.Message);
        }
        catch (ArgumentException ex)
        {
            return Fail(Refused, "Lab refused: " + ex.Message);
        }

        Say(_out, $"Created {group}. It expires {FormatNz(expires)} (in {Summary.Span(expires - local)}) and a reaper deletes it then.");
        Say(_out, $"Delete it sooner with: pe-lab down {group[GuardSettings.LabPrefix.Length..]}");

        if (manual)
        {
            // Ruling R-C16: an unestimated lab is written down where the daily summary and `status` can show it, and as a ledger line.
            Say(
                _out,
                $"LEDGER | {FormatNzDate(local)} | {group} | {Summary.Span(length)} | UNESTIMATED (--manual) | expires {FormatNz(expires)}");
            await NoteAsync(
                () => _services.Notes!.RecordUnestimatedAsync(group, local, length, cancellationToken),
                "The note that this lab was started without an estimate could not be saved; add it to the cost ledger by hand.");
        }
        else
        {
            await ForgetNoteAsync(group, cancellationToken); // the name may have been used for a manual lab before
        }

        return Ok;
    }

    // ---- down -----------------------------------------------------------------------------------------------

    private async Task<int> DownAsync(string[] args, CancellationToken cancellationToken)
    {
        if (!TryParse(args, Array.Empty<string>(), Array.Empty<string>(), 1, out var parsed, out var error))
        {
            return Fail(Usage, error + Environment.NewLine + UsageText);
        }

        if (!TryResolveName(parsed.Positionals[0], out var group, out error))
        {
            return Fail(Usage, error);
        }

        var result = await _services.Groups.DeleteAsync(group, cancellationToken);
        if (result.Deleted)
        {
            Say(_out, $"{group} is gone: Azure no longer has it.");
            await ForgetNoteAsync(group, cancellationToken);
            return Ok;
        }

        return Fail(Refused, $"{group} was NOT deleted: {result.FailureReason}");
    }

    // ---- status ---------------------------------------------------------------------------------------------

    private async Task<int> StatusAsync(string[] args, CancellationToken cancellationToken)
    {
        if (!TryParse(args, Array.Empty<string>(), Array.Empty<string>(), 0, out _, out var error))
        {
            return Fail(Usage, error + Environment.NewLine + UsageText);
        }

        IReadOnlyList<ResourceGroupInfo> groups;
        try
        {
            groups = await _services.Groups.ListAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Fail(Refused, "The resource groups could not be listed: " + LogRedaction.Describe(ex));
        }

        var now = _services.Time.GetUtcNow();
        var groupCosts = await ReadAsync(() => _services.Costs.GroupCostsThisMonthNzdAsync(cancellationToken), "Reading the cost of each group");
        var costByGroup = groupCosts.TryGet(out var costs) ? new Dictionary<string, decimal>(costs, StringComparer.OrdinalIgnoreCase) : null;

        var running = new List<(string Name, DateTimeOffset Expires)>();
        foreach (var group in groups)
        {
            var verdict = LabRules.Classify(group, now, out _);
            if (verdict is LabVerdict.LabActive or LabVerdict.LabExpired
                && group.Tags.TryGetValue(GuardSettings.ExpiresTagKey, out var tag) && LabRules.TryReadExpires(tag, out var expires))
            {
                running.Add((group.Name, expires));
            }
        }

        Say(_out, "Running labs: " + running.Count.ToString(CultureInfo.InvariantCulture));
        if (running.Count == 0)
        {
            Say(_out, "  No labs are running.");
        }

        foreach (var (name, expires) in running.OrderBy(r => r.Expires))
        {
            var left = expires - now;
            var when = left > TimeSpan.Zero ? "in " + Summary.Span(left) : "overdue by " + Summary.Span(-left) + " - a reaper should delete it";
            var cost = costByGroup is null ? "cost so far unavailable"
                : costByGroup.TryGetValue(name, out var c) ? "cost so far NZ$" + c.ToString("0.00", CultureInfo.InvariantCulture) : "no cost recorded yet (data lags by hours)";
            var unestimated = await IsUnestimatedAsync(name, cancellationToken) ? ", UNESTIMATED (started with --manual)" : string.Empty;
            Say(_out, $"  - {name}: expires {FormatNz(expires)} ({when}), {cost}{unestimated}");
        }

        var plan = LabRules.Plan(groups, now);
        if (plan.Report.Count > 0)
        {
            Say(_out, string.Empty);
            Say(_out, "Look-alikes (never deleted automatically; look at them by hand):");
            foreach (var (name, reason) in plan.Report)
            {
                Say(_out, $"  - {name}: {reason}");
            }
        }

        Say(_out, string.Empty);
        var month = await ReadAsync(() => _services.Costs.MonthToDateNzdAsync(cancellationToken), "Reading the month's cost");
        var labSpend = await ReadAsync(() => _services.Costs.LabSpendThisMonthNzdAsync(cancellationToken), "Reading the labs' cost");
        Say(
            _out,
            month.TryGet(out var spent)
                ? $"Month to date: NZ${spent.ToString("0.00", CultureInfo.InvariantCulture)} of NZ${GuardSettings.MonthlyBudgetNzd.ToString("0.00", CultureInfo.InvariantCulture)}"
                : "Month to date: UNAVAILABLE - " + month.UnavailableReason);
        Say(
            _out,
            labSpend.TryGet(out var labsSpent)
                ? $"Labs this month: NZ${labsSpent.ToString("0.00", CultureInfo.InvariantCulture)} of NZ${GuardSettings.LabAllowanceNzd.ToString("0.00", CultureInfo.InvariantCulture)} allowance"
                : "Labs this month: UNAVAILABLE - " + labSpend.UnavailableReason);
        return Ok;
    }

    // ---- reap (Reaper B) ------------------------------------------------------------------------------------

    private async Task<int> ReapAsync(string[] args, CancellationToken cancellationToken)
    {
        if (!TryParse(args, Array.Empty<string>(), new[] { "--once", "--dry-run" }, 0, out var parsed, out var error))
        {
            return Fail(Usage, error + Environment.NewLine + UsageText);
        }

        if (!parsed.Flags.Contains("--once"))
        {
            return Fail(Usage, "reap needs --once (one pass, then exit; GitHub runs it every hour)." + Environment.NewLine + UsageText);
        }

        var dryRun = parsed.Flags.Contains("--dry-run");
        var result = await _services.NewReaper().RunOnceAsync(dryRun, cancellationToken);

        foreach (var name in result.Deleted)
        {
            Say(_out, "Deleted: " + name);
        }

        foreach (var name in result.WouldDelete)
        {
            Say(_out, "Would delete (dry run): " + name);
        }

        foreach (var (name, reason) in result.DeleteFailures)
        {
            Say(_out, $"FAILED to delete {name}: {reason}");
        }

        foreach (var (name, reason) in result.Reported)
        {
            Say(_out, $"Not deleted, needs a look: {name}: {reason}");
        }

        foreach (var failure in result.Failures)
        {
            Say(_out, "Problem: " + failure);
        }

        foreach (var alert in result.AlertsRaised)
        {
            Say(_out, "Alert raised: " + alert);
        }

        Say(_out, $"{result.Reaper} finished{(dryRun ? " (dry run: nothing was changed or sent)" : string.Empty)}: {(result.Healthy ? "healthy" : "NOT healthy")}.");
        return result.NeedsAttention ? Refused : Ok;
    }

    // ---- check-account --------------------------------------------------------------------------------------

    private async Task<int> CheckAccountAsync(string[] args, CancellationToken cancellationToken)
    {
        if (!TryParse(args, Array.Empty<string>(), Array.Empty<string>(), 0, out _, out var error))
        {
            return Fail(Usage, error + Environment.NewLine + UsageText);
        }

        var report = await AccountCheck.RunAsync(_services.Probe, _services.Costs, _services.Defender, cancellationToken);
        Say(_out, report.ToText());
        return report.Problems.Count == 0 ? Ok : Refused;
    }

    // ---- helpers --------------------------------------------------------------------------------------------

    /// <summary>Records a note when there is a note store; a store that is missing or fails only produces a warning (the lab itself is already created).</summary>
    private async Task NoteAsync(Func<Task> record, string warning)
    {
        if (_services.Notes is null)
        {
            Say(_out, warning + " (No guard table is configured for this command.)");
            return;
        }

        try
        {
            await record();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Say(_out, warning + " " + LogRedaction.Describe(ex));
        }
    }

    private async Task ForgetNoteAsync(string group, CancellationToken cancellationToken)
    {
        if (_services.Notes is null)
        {
            return;
        }

        try
        {
            await _services.Notes.ClearAsync(group, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Say(_out, "Could not clear the note about " + group + ": " + LogRedaction.Describe(ex));
        }
    }

    private async Task<bool> IsUnestimatedAsync(string group, CancellationToken cancellationToken)
    {
        if (_services.Notes is null)
        {
            return false;
        }

        try
        {
            return await _services.Notes.IsUnestimatedAsync(group, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private int Help()
    {
        Say(_out, UsageText);
        return Ok;
    }

    private int Fail(int code, string message)
    {
        Say(code == Usage ? _err : _out, message);
        return code;
    }

    /// <summary>Every line goes through the redaction: these logs are public in GitHub Actions.</summary>
    private static void Say(TextWriter writer, string text) => writer.WriteLine(LogRedaction.Redact(text));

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

    /// <summary>The name is the part after <c>rg-pe-lab-</c> (a full group name is accepted too); it is lower-cased and must pass the same rule the reapers use.</summary>
    private static bool TryResolveName(string raw, out string group, out string error)
    {
        var lower = (raw ?? string.Empty).Trim().ToLowerInvariant();
        group = lower.StartsWith(GuardSettings.LabPrefix, StringComparison.Ordinal) ? lower : GuardSettings.LabPrefix + lower;
        if (LabRules.IsValidLabName(group))
        {
            error = string.Empty;
            return true;
        }

        error = $"'{raw}' is not a valid lab name: use 1 to {GuardSettings.MaxLabNameSuffixLength.ToString(CultureInfo.InvariantCulture)} "
            + "characters from a-z, 0-9 and dash, starting and ending with a letter or digit (for example vnet-basics).";
        return false;
    }

    private static string FormatNz(DateTimeOffset instant)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(GuardSettings.SummaryTimeZoneId);
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + (zone.IsDaylightSavingTime(local) ? " NZDT" : " NZST");
    }

    private static string FormatNzDate(DateTimeOffset instant) =>
        TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(GuardSettings.SummaryTimeZoneId)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string FormatLength(TimeSpan length) => Summary.Span(length);

    private sealed record Parsed(List<string> Positionals, Dictionary<string, string> Options, HashSet<string> Flags);

    /// <summary>A small, strict argument reader: known value options (<c>--hours 3</c> or <c>--hours=3</c>), known flags, exactly the expected positionals.</summary>
    private static bool TryParse(
        string[] args, string[] valueOptions, string[] flags, int positionals, out Parsed parsed, out string error)
    {
        parsed = new Parsed(new List<string>(), new Dictionary<string, string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
        error = string.Empty;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                parsed.Positionals.Add(arg);
                continue;
            }

            var equals = arg.IndexOf('=', StringComparison.Ordinal);
            var name = (equals < 0 ? arg : arg[..equals]).ToLowerInvariant();
            if (flags.Contains(name) && equals < 0)
            {
                parsed.Flags.Add(name);
            }
            else if (valueOptions.Contains(name))
            {
                string value;
                if (equals >= 0)
                {
                    value = arg[(equals + 1)..];
                }
                else if (i + 1 < args.Length)
                {
                    value = args[++i];
                }
                else
                {
                    error = $"{name} needs a value.";
                    return false;
                }

                if (!parsed.Options.TryAdd(name, value))
                {
                    error = $"{name} was given twice.";
                    return false;
                }
            }
            else
            {
                error = $"Unknown option '{arg}'.";
                return false;
            }
        }

        if (parsed.Positionals.Count != positionals)
        {
            error = positionals == 0
                ? "This command takes no name."
                : positionals == 1 ? "This command needs exactly one lab name." : "Wrong number of arguments.";
            return false;
        }

        return true;
    }
}
