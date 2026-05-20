using System;
using System.Collections.Generic;
using System.Linq;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    public sealed class OrderConfirmationService : IOrderConfirmationService
    {
        private readonly IOrderValidator _validator;

        public OrderConfirmationService(IOrderValidator validator)
        {
            _validator = validator ?? throw new ArgumentNullException("validator");
        }

        public OrderConfirmationResult Confirm(IEnumerable<OrderItem> items)
        {
            var list   = new List<OrderItem>(items ?? Enumerable.Empty<OrderItem>());
            var result = _validator.ValidateOrder(list);
            if (!result.IsValid)
                return OrderConfirmationResult.Failed(result.ErrorMessage);

            decimal subtotal = ComputeSubtotal(list);
            decimal tax      = Math.Round(subtotal * AppConfig.TaxRate, 2);
            return OrderConfirmationResult.Succeeded(subtotal, tax, subtotal + tax);
        }

        private static decimal ComputeSubtotal(List<OrderItem> items)
        {
            decimal sum = 0m;
            foreach (var item in items)
                sum += item.TotalPrice;
            return sum;
        }
    }
}
