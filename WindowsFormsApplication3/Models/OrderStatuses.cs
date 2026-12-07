namespace WindowsFormsApplication3.Models
{
    /// <summary>
    /// The statuses an order can have. Only <see cref="Active"/> orders count in revenue reports;
    /// <see cref="Removed"/> orders are also hidden from the default history list. No app path
    /// erases an order.
    /// </summary>
    public static class OrderStatuses
    {
        public const string Active  = "Active";
        public const string Voided  = "Voided";
        public const string Removed = "Removed";
    }
}
