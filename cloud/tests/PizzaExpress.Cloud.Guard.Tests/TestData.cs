namespace PizzaExpress.Cloud.Guard.Tests;

internal static class TestData
{
    /// <summary>A fixed "now": 2026-12-22 03:00 UTC (16:00 in New Zealand, daylight saving).</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 22, 3, 0, 0, TimeSpan.Zero);

    public static ResourceGroupInfo Rg(string name, params (string Key, string Value)[] tags) =>
        new(name, tags.ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal), "Succeeded");

    /// <summary>A perfectly formed lab group: project, tier=lab and the given expires value.</summary>
    public static ResourceGroupInfo Lab(string name, string expires) =>
        Rg(name, ("project", "pizza-express"), ("tier", "lab"), ("expires", expires));

    public static string Utc(DateTimeOffset value) => LabRules.FormatExpires(value);

    public static readonly TimeZoneInfo Nz = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");

    /// <summary>The UTC instant at which the New Zealand wall clock reads the given local time.</summary>
    public static DateTimeOffset NzLocal(int year, int month, int day, int hour, int minute) =>
        new(TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified), Nz), TimeSpan.Zero);
}
