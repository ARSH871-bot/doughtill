using System;
using System.Collections.Generic;

namespace WindowsFormsApplication3.Models
{
    /// <summary>
    /// Serialisable snapshot of a completed order, persisted to JSON.
    /// </summary>
    public class OrderRecord
    {
        public string   Id            { get; set; }
        public DateTime OrderDate     { get; set; }
        public string   CustomerName  { get; set; }
        public string   Address       { get; set; }
        public string   City          { get; set; }
        public string   Region        { get; set; }
        public string   PostalCode    { get; set; }
        public string   PaymentMethod    { get; set; }
        public string   PaymentReference { get; set; }
        public decimal  Subtotal         { get; set; }
        public decimal  Tax           { get; set; }
        public decimal  Total         { get; set; }
        public decimal  Discount      { get; set; }
        public string   DiscountDescription { get; set; }
        /// <summary>"Active" (default), "Voided" or "Removed" - see <see cref="OrderStatuses"/>.</summary>
        public string   Status        { get; set; } = "Active";
        /// <summary>Why the order was voided or removed; null for active and legacy orders.</summary>
        public string   StatusReason    { get; set; }
        /// <summary>When the status last changed ("yyyy-MM-dd HH:mm:ss" local time); null if never.</summary>
        public string   StatusChangedAt { get; set; }
        public List<OrderLineRecord> Lines { get; set; } = new List<OrderLineRecord>();
    }

    public class OrderLineRecord
    {
        public string  Item     { get; set; }
        public int     Quantity { get; set; }
        public decimal Price    { get; set; }
        public string  Notes    { get; set; } = string.Empty;
    }
}
