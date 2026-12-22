namespace PizzaExpress.Cloud.Guard;

/// <summary>A resource group as the guardrails see it: name, tags and Azure's provisioning state.</summary>
public sealed record ResourceGroupInfo(string Name, IReadOnlyDictionary<string, string> Tags, string? ProvisioningState);

/// <summary>What a resource group is, as far as the reapers are concerned.</summary>
public enum LabVerdict
{
    /// <summary>Not part of this project (or only looks like it by name): never touched.</summary>
    NotOurs,

    /// <summary>The project's permanent core group (<c>tier=core</c>): never touched.</summary>
    Core,

    /// <summary>The project's guardrail group (<c>tier=guard</c>): never touched.</summary>
    Guard,

    /// <summary>A proven lab whose <c>expires</c> time is still in the future.</summary>
    LabActive,

    /// <summary>A proven lab whose <c>expires</c> time is now or in the past: the only thing a reaper deletes.</summary>
    LabExpired,

    /// <summary>Looks like part of this project but fails a lab check: reported, never deleted.</summary>
    Malformed,
}

/// <summary>What one reaper pass will do: delete these groups, and report these ones (never deleted).</summary>
public sealed record ReapPlan(IReadOnlyList<string> Delete, IReadOnlyList<(string Name, string Reason)> Report);

/// <summary>
/// The only code that decides what may be deleted. A group is a lab only when ALL of these hold: the name starts
/// with exactly <c>rg-pe-lab-</c> and has something after it, tag <c>project=pizza-express</c>, tag <c>tier=lab</c>,
/// and an <c>expires</c> tag that is an ISO-8601 UTC instant ending in <c>Z</c>. Tag names and values are compared
/// exactly (case matters). Anything that fails any check is never deleted.
/// </summary>
public static class LabRules
{
    private static readonly string[] ExpiresFormats =
    {
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mm'Z'",
    };

    /// <summary>Decides what a resource group is. <paramref name="reason"/> explains the verdict for logs and reports.</summary>
    public static LabVerdict Classify(ResourceGroupInfo rg, DateTimeOffset now, out string reason)
    {
        ArgumentNullException.ThrowIfNull(rg);

        var name = rg.Name ?? string.Empty;
        var tags = rg.Tags ?? new Dictionary<string, string>();

        var projectTag = ReadTag(tags, GuardSettings.ProjectTagKey);
        var tierTag = ReadTag(tags, GuardSettings.TierTagKey);
        var expiresTag = ReadTag(tags, GuardSettings.ExpiresTagKey);

        var hasExactPrefix = name.StartsWith(GuardSettings.LabPrefix, StringComparison.Ordinal);
        var hasPrefixIgnoringCase = name.StartsWith(GuardSettings.LabPrefix, StringComparison.OrdinalIgnoreCase);

        if (!hasExactPrefix)
        {
            if (hasPrefixIgnoringCase)
            {
                reason = $"name starts with '{GuardSettings.LabPrefix}' only when case is ignored; never touched";
                return LabVerdict.Malformed;
            }

            // Not a lab name. It may still be one of the project's permanent groups.
            if (projectTag.IsExact(GuardSettings.ProjectTagValue))
            {
                if (tierTag.IsExact(GuardSettings.TierCore))
                {
                    reason = "project core group (tier=core)";
                    return LabVerdict.Core;
                }

                if (tierTag.IsExact(GuardSettings.TierGuard))
                {
                    reason = "project guard group (tier=guard)";
                    return LabVerdict.Guard;
                }
            }

            reason = $"name does not start with '{GuardSettings.LabPrefix}'; not a lab, never touched";
            return LabVerdict.NotOurs;
        }

        // From here the name has the exact lab prefix, so it must pass every check or it is reported.
        if (projectTag.Missing)
        {
            reason = $"lab-prefixed name but tag '{GuardSettings.ProjectTagKey}' is missing";
            return LabVerdict.Malformed;
        }

        if (projectTag.CaseVariantKey)
        {
            reason = $"tag name '{GuardSettings.ProjectTagKey}' is written with different letter case";
            return LabVerdict.Malformed;
        }

        if (!projectTag.IsExact(GuardSettings.ProjectTagValue))
        {
            if (string.Equals(projectTag.Value, GuardSettings.ProjectTagValue, StringComparison.OrdinalIgnoreCase))
            {
                reason = $"tag '{GuardSettings.ProjectTagKey}' value differs from '{GuardSettings.ProjectTagValue}' only by letter case";
                return LabVerdict.Malformed;
            }

            reason = $"belongs to another project ('{GuardSettings.ProjectTagKey}={projectTag.Value}'); never touched";
            return LabVerdict.NotOurs;
        }

        if (!IsValidLabName(name))
        {
            reason = FormattableString.Invariant(
                $"name must be '{GuardSettings.LabPrefix}' plus 1 to {GuardSettings.MaxLabNameSuffixLength} characters ")
                + "(a-z, 0-9 or dash, starting and ending with a letter or digit); anything else is never deleted";
            return LabVerdict.Malformed;
        }

        if (tierTag.Missing || tierTag.CaseVariantKey || !tierTag.IsExact(GuardSettings.TierLab))
        {
            reason = tierTag.Missing
                ? $"lab-prefixed name but tag '{GuardSettings.TierTagKey}' is missing"
                : tierTag.CaseVariantKey
                    ? $"tag name '{GuardSettings.TierTagKey}' is written with different letter case"
                    : $"lab-prefixed name but '{GuardSettings.TierTagKey}' is '{tierTag.Value}', not '{GuardSettings.TierLab}'";
            return LabVerdict.Malformed;
        }

        if (expiresTag.Missing)
        {
            reason = $"lab without an '{GuardSettings.ExpiresTagKey}' tag";
            return LabVerdict.Malformed;
        }

        if (expiresTag.CaseVariantKey)
        {
            reason = $"tag name '{GuardSettings.ExpiresTagKey}' is written with different letter case";
            return LabVerdict.Malformed;
        }

        if (!TryParseExpires(expiresTag.Value, out var expires))
        {
            reason = $"'{GuardSettings.ExpiresTagKey}' is not an ISO-8601 UTC time ending in Z: '{expiresTag.Value}'";
            return LabVerdict.Malformed;
        }

        if (expires - now > GuardSettings.MaxLabLength + GuardSettings.ExpiryClockSkewAllowance)
        {
            // `lab up` never writes an expiry more than 8 hours ahead, so this was edited by hand or came from a bug.
            // It is not provably expired, so it is not deleted, but it must not be silently exempt either.
            reason = FormattableString.Invariant(
                $"'{GuardSettings.ExpiresTagKey}' is {FormatExpires(expires)}, more than the maximum lab length of {GuardSettings.MaxLabLength.TotalHours:0} hours ahead; the expiry cannot be trusted");
            return LabVerdict.Malformed;
        }

        if (expires <= now)
        {
            reason = $"lab expired at {FormatExpires(expires)}";
            return LabVerdict.LabExpired;
        }

        reason = $"lab active until {FormatExpires(expires)}";
        return LabVerdict.LabActive;
    }

