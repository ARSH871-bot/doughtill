using System;
using System.Collections.Generic;
using System.Linq;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Services;

namespace WindowsFormsApplication3.Models
{
    /// <summary>
    /// Represents a customer's complete order including all items, delivery details,
    /// payment information, and computed financial totals.
    /// </summary>
    public class Order
    {
        /// <summary>Persisted order ID; null until the order has been saved.</summary>
        public string          OrderId     { get; set; }
        public List<OrderItem> Items       { get; }      = new List<OrderItem>();
        public Customer        Customer    { get; set; } = new Customer();
        public string          PaymentMethod    { get; set; }
        public string          PaymentReference { get; set; }
        public decimal         Discount    { get; set; }
        public string          DiscountDescription { get; set; }
        public int             DeliveryMinutes { get; set; } = AppConfig.DeliveryMinutes;
        public decimal         AmountPaid  { get; set; }
        public DateTime        OrderDate   { get; set; } = DateTime.Now;

        public decimal Subtotal => Items.Sum(i => i.TotalPrice);
        public decimal Net      => Math.Max(Subtotal - Discount, 0m);
        public decimal Tax      => MoneyTruthService.RoundMoney(Net * AppConfig.TaxRate);
        public decimal Total    => Net + Tax;
        public decimal AmountDue => Total;
        public decimal Change   => AmountPaid - AmountDue;
    }
}
