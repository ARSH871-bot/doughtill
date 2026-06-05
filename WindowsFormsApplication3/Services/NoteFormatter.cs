using System.Collections.Generic;
using System.Linq;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Single source of truth for a cart line's notes string. Owns trimming, empty
    /// filtering, chip order preservation, and the exact ASCII " - " separator.
    /// </summary>
    public static class NoteFormatter
    {
        public static string Format(IReadOnlyList<string> chips, string freeText)
        {
            var cleanChips = (chips ?? new List<string>())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .ToList();

            string chipPart = string.Join(", ", cleanChips);
            string text = (freeText ?? string.Empty).Trim();

            if (chipPart.Length == 0) return text;
            if (text.Length == 0)     return chipPart;
            return chipPart + " - " + text;
        }
    }
}
