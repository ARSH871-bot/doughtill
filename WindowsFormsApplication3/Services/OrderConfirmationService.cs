using System;
using System.Collections.Generic;
using System.Linq;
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

            var totals = new MoneyTruthService().Calculate(list, 0m);
            return OrderConfirmationResult.Succeeded(totals.Subtotal, totals.Gst, totals.Total);
        }
    }
}
