using System.Collections.Generic;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    public interface IOrderConfirmationService
    {
        OrderConfirmationResult Confirm(IEnumerable<OrderItem> items);
    }

    public sealed class OrderConfirmationResult
    {
        public bool    IsValid      { get; private set; }
        public string  ErrorMessage { get; private set; }
        public decimal Subtotal     { get; private set; }
        public decimal Tax          { get; private set; }
        public decimal TotalDue     { get; private set; }

        private OrderConfirmationResult() { }

        public static OrderConfirmationResult Failed(string errorMessage)
            => new OrderConfirmationResult { IsValid = false, ErrorMessage = errorMessage };

        public static OrderConfirmationResult Succeeded(decimal subtotal, decimal tax, decimal totalDue)
            => new OrderConfirmationResult
            {
                IsValid  = true,
                Subtotal = subtotal,
                Tax      = tax,
                TotalDue = totalDue,
            };
    }
}