    /// <summary>
    /// True when <paramref name="name"/> is exactly <c>rg-pe-lab-</c> plus 1 to 50 characters from a-z, 0-9 and dash,
    /// starting and ending with a letter or digit (no spaces, no upper case, no trailing or doubled leading dash).
    /// <c>lab up</c> uses the same rule, so a lab it creates is always one the reapers accept.
    /// </summary>
    public static bool IsValidLabName(string? name)
    {
        if (name is null || !name.StartsWith(GuardSettings.LabPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var suffix = name.AsSpan(GuardSettings.LabPrefix.Length);
        if (suffix.Length is < 1 or > GuardSettings.MaxLabNameSuffixLength)
        {
            return false;
        }

        foreach (var c in suffix)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return false;
            }
        }

        return suffix[0] != '-' && suffix[^1] != '-';
    }

    /// <summary>
    /// True when the group provably IS one of this project's labs, whatever its <c>expires</c> tag says: a valid lab name
    /// (<see cref="IsValidLabName"/>), tag <c>project=pizza-express</c> and tag <c>tier=lab</c>, with tag names and values
    /// matched exactly. This is the identity that emergency labs-off and the delete adapter require before any delete.
    /// </summary>
    public static bool HasLabIdentity(ResourceGroupInfo rg)
    {
        ArgumentNullException.ThrowIfNull(rg);

        var tags = rg.Tags ?? new Dictionary<string, string>();
        return IsValidLabName(rg.Name)
            && ReadTag(tags, GuardSettings.ProjectTagKey).IsExact(GuardSettings.ProjectTagValue)
            && ReadTag(tags, GuardSettings.TierTagKey).IsExact(GuardSettings.TierLab);
    }

