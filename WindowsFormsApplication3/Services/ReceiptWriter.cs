using System;
using System.IO;
using System.Linq;
using System.Text;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Builds and saves order receipts, headed with the shop's details.
    /// Depends only on domain models — no UI or WinForms references.
    /// </summary>
    public class ReceiptWriter : IReceiptWriter
    {
        private const int HeaderWidth = 40;
        private static readonly string Rule = new string('=', HeaderWidth);

        private readonly ShopDetails _shop;

        /// <summary>Receipts headed with the default shop details.</summary>
        public ReceiptWriter() : this(ShopDetails.Default) { }

        /// <summary>Receipts headed with <paramref name="shop"/> (name, address, phone, GST number).</summary>
        public ReceiptWriter(ShopDetails shop)
        {
            _shop = shop ?? ShopDetails.Default;
        }

        public string Build(Order order)
        {
            var sb = new StringBuilder();
            AppendHeader(sb);
            sb.AppendLine($"Date: {order.OrderDate:yyyy-MM-dd HH:mm:ss}");
            if (!string.IsNullOrWhiteSpace(order.OrderId))
                sb.AppendLine($"Order ID:    {order.OrderId}");
            sb.AppendLine();

            sb.AppendLine("CUSTOMER INFORMATION");
            sb.AppendLine($"Name:        {order.Customer.FullName}");
            sb.AppendLine($"Address:     {order.Customer.Address}");
            sb.AppendLine($"City:        {order.Customer.City}");
            sb.AppendLine($"Region:      {order.Customer.Region}");
            sb.AppendLine($"Postal Code: {order.Customer.PostalCode}");
            sb.AppendLine($"Contact No:  {order.Customer.ContactNo}");
            sb.AppendLine();

            AppendItemsHeader(sb);
            foreach (var item in order.Items)
                AppendItem(sb, item.Name, item.Quantity, item.TotalPrice, item.Notes);

            // Canonical money order: Subtotal -> Discount -> Net -> GST -> Total.
            AppendTotals(sb, order.Subtotal, order.Discount, order.DiscountDescription, order.Net, order.Tax, order.AmountDue);

            sb.AppendLine("PAYMENT");
            sb.AppendLine($"Method:      {order.PaymentMethod}");
            if (!string.IsNullOrWhiteSpace(order.PaymentReference))
                sb.AppendLine($"Reference:   {order.PaymentReference}");
            sb.AppendLine($"Amount Paid: {order.AmountPaid:C2}");
            sb.AppendLine($"Change:      {order.Change:C2}");
            sb.AppendLine();

            sb.AppendLine(Rule);
            sb.AppendLine($" Thank you for ordering at {_shop.Name}!");
            sb.AppendLine($" Delivery in approx. {order.DeliveryMinutes} minutes.");
            sb.AppendLine(Rule);

            return sb.ToString();
        }

        /// <summary>
        /// Rebuilds a receipt from a saved order (Order History reprint). Marked REPRINT, or
        /// VOIDED / REMOVED with the reason; money lines are the stored canonical values.
        /// Amount paid and change are not stored, so they are not shown.
        /// </summary>
        public string BuildReprint(OrderRecord record)
        {
            if (record == null) throw new ArgumentNullException("record");

            var sb = new StringBuilder();
            AppendHeader(sb);

            string status = record.Status ?? OrderStatuses.Active;
            if (string.Equals(status, OrderStatuses.Voided, StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("*** VOIDED - NOT A VALID RECEIPT ***");
            else if (string.Equals(status, OrderStatuses.Removed, StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("*** REMOVED FROM HISTORY ***");
            else
                sb.AppendLine("*** REPRINT ***");
            if (!string.IsNullOrWhiteSpace(record.StatusReason))
                sb.AppendLine($"Reason: {record.StatusReason}");

            sb.AppendLine($"Date: {record.OrderDate:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Order ID:    {record.Id}");
            sb.AppendLine();

            sb.AppendLine("CUSTOMER INFORMATION");
            sb.AppendLine($"Name:        {record.CustomerName}");
            sb.AppendLine($"Address:     {record.Address}");
            sb.AppendLine($"City:        {record.City}");
            sb.AppendLine($"Region:      {record.Region}");
            sb.AppendLine($"Postal Code: {record.PostalCode}");
            sb.AppendLine();

            AppendItemsHeader(sb);
            foreach (var line in record.Lines)
                AppendItem(sb, line.Item, line.Quantity, line.Price, line.Notes);

            decimal net = Math.Max(record.Subtotal - record.Discount, 0m);
            AppendTotals(sb, record.Subtotal, record.Discount, record.DiscountDescription, net, record.Tax, record.Total);

            sb.AppendLine("PAYMENT");
            sb.AppendLine($"Method:      {record.PaymentMethod}");
            if (!string.IsNullOrWhiteSpace(record.PaymentReference))
                sb.AppendLine($"Reference:   {record.PaymentReference}");
            sb.AppendLine();
            sb.AppendLine(Rule);
            sb.AppendLine($" {_shop.Name}");
            sb.AppendLine(Rule);

            return sb.ToString();
        }

        public void SaveToFile(Order order, string filePath)
        {
            File.WriteAllText(filePath, Build(order));
        }

        private void AppendHeader(StringBuilder sb)
        {
            sb.AppendLine(Rule);
            sb.AppendLine(Centre(_shop.Name.ToUpperInvariant()));

            string contact = string.Join("  ", new[] { _shop.Address, _shop.Phone }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            if (contact.Length > 0)
                sb.AppendLine(Centre(contact));
            if (!string.IsNullOrWhiteSpace(_shop.GstNumber))
                sb.AppendLine(Centre("GST No: " + _shop.GstNumber));

            sb.AppendLine(Rule);
        }

        private static void AppendItemsHeader(StringBuilder sb)
        {
            sb.AppendLine("ORDER SUMMARY");
            sb.AppendLine(string.Format("{0,-38} {1,5} {2,10}", "Item", "Qty", $"Price {AppConfig.CurrencyCode}"));
            sb.AppendLine(new string('-', 55));
        }

        private static void AppendItem(StringBuilder sb, string name, int quantity, decimal lineTotal, string notes)
        {
            sb.AppendLine(string.Format("{0,-38} {1,5} {2,10}",
                name,
                quantity > 0 ? quantity.ToString() : string.Empty,
                lineTotal.ToString("F2")));

            if (!string.IsNullOrWhiteSpace(notes))
                sb.AppendLine("    - " + notes);
        }

        private static void AppendTotals(StringBuilder sb, decimal subtotal, decimal discount, string discountDescription,
                                         decimal net, decimal tax, decimal total)
        {
            sb.AppendLine(new string('-', 55));
            sb.AppendLine(string.Format("{0,-44} {1,10}", "Subtotal:", subtotal.ToString("C2")));
            if (discount > 0)
            {
                string label = string.IsNullOrWhiteSpace(discountDescription)
                    ? "Discount:"
                    : $"Discount ({discountDescription}):";
                sb.AppendLine(string.Format("{0,-44} {1,10}", label, "-" + discount.ToString("C2")));
                sb.AppendLine(string.Format("{0,-44} {1,10}", "Net:", net.ToString("C2")));
            }
            sb.AppendLine(string.Format("{0,-44} {1,10}", $"{AppConfig.TaxLabel} ({AppConfig.TaxRate:P0}):", tax.ToString("C2")));
            sb.AppendLine(string.Format("{0,-44} {1,10}", "Total Due:", total.ToString("C2")));
            sb.AppendLine();
        }

        private static string Centre(string text)
        {
            int pad = Math.Max(0, (HeaderWidth - text.Length) / 2);
            return new string(' ', pad) + text;
        }
    }
}
