using WindowsFormsApplication3.Services;

namespace WindowsFormsApplication3.Models
{
    /// <summary>
    /// The business details printed at the top of every receipt (Settings keys ShopName,
    /// ShopAddress, ShopPhone, GstNumber). Blank values are simply not printed; a blank name
    /// falls back to the default.
    /// </summary>
    public sealed class ShopDetails
    {
        public const string DefaultName = "Pizza Express New Zealand";

        public string Name      { get; set; } = DefaultName;
        public string Address   { get; set; } = string.Empty;
        public string Phone     { get; set; } = string.Empty;
        public string GstNumber { get; set; } = string.Empty;

        public static ShopDetails Default => new ShopDetails();

        /// <summary>Reads the shop details from settings; null settings give the defaults.</summary>
        public static ShopDetails FromSettings(ISettingsRepository settings)
        {
            if (settings == null) return Default;

            string name = (settings.Get("ShopName", DefaultName) ?? string.Empty).Trim();
            return new ShopDetails
            {
                Name      = name.Length == 0 ? DefaultName : name,
                Address   = (settings.Get("ShopAddress", string.Empty) ?? string.Empty).Trim(),
                Phone     = (settings.Get("ShopPhone", string.Empty) ?? string.Empty).Trim(),
                GstNumber = (settings.Get("GstNumber", string.Empty) ?? string.Empty).Trim(),
            };
        }
    }
}
