using System.Collections.Generic;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    public interface IMoneyTruthService
    {
        OrderTotals Calculate(IEnumerable<OrderItem> items, decimal discountRate = 0m);
        OrderTotals Calculate(decimal subtotal, decimal discountAmount);
    }

    public sealed class OrderTotals
    {
        public decimal Subtotal { get; }
        public decimal Discount { get; }
        public decimal Net      { get; }
        public decimal Gst      { get; }
        public decimal Total    { get; }

        internal OrderTotals(decimal subtotal, decimal discount, decimal net, decimal gst, decimal total)
        {
            Subtotal = subtotal;
            Discount = discount;
            Net      = net;
            Gst      = gst;
            Total    = total;
        }
    }
}
