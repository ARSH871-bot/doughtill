using System;
using System.Collections.Generic;
using System.Linq;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    public sealed class MoneyTruthService : IMoneyTruthService
    {
        public OrderTotals Calculate(IEnumerable<OrderItem> items, decimal discountRate = 0m)
        {
            decimal subtotal = items == null ? 0m : items.Sum(i => i.TotalPrice);
            decimal discount = RoundMoney(subtotal * discountRate);
            return Calculate(subtotal, discount);
        }

        public OrderTotals Calculate(decimal subtotal, decimal discountAmount)
        {
            decimal net   = Math.Max(subtotal - discountAmount, 0m);
            decimal gst   = RoundMoney(net * AppConfig.TaxRate);
            decimal total = net + gst;
            return new OrderTotals(subtotal, discountAmount, net, gst, total);
        }

        public static decimal RoundMoney(decimal value)
            => Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