    /// <summary>
    /// The expiry time for a lab started at <paramref name="now"/> for <paramref name="requested"/>: UTC, whole seconds.
    /// Throws <see cref="ArgumentOutOfRangeException"/> when the length is zero, negative or more than 8 hours.
    /// </summary>
    public static DateTimeOffset ExpiryFor(DateTimeOffset now, TimeSpan requested)
    {
        if (requested <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(requested), requested, "A lab must last longer than zero.");
        }

        if (requested > GuardSettings.MaxLabLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(requested), requested, FormattableString.Invariant($"A lab may last at most {GuardSettings.MaxLabLength.TotalHours:0} hours."));
        }

        var utc = now.ToUniversalTime() + requested;
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }

    /// <summary>The text written to the <c>expires</c> tag: UTC, whole seconds, ending in <c>Z</c>.</summary>
    public static string FormatExpires(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Works out what a reaper pass may do. Only <see cref="LabVerdict.LabExpired"/> groups are deleted, each name once
    /// (Azure resource group names are case-insensitive). If the same name appears with any other verdict, the group fails
    /// a lab check and is not deleted; that conflict is reported. Malformed groups, and groups that merely look like labs
    /// (name close to the prefix, or tagged as this project), are reported too.
    /// </summary>
    public static ReapPlan Plan(IEnumerable<ResourceGroupInfo> groups, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(groups);

        var expired = new List<string>();
        var expiredSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var failedAnyCheck = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var report = new List<(string Name, string Reason)>();

        foreach (var rg in groups)
        {
            var verdict = Classify(rg, now, out var reason);
            var name = rg.Name ?? string.Empty;

            if (verdict == LabVerdict.LabExpired)
            {
                if (expiredSeen.Add(name))
                {
                    expired.Add(name);
                }

                continue;
            }

            failedAnyCheck.Add(name);

            if (verdict == LabVerdict.Malformed)
            {
                report.Add((name, reason));
            }
            else if (verdict == LabVerdict.NotOurs && IsLookAlike(rg))
            {
                report.Add((name, reason + " (looks like part of this project)"));
            }
        }

        var delete = new List<string>();
        foreach (var name in expired)
        {
            if (failedAnyCheck.Contains(name))
            {
                report.Add((name, "listed more than once with different results; not deleted"));
            }
            else
            {
                delete.Add(name);
            }
        }

        return new ReapPlan(delete, report);
    }

    /// <summary>
    /// True when a group that is not a lab still resembles this project: its name starts with <c>rg-pe-lab</c> in any
    /// letter case (for example the dash is missing), or it carries a <c>project</c> tag whose value is
    /// <c>pizza-express</c> in any letter case. Such groups are reported so a typo cannot hide a running cost.
    /// </summary>
    public static bool IsLookAlike(ResourceGroupInfo rg)
    {
        ArgumentNullException.ThrowIfNull(rg);

        var name = (rg.Name ?? string.Empty).Trim();
        if (name.StartsWith(GuardSettings.LabPrefix.TrimEnd('-'), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var tag in rg.Tags ?? new Dictionary<string, string>())
        {
            if (string.Equals(tag.Key, GuardSettings.ProjectTagKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(tag.Value, GuardSettings.ProjectTagValue, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reads an <c>expires</c> tag value exactly as <see cref="Classify"/> does (ISO-8601 UTC ending in <c>Z</c>); false for anything else.
    /// For reports that need the time of a group already classified as a lab.
    /// </summary>
    public static bool TryReadExpires(string? text, out DateTimeOffset value) => TryParseExpires(text, out value);

    private static bool TryParseExpires(string? text, out DateTimeOffset value)
    {
        value = default;
        if (string.IsNullOrEmpty(text) || !text.EndsWith('Z'))
        {
            return false;
        }

        return DateTimeOffset.TryParseExact(
            text,
            ExpiresFormats,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
            out value);
    }

    /// <summary>Looks a tag up by its exact name; a name that differs only by letter case is flagged, never matched.</summary>
    private static TagLookup ReadTag(IReadOnlyDictionary<string, string> tags, string key)
    {
        string? value = null;
        var found = false;
        var caseVariant = false;

        foreach (var tag in tags)
        {
            if (string.Equals(tag.Key, key, StringComparison.Ordinal))
            {
                found = true;
                value = tag.Value;
            }
            else if (string.Equals(tag.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                caseVariant = true;
            }
        }

        return new TagLookup(found, value, caseVariant);
    }

    private readonly record struct TagLookup(bool Found, string? Value, bool CaseVariantKey)
    {
        public bool Missing => !Found;

        public bool IsExact(string expected) => Found && !CaseVariantKey && string.Equals(Value, expected, StringComparison.Ordinal);
    }
}
