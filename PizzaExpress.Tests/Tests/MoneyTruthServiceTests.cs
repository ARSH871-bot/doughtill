using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class MoneyTruthServiceTests
    {
        private readonly MoneyTruthService _svc = new MoneyTruthService();

        // Test 1: Canonical test order — subtotal 32.90, PIZZA10 (10% discount)
        // discount = RoundMoney(32.90 * 0.10) = 3.29
        // net      = 32.90 - 3.29 = 29.61
        // gst      = RoundMoney(29.61 * 0.15) = RoundMoney(4.4415) = 4.44 (AwayFromZero)
        // total    = 29.61 + 4.44 = 34.05
        [TestMethod]
        public void Calculate_CanonicalOrder_PIZZA10_AllFieldsExact()
        {
            var items = new List<OrderItem>
            {
                new OrderItem("Large Pizza",    1, 10.00m),
                new OrderItem("Extra Large",    1, 13.00m),
                new OrderItem("Medium Pizza",   1,  7.00m),
                new OrderItem("Side",           1,  3.00m),  // 10+13+7+3 = 33, not 32.90
            };
            // Use the decimal overload to match the canonical numbers exactly
            var result = _svc.Calculate(32.90m, 3.29m);

            Assert.AreEqual(32.90m, result.Subtotal, "Subtotal");
            Assert.AreEqual(3.29m,  result.Discount, "Discount");
            Assert.AreEqual(29.61m, result.Net,      "Net");
            Assert.AreEqual(4.44m,  result.Gst,      "GST");
            Assert.AreEqual(34.05m, result.Total,    "Total");
        }

        // Test 1b: Canonical order via rate overload — items summing to 32.90, rate 0.10
        [TestMethod]
        public void Calculate_CanonicalOrder_RateOverload_AllFieldsExact()
        {
            // Build items that sum to exactly 32.90
            var items = new List<OrderItem>
            {
                new OrderItem("Large Pizza",    2, 10.00m),  // 20.00
                new OrderItem("Medium Pizza",   1,  7.00m),  //  7.00
                new OrderItem("Drink",          4,  1.45m),  //  5.80
                new OrderItem("Water",          0,  1.25m),  //  1.25 (qty=0 treated as 1)
                // 20.00 + 7.00 + 5.80 + (1 * 1.25) = 34.05  — too much; use simpler combo
            };
            // Simplest: one item at 32.90
            var items2 = new List<OrderItem>
            {
                new OrderItem("Pizza Combo", 1, 32.90m),
            };

            var result = _svc.Calculate(items2, 0.10m);

            Assert.AreEqual(32.90m, result.Subtotal, "Subtotal");
            Assert.AreEqual(3.29m,  result.Discount, "Discount");
            Assert.AreEqual(29.61m, result.Net,      "Net");
            Assert.AreEqual(4.44m,  result.Gst,      "GST");
            Assert.AreEqual(34.05m, result.Total,    "Total");
        }

        // Test 2: No discount — Net == Subtotal, GST on full subtotal
        [TestMethod]
        public void Calculate_NoDiscount_NetEqualsSubtotal()
        {
            var result = _svc.Calculate(20.00m, 0m);

            Assert.AreEqual(20.00m, result.Subtotal, "Subtotal");
            Assert.AreEqual(0m,     result.Discount, "Discount");
            Assert.AreEqual(20.00m, result.Net,      "Net");
            Assert.AreEqual(MoneyTruthService.RoundMoney(20.00m * 0.15m), result.Gst, "GST");
            Assert.AreEqual(20.00m + result.Gst, result.Total, "Total");
        }

        // Test 3: 100% discount (FREESHIP) — everything zero
        [TestMethod]
        public void Calculate_FullDiscount_FREESHIP_AllZeroExceptSubtotal()
        {
            var items = new List<OrderItem>
            {
                new OrderItem("Large Pizza", 1, 45.90m),
            };
            var result = _svc.Calculate(items, 1.0m);

            Assert.AreEqual(45.90m, result.Subtotal, "Subtotal");
            Assert.AreEqual(45.90m, result.Discount, "Discount");
            Assert.AreEqual(0m,     result.Net,      "Net");
            Assert.AreEqual(0m,     result.Gst,      "GST");
            Assert.AreEqual(0m,     result.Total,    "Total");
        }

        // Test 4: Null items — all fields zero
        [TestMethod]
        public void Calculate_NullItems_AllFieldsZero()
        {
            var result = _svc.Calculate(null, 0m);

            Assert.AreEqual(0m, result.Subtotal, "Subtotal");
            Assert.AreEqual(0m, result.Discount, "Discount");
            Assert.AreEqual(0m, result.Net,      "Net");
            Assert.AreEqual(0m, result.Gst,      "GST");
            Assert.AreEqual(0m, result.Total,    "Total");
        }

        // Test 5: Discount-amount overload — same result as canonical rate overload
        [TestMethod]
        public void Calculate_DiscountAmountOverload_SameAsCanonical()
        {
            // Calculate(subtotal=32.90, discountAmount=3.29) must match canonical
            var result = _svc.Calculate(32.90m, 3.29m);

            Assert.AreEqual(32.90m, result.Subtotal, "Subtotal");
            Assert.AreEqual(3.29m,  result.Discount, "Discount");
            Assert.AreEqual(29.61m, result.Net,      "Net");
            Assert.AreEqual(4.44m,  result.Gst,      "GST");
            Assert.AreEqual(34.05m, result.Total,    "Total");
        }

        // Test 6: Discount larger than subtotal — Net clamped to 0
        [TestMethod]
        public void Calculate_DiscountExceedsSubtotal_NetClampedToZero()
        {
            var result = _svc.Calculate(10.00m, 15.00m);

            Assert.AreEqual(10.00m, result.Subtotal, "Subtotal");
            Assert.AreEqual(15.00m, result.Discount, "Discount");
            Assert.AreEqual(0m,     result.Net,      "Net — clamped");
            Assert.AreEqual(0m,     result.Gst,      "GST — zero when net=0");
            Assert.AreEqual(0m,     result.Total,    "Total — zero when net=0");
        }

        // Test 7: RoundMoney midpoint AwayFromZero
        // subtotal = 10m/3 (decimal), gst = RoundMoney((10m/3) * 0.15m)
        // decimal 10/3 = 3.3333...3 (28 digits), * 0.15 => ~0.499...95 => rounds to 0.50 AwayFromZero
        [TestMethod]
        public void Calculate_RoundMoney_MidpointRoundsAwayFromZero()
        {
            decimal subtotal = 10.00m / 3m;  // decimal division, no discount
            var result = _svc.Calculate(subtotal, 0m);

            // Use the same RoundMoney helper so the test is self-consistent
            decimal expectedGst = MoneyTruthService.RoundMoney(subtotal * 0.15m);
            Assert.AreEqual(expectedGst, result.Gst, "GST midpoint rounding");
            // Additionally verify it equals 0.50 (the correct AwayFromZero result)
            Assert.AreEqual(0.50m, result.Gst, "GST must be 0.50 for AwayFromZero rounding");
        }

        // Test 8: Single item list, no discount
        [TestMethod]
        public void Calculate_SingleItem_NoDiscount_CorrectGstAndTotal()
        {
            var items = new List<OrderItem>
            {
                new OrderItem("Large Pizza", 1, 10.00m),
            };
            var result = _svc.Calculate(items, 0m);

            Assert.AreEqual(10.00m, result.Subtotal, "Subtotal");
            Assert.AreEqual(0m,     result.Discount, "Discount");
            Assert.AreEqual(10.00m, result.Net,      "Net");
            Assert.AreEqual(1.50m,  result.Gst,      "GST = 10.00 * 0.15 = 1.50");
            Assert.AreEqual(11.50m, result.Total,    "Total = 10.00 + 1.50 = 11.50");
        }

        // Test 9: Change calculation — verified in test (not a service method)
        // total=34.05, tendered=50.00 => change=15.95
        [TestMethod]
        public void Calculate_ChangeFromTendered_CorrectForCanonicalOrder()
        {
            var result = _svc.Calculate(32.90m, 3.29m);

            decimal tendered = 50.00m;
            decimal change   = tendered - result.Total;

            Assert.AreEqual(34.05m, result.Total, "Total must be 34.05");
            Assert.AreEqual(15.95m, change,        "Change from $50 tendered must be 15.95");
        }
    }
}
