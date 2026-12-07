using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests
{
    [TestClass]
    public class ReceiptWriterTests
    {
        private readonly ReceiptWriter _writer = new ReceiptWriter();

        private Order BuildSampleOrder()
        {
            var order = new Order
            {
                Customer = new Customer
                {
                    FirstName  = "Jane",
                    LastName   = "Doe",
                    Address    = "1 Queen St",
                    City       = "Auckland",
                    Region     = "Auckland",
                    PostalCode = "1010",
                    ContactNo  = "0211234567",
                },
                PaymentMethod = "Cash",
                AmountPaid    = 20.00m,
                OrderDate     = new DateTime(2026, 3, 24, 12, 0, 0),
            };
            order.Items.Add(new OrderItem("Normal Crust Small Pizza", 1, 4.00m));
            order.Items.Add(new OrderItem("  Pepperoni Toppings",     1, 0.75m));
            order.Items.Add(new OrderItem("Coke - Can",               2, 2.90m));
            return order;
        }

        [TestMethod]
        public void Build_ItemWithNotes_PrintsIndentedNoteLineUnderItem()
        {
            var order = BuildSampleOrder();
            order.Items.Clear();
            order.Items.Add(new OrderItem("Large Pizza", 1, 10m) { Notes = "No onion, Extra hot" });

            string receipt = _writer.Build(order);

            StringAssert.Contains(receipt, "    - No onion, Extra hot");
        }

        [TestMethod]
        public void Build_ItemWithoutNotes_HasNoNoteLine()
        {
            var order = BuildSampleOrder();
            order.Items.Clear();
            order.Items.Add(new OrderItem("Large Pizza", 1, 10m));

            string receipt = _writer.Build(order);

            Assert.IsFalse(receipt.Contains("    - "), "No note line expected when notes are empty.");
        }

        [TestMethod]
        public void Build_ContainsStoreName()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "PIZZA EXPRESS");

        [TestMethod]
        public void Build_ContainsCustomerName()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "Jane Doe");

        [TestMethod]
        public void Build_ContainsAddress()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "1 Queen St");

        [TestMethod]
        public void Build_ContainsPostalCode()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "1010");

        [TestMethod]
        public void Build_ContainsOrderDate()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "2026-03-24");

        [TestMethod]
        public void Build_ContainsPizzaItem()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "Normal Crust Small Pizza");

        [TestMethod]
        public void Build_ContainsGstLabel()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "GST");

        [TestMethod]
        public void Build_ContainsCurrencyCode()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "NZD");

        [TestMethod]
        public void Build_ContainsPaymentMethod()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "Cash");

        [TestMethod]
        public void Build_ContainsThankyouMessage()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "Thank you");

        [TestMethod]
        public void Build_NonNullAndNonEmpty()
        {
            string receipt = _writer.Build(BuildSampleOrder());
            Assert.IsNotNull(receipt);
            Assert.IsTrue(receipt.Length > 0);
        }

        [TestMethod]
        public void Build_ContainsSubtotalLine()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "Subtotal:");

        [TestMethod]
        public void Build_ContainsChangeLine()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "Change:");

        [TestMethod]
        public void Build_ContainsContactNo()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "0211234567");

        [TestMethod]
        public void Build_ContainsRegion()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "Auckland");

        [TestMethod]
        public void Build_ContainsDeliveryTime()
            => StringAssert.Contains(_writer.Build(BuildSampleOrder()), "30");

        [TestMethod]
        public void Build_WithDiscount_IncludesDiscountLineAndDiscountedTotal()
        {
            var order = BuildSampleOrder();
            order.Discount = 2.00m;
            order.DiscountDescription = "PROMO10";

            string receipt = _writer.Build(order);

            StringAssert.Contains(receipt, "Discount (PROMO10):");
            StringAssert.Contains(receipt, order.AmountDue.ToString("C2"));
        }

        [TestMethod]
        public void Build_WithDiscount_LinesInCanonicalOrder()
        {
            // Canonical money order: Subtotal -> Discount -> Net -> GST -> Total.
            var order = BuildSampleOrder();
            order.Discount = 2.00m;
            order.DiscountDescription = "PROMO10";

            string receipt = _writer.Build(order);

            int subtotal = receipt.IndexOf("Subtotal:", StringComparison.Ordinal);
            int discount = receipt.IndexOf("Discount (PROMO10):", StringComparison.Ordinal);
            int net      = receipt.IndexOf("Net:", StringComparison.Ordinal);
            int gst      = receipt.IndexOf("GST", StringComparison.Ordinal);
            int total    = receipt.IndexOf("Total Due:", StringComparison.Ordinal);

            Assert.IsTrue(subtotal >= 0, "Subtotal line missing");
            Assert.IsTrue(discount >= 0, "Discount line missing");
            Assert.IsTrue(net >= 0, "Net line missing");
            Assert.IsTrue(gst >= 0, "GST line missing");
            Assert.IsTrue(total >= 0, "Total Due line missing");

            Assert.IsTrue(subtotal < discount, "Subtotal must precede Discount");
            Assert.IsTrue(discount < net, "Discount must precede Net");
            Assert.IsTrue(net < gst, "Net must precede GST");
            Assert.IsTrue(gst < total, "GST must precede Total Due");
        }

        [TestMethod]
        public void Build_WithDiscount_NetEqualsSubtotalMinusDiscount()
        {
            var order = BuildSampleOrder();
            order.Discount = 2.00m;
            order.DiscountDescription = "PROMO10";

            string receipt = _writer.Build(order);

            StringAssert.Contains(receipt, order.Net.ToString("C2"));
        }

        [TestMethod]
        public void Build_WithoutDiscount_OmitsDiscountAndNetLines()
        {
            string receipt = _writer.Build(BuildSampleOrder());

            Assert.IsFalse(receipt.Contains("Discount"), "No discount line expected when discount is zero");
            Assert.IsFalse(receipt.Contains("Net:"), "No net line expected when discount is zero");
        }

        [TestMethod]
        public void Build_UsesOrderDeliveryMinutes()
        {
            var order = BuildSampleOrder();
            order.DeliveryMinutes = 45;

            string receipt = _writer.Build(order);

            StringAssert.Contains(receipt, "45");
        }

        [TestMethod]
        public void SaveToFile_WritesContentToDisk()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                _writer.SaveToFile(BuildSampleOrder(), path);
                string content = System.IO.File.ReadAllText(path);
                StringAssert.Contains(content, "PIZZA EXPRESS");
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        // Regression: BuildOrderForReceipt stores line totals in the ListView price column.
        // Unit price must be back-calculated as lineTotal / max(qty,1) before constructing
        // OrderItem, otherwise TotalPrice = unitPrice × qty double-counts quantity.
        [TestMethod]
        public void Build_MultiQtyDrink_SubtotalNotDoubledByQuantity()
        {
            // Coke x2 @ $1.45/can → line total $2.90 → unit price must be $1.45
            var order = new Order
            {
                Customer      = new Customer { FirstName = "Test", LastName = "User",
                    Region = "Auckland", PostalCode = "1010" },
                PaymentMethod = "Cash",
                AmountPaid    = 50.00m,
            };
            order.Items.Add(new OrderItem("Coke - Can", 2, 1.45m));   // correct unit price
            string receipt = _writer.Build(order);

            // Subtotal = 2 × $1.45 = $2.90 (not $5.80 which was the bug)
            StringAssert.Contains(receipt, "2.90");
        }

        [TestMethod]
        public void Build_MultiQtyDrink_DoesNotDoubleCount()
        {
            // If the buggy price ($2.90 line total used as unit price) were passed in,
            // TotalPrice would be $5.80 — verify the receipt does NOT contain 5.80
            // when the correct unit price $1.45 is supplied.
            var order = new Order
            {
                Customer      = new Customer { FirstName = "Test", LastName = "User",
                    Region = "Auckland", PostalCode = "1010" },
                PaymentMethod = "Cash",
                AmountPaid    = 50.00m,
            };
            order.Items.Add(new OrderItem("Coke - Can", 2, 1.45m));
            string receipt = _writer.Build(order);

            Assert.IsFalse(receipt.Contains("5.80"),
                "Subtotal should be $2.90 (unit $1.45 × qty 2), not $5.80 (line-total double-counted).");
        }

        // ── v2.80: shop details in the header, reprint from a saved order ─────

        private static readonly ShopDetails Luigis = new ShopDetails
        {
            Name = "Luigi's Pizza", Address = "12 Queen St, Auckland", Phone = "0800 123 456", GstNumber = "123-456-789",
        };

        private static OrderRecord SavedRecord(string status = "Active", string reason = null)
        {
            var record = new OrderRecord
            {
                Id = "AB12CD34", OrderDate = new DateTime(2026, 5, 1, 18, 30, 0), CustomerName = "Jane Doe",
                Address = "1 Queen St", City = "Auckland", Region = "Auckland", PostalCode = "1010",
                PaymentMethod = "Credit Card", PaymentReference = "****1234",
                Subtotal = 20.00m, Discount = 2.00m, DiscountDescription = "PIZZA10", Tax = 2.70m, Total = 20.70m,
                Status = status, StatusReason = reason,
            };
            record.Lines.Add(new OrderLineRecord { Item = "Normal Crust Large Pizza", Quantity = 2, Price = 20.00m, Notes = "Well done" });
            return record;
        }

        [TestMethod]
        public void Build_PrintsShopNameAddressPhoneAndGst()
        {
            string receipt = new ReceiptWriter(Luigis).Build(BuildSampleOrder());

            StringAssert.Contains(receipt, "LUIGI'S PIZZA");
            StringAssert.Contains(receipt, "12 Queen St, Auckland");
            StringAssert.Contains(receipt, "0800 123 456");
            StringAssert.Contains(receipt, "GST No: 123-456-789");
        }

        [TestMethod]
        public void Build_DefaultShop_KeepsLegacyHeaderWithoutGstLine()
        {
            string receipt = new ReceiptWriter().Build(BuildSampleOrder());

            StringAssert.Contains(receipt, "PIZZA EXPRESS NEW ZEALAND");
            Assert.IsFalse(receipt.Contains("GST No:"), "No GST line until the owner enters a GST number.");
        }

        [TestMethod]
        public void BuildReprint_MarksReprintAndOrderId()
        {
            string reprint = new ReceiptWriter(Luigis).BuildReprint(SavedRecord());

            StringAssert.Contains(reprint, "*** REPRINT ***");
            StringAssert.Contains(reprint, "Order ID:    AB12CD34");
            StringAssert.Contains(reprint, "Normal Crust Large Pizza");
            StringAssert.Contains(reprint, "    - Well done");
            StringAssert.Contains(reprint, "Reference:   ****1234");
            StringAssert.Contains(reprint, "GST No: 123-456-789");
        }

        [TestMethod]
        public void BuildReprint_VoidedOrder_MarksVoidedWithReason()
        {
            string reprint = new ReceiptWriter(Luigis).BuildReprint(SavedRecord("Voided", "Customer cancelled"));

            StringAssert.Contains(reprint, "*** VOIDED - NOT A VALID RECEIPT ***");
            StringAssert.Contains(reprint, "Reason: Customer cancelled");
            Assert.IsFalse(reprint.Contains("*** REPRINT ***"));
        }

        [TestMethod]
        public void BuildReprint_WithDiscount_ShowsCanonicalMoneyLines()
        {
            string reprint = new ReceiptWriter().BuildReprint(SavedRecord());

            StringAssert.Contains(reprint, "Subtotal:");
            StringAssert.Contains(reprint, "Discount (PIZZA10):");
            StringAssert.Contains(reprint, "-" + 2.00m.ToString("C2"));
            StringAssert.Contains(reprint, "Net:");
            StringAssert.Contains(reprint, 18.00m.ToString("C2"));
            StringAssert.Contains(reprint, 2.70m.ToString("C2"));
            StringAssert.Contains(reprint, 20.70m.ToString("C2"));
        }

        [TestMethod]
        public void ShopDetails_FromSettings_BlankNameFallsBackToDefault()
        {
            var settings = NSubstitute.Substitute.For<ISettingsRepository>();
            settings.Get("ShopName", Arg.Any<string>()).Returns("  ");
            settings.Get("GstNumber", Arg.Any<string>()).Returns("12-345-678");

            var shop = ShopDetails.FromSettings(settings);

            Assert.AreEqual(ShopDetails.DefaultName, shop.Name);
            Assert.AreEqual("12-345-678", shop.GstNumber);
            Assert.AreEqual(ShopDetails.DefaultName, ShopDetails.FromSettings(null).Name);
        }

        [TestMethod]
        public void Build_WithOrderId_PrintsOrderIdLine()
        {
            var order = BuildSampleOrder();
            order.OrderId = "AB12CD34";

            string receipt = _writer.Build(order);

            StringAssert.Contains(receipt, "Order ID:    AB12CD34");
        }

        [TestMethod]
        public void Build_WithoutOrderId_OmitsOrderIdLine()
        {
            string receipt = _writer.Build(BuildSampleOrder());

            Assert.IsFalse(receipt.Contains("Order ID:"), "No Order ID line before the order is saved.");
        }
    }
}
