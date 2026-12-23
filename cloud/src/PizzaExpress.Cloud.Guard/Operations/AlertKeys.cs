namespace PizzaExpress.Cloud.Guard.Operations;

/// <summary>
/// The names of the problems the guard reports, shared by the reapers and the emergency stop so the same stuck group is one
/// alert per New Zealand day whichever of them meets it first.
/// </summary>
internal static class AlertKeys
{
    public static string DeleteFailed(string group) => "delete-failed:" + group.ToLowerInvariant();

    public static string Malformed(string group) => "malformed:" + group.ToLowerInvariant();

    public static string StaleHeartbeat(string reaper) => "stale:" + reaper.ToLowerInvariant();

    public static string RunFailed(string reaper, string step) => $"run-failed:{reaper.ToLowerInvariant()}:{step}";

    public const string CostUnavailable = "cost-unavailable";

    public static string EmergencyError(string level) => "emergency-error:" + level;

    public static string EmergencyInterrupted(string level) => "emergency-interrupted:" + level;

    public static string RunPendingFailed(string reaper) => "run-failed:" + reaper.ToLowerInvariant() + ":pending-emergency";

    public static string EmergencyToday(string level) => "emergency-today:" + level;

    public static string EmergencyActed(string level, string what) => $"emergency-acted:{level}:{what}";
}
