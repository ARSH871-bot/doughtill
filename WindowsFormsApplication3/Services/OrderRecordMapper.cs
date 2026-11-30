using System;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// The single mapping from a completed <see cref="Order"/> to its persisted
    /// <see cref="OrderRecord"/>, plus order-ID generation. Every record builder
    /// delegates here so money/notes fields cannot drift between code paths.
    /// </summary>
    public static class OrderRecordMapper
    {
        private const int MaxIdAttempts = 100;

        /// <summary>A new 8-character uppercase hex order ID (format unchanged since v1).</summary>
        public static string NewId()
            => Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();

        /// <summary>
        /// A new order ID for which <paramref name="isTaken"/> returns false, so a new
        /// order can never overwrite an existing one. Null predicate = no check.
        /// </summary>
        public static string NewUniqueId(Func<string, bool> isTaken)
        {
            for (int attempt = 0; attempt < MaxIdAttempts; attempt++)
            {
                string id = NewId();
                if (isTaken == null || !isTaken(id))
                    return id;
            }

            throw new InvalidOperationException("Could not generate a unique order ID.");
        }

        /// <summary>Maps <paramref name="order"/> to a persistable record with the given ID.</summary>
        public static OrderRecord ToRecord(Order order, string id)
        {
            if (order == null) throw new ArgumentNullException("order");

            var record = new OrderRecord
            {
                Id                  = id,
                OrderDate           = order.OrderDate,
                CustomerName        = order.Customer.FullName,
                Address             = order.Customer.Address,
                City                = order.Customer.City,
                Region              = order.Customer.Region,
                PostalCode          = order.Customer.PostalCode,
                PaymentMethod       = order.PaymentMethod,
                PaymentReference    = order.PaymentReference,
                Subtotal            = order.Subtotal,
                Tax                 = order.Tax,
                Total               = order.AmountDue,
                Discount            = order.Discount,
                DiscountDescription = order.DiscountDescription,
                Status              = "Active",
            };

            foreach (var item in order.Items)
            {
                record.Lines.Add(new OrderLineRecord
                {
                    Item     = item.Name,
                    Quantity = item.Quantity,
                    Price    = item.TotalPrice,
                    Notes    = item.Notes ?? string.Empty,
                });
            }

            return record;
        }
    }
}
