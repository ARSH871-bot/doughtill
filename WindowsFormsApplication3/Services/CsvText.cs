using System.Globalization;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// CSV cell formatting shared by every export: quoted text with embedded quotes
    /// doubled and spreadsheet-formula prefixes neutralised, and money as plain
    /// invariant numbers (no currency symbol or thousands separator to split columns).
    /// </summary>
    public static class CsvText
    {
        /// <summary>Returns <paramref name="value"/> as one safe, quoted CSV cell.</summary>
        public static string Quote(string value)
        {
            string text = value ?? string.Empty;
            if (text.Length > 0 && "=+-@\t\r".IndexOf(text[0]) >= 0)
                text = "'" + text;   // stop Excel/Sheets evaluating operator-typed text as a formula
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>Money as a culture-independent number with two decimals, e.g. 1234.50.</summary>
        public static string Money(decimal value)
            => value.ToString("F2", CultureInfo.InvariantCulture);
    }
}
