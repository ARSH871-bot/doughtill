namespace PizzaExpress.Cloud.Guard.Operations;

internal static class Text
{
    /// <summary>Formats with the invariant culture so a message reads the same on every machine (digits, dates, decimal point).</summary>
    public static string Inv(FormattableString text) => FormattableString.Invariant(text);
}
