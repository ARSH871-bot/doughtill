using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Models;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class ReportExportTests
    {
        private static readonly CultureInfo NZD = new CultureInfo("en-NZ");

        // ── Helpers ───────────────────────────────────────────────────────────

        private static OrderSummary MakeSummary(int orders = 5, decimal revenue = 200m, decimal? gst = null)
            => new OrderSummary
            {
                TotalOrders      = orders,
                TotalRevenue     = revenue,
                AverageOrderValue = orders > 0 ? revenue / orders : 0m,
                TotalGst         = gst ?? Math.Round(revenue - revenue / 1.15m, 2),
            };

        // ── v2.77: GST from stored tax, machine-readable CSV money, safe CSV text ──

        [TestMethod]
        public void BuildZReportText_UsesSummaryTotalGst()
        {
            // Back-calculating 100 / 1.15 would give 13.04; the stored sum is the truth.
            string text = EndOfDayForm.BuildZReportText(new DateTime(2026, 5, 11), MakeSummary(4, 100m, 12.99m),
                MakePayments(), MakeTopItems(), new DateTime(2026, 5, 11, 22, 0, 0));
            StringAssert.Contains(text, "12.99");
            Assert.IsFalse(text.Contains("13.04"));
        }

        // ── v2.81: voids, discounts and cash-up on the Z-report ──────────────

        private static readonly StatusSummary SampleStatus = new StatusSummary { VoidedCount = 2, VoidedValue = 23.00m, RemovedCount = 1 };
        private static readonly List<DiscountLine> SampleDiscounts = new List<DiscountLine>
        {
            new DiscountLine { Code = "PIZZA10", Orders = 2, Total = 3.00m },
        };
        private static readonly CashUp SampleCashUp = new CashUp
        {
            Day = new DateTime(2026, 12, 7), OpeningFloat = 100m, CashSales = 312.50m, CountedCash = 410.50m,
        };

        [TestMethod]
        public void BuildZReportText_IncludesVoidsDiscountsAndCashUp()
        {
            string text = EndOfDayForm.BuildZReportText(new DateTime(2026, 12, 7), MakeSummary(), MakePayments(), MakeTopItems(),
                new DateTime(2026, 12, 7, 22, 0, 0), SampleStatus, SampleDiscounts, SampleCashUp);

            StringAssert.Contains(text, "VOIDS & DISCOUNTS");
            StringAssert.Contains(text, "Voided orders");
            StringAssert.Contains(text, 23.00m.ToString("C2"));
            StringAssert.Contains(text, "Removed orders");
            StringAssert.Contains(text, "PIZZA10");
            StringAssert.Contains(text, "-" + 3.00m.ToString("C2"));
            StringAssert.Contains(text, "CASH-UP");
            StringAssert.Contains(text, "Expected in drawer");
            StringAssert.Contains(text, 412.50m.ToString("C2"));
            StringAssert.Contains(text, "Short " + 2.00m.ToString("C2"));
        }

        [TestMethod]
        public void BuildZReportText_NoCashUp_SaysNotCounted()
        {
            string text = EndOfDayForm.BuildZReportText(new DateTime(2026, 12, 7), MakeSummary(), MakePayments(), MakeTopItems(),
                new DateTime(2026, 12, 7, 22, 0, 0), SampleStatus, SampleDiscounts, null);

            StringAssert.Contains(text, "Cash not counted");
        }

        [TestMethod]
        public void BuildZReportCsv_IncludesStatusDiscountAndCashUpSections()
        {
            string csv = EndOfDayForm.BuildZReportCsv(new DateTime(2026, 12, 7), MakeSummary(), MakePayments(), MakeTopItems(),
                SampleStatus, SampleDiscounts, SampleCashUp);

            StringAssert.Contains(csv, "STATUS,ORDERS,VALUE");
            StringAssert.Contains(csv, "Voided,2,23.00");
            StringAssert.Contains(csv, "Removed,1,");
            StringAssert.Contains(csv, "DISCOUNT CODE,ORDERS,TOTAL");
            StringAssert.Contains(csv, "\"PIZZA10\",2,3.00");
            StringAssert.Contains(csv, "CASH-UP,AMOUNT");
            StringAssert.Contains(csv, "Expected in drawer,412.50");
            StringAssert.Contains(csv, "Over/short,-2.00");
        }

        [TestMethod]
        public void BuildZReportCsv_UsesSummaryTotalGst()
        {
            string csv = EndOfDayForm.BuildZReportCsv(new DateTime(2026, 5, 11), MakeSummary(4, 100m, 12.99m),
                MakePayments(), MakeTopItems());
            StringAssert.Contains(csv, "GST: 12.99");
        }

        [TestMethod]
        public void BuildSalesReportCsv_LargeRevenue_HasNoThousandsSeparator()
        {
            var daily = new List<DailySummary>
            {
                new DailySummary { Day = new DateTime(2026, 5, 1), OrderCount = 3, Revenue = 1234.5m, Gst = 161.02m },
            };
            string csv = SalesReportForm.BuildSalesReportCsv(new DateTime(2026, 5, 1), new DateTime(2026, 5, 31),
                MakeSummary(3, 1234.5m, 161.02m), daily, MakeTopItems(), MakePayments());

            StringAssert.Contains(csv, "2026-05-01,3,1234.50,161.02");
            StringAssert.Contains(csv, "GST: 161.02");
        }

        [TestMethod]
        public void BuildHistoryCsv_IncludesStatusAndOrderId()
        {
            var record = new OrderRecord
            {
                Id = "AB12CD34", OrderDate = new DateTime(2026, 5, 1), CustomerName = "A",
                Region = "Auckland", PaymentMethod = "Cash", Total = 10m, Status = "Voided",
                StatusReason = "Customer cancelled",
            };
            string[] lines = OrderHistoryForm.BuildHistoryCsv(new[] { record })
                .Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToArray();

            Assert.AreEqual("Date/Time,Customer,Region,Payment,Total NZD,Status,Order ID,Reason", lines[0]);
            StringAssert.EndsWith(lines[1], ",10.00,\"Voided\",\"AB12CD34\",\"Customer cancelled\"");
        }

        [TestMethod]
        public void BuildOrderDetailText_ShowsReasonAndTime()
        {
            var record = new OrderRecord
            {
                Id = "AB12CD34", OrderDate = new DateTime(2026, 5, 1), CustomerName = "A", Total = 10m,
                Status = "Voided", StatusReason = "Wrong order", StatusChangedAt = "2026-05-01 12:30:00",
            };
            string text = OrderHistoryForm.BuildOrderDetailText(record);

            StringAssert.Contains(text, "Reason      : Wrong order");
            StringAssert.Contains(text, "Changed     : 2026-05-01 12:30:00");
        }

        [TestMethod]
        public void BuildHistoryCsv_EmbeddedQuote_IsDoubled()
        {
            var record = new OrderRecord { OrderDate = new DateTime(2026, 5, 1), CustomerName = "Sam \"The Man\"", Total = 1m };
            StringAssert.Contains(OrderHistoryForm.BuildHistoryCsv(new[] { record }), "\"Sam \"\"The Man\"\"\"");
        }

        [TestMethod]
        public void BuildHistoryCsv_FormulaLikeName_IsNeutralised()
        {
            var record = new OrderRecord { OrderDate = new DateTime(2026, 5, 1), CustomerName = "=SUM(A1)", Total = 1m };
            StringAssert.Contains(OrderHistoryForm.BuildHistoryCsv(new[] { record }), "\"'=SUM(A1)\"");
        }

        [TestMethod]
        public void BuildOrderDetailText_WithDiscount_ShowsDiscountAndNet()
        {
            var record = new OrderRecord
            {
                Id = "AB12CD34", OrderDate = new DateTime(2026, 5, 1), CustomerName = "A",
                Subtotal = 20m, Discount = 2m, DiscountDescription = "PIZZA10", Tax = 2.70m, Total = 20.70m,
            };
            string text = OrderHistoryForm.BuildOrderDetailText(record);

            StringAssert.Contains(text, "Discount (PIZZA10)");
            StringAssert.Contains(text, "-$2.00");
            StringAssert.Contains(text, "$18.00");
        }

        private static List<DailySummary> MakeDailySummaries()
            => new List<DailySummary>
            {
                new DailySummary { Day = new DateTime(2026, 5, 1), OrderCount = 3, Revenue = 90m, Gst = 90m - 90m / 1.15m },
                new DailySummary { Day = new DateTime(2026, 5, 2), OrderCount = 2, Revenue = 110m, Gst = 110m - 110m / 1.15m },
            };

        private static List<TopItem> MakeTopItems()
            => new List<TopItem>
            {
                new TopItem { Item = "Large Pizza", TotalQty = 4, TotalRevenue = 80m },
                new TopItem { Item = "Coke", TotalQty = 6, TotalRevenue = 18m },
            };

        private static List<PaymentSplit> MakePayments()
            => new List<PaymentSplit>
            {
                new PaymentSplit { PaymentMethod = "Cash",        OrderCount = 3, Revenue = 120m },
                new PaymentSplit { PaymentMethod = "Credit Card", OrderCount = 2, Revenue = 80m  },
            };

        // ── OrderHistoryForm.BuildHistoryCsv ──────────────────────────────────

        [TestMethod]
        public void BuildHistoryCsv_EmptyList_ReturnsHeaderOnly()
        {
            string csv = OrderHistoryForm.BuildHistoryCsv(new List<OrderRecord>());
            StringAssert.Contains(csv, "Date/Time,Customer,Region,Payment,Total NZD");
            Assert.AreEqual(1, csv.Split('\n').Count(l => l.Trim().Length > 0));
        }

        [TestMethod]
        public void BuildHistoryCsv_SingleRecord_ContainsAllFields()
        {
            var record = new OrderRecord
            {
                OrderDate     = new DateTime(2026, 5, 11, 14, 30, 0),
                CustomerName  = "Jamie Taylor",
                Region        = "Auckland",
                PaymentMethod = "Cash",
                Total         = 42.50m,
            };

            string csv = OrderHistoryForm.BuildHistoryCsv(new[] { record });

            StringAssert.Contains(csv, "\"2026-05-11 14:30:00\"");
            StringAssert.Contains(csv, "\"Jamie Taylor\"");
            StringAssert.Contains(csv, "\"Auckland\"");
            StringAssert.Contains(csv, "\"Cash\"");
            StringAssert.Contains(csv, "42.50");
        }

        [TestMethod]
        public void BuildHistoryCsv_MultipleRecords_OneDataRowEach()
        {
            var records = new List<OrderRecord>
            {
                new OrderRecord { OrderDate = new DateTime(2026, 5, 1), CustomerName = "A", Region = "Wellington", PaymentMethod = "Cash", Total = 10m },
                new OrderRecord { OrderDate = new DateTime(2026, 5, 2), CustomerName = "B", Region = "Christchurch", PaymentMethod = "Debit Card", Total = 20m },
            };

            string csv = OrderHistoryForm.BuildHistoryCsv(records);
            string[] lines = csv.Split('\n').Where(l => l.Trim().Length > 0).ToArray();

            Assert.AreEqual(3, lines.Length, "Header + 2 data rows expected.");
            StringAssert.Contains(lines[1], "\"A\"");
            StringAssert.Contains(lines[2], "\"B\"");
        }

        [TestMethod]
        public void BuildHistoryCsv_SpecialCharactersInName_AreQuoted()
        {
            var record = new OrderRecord
            {
                OrderDate     = new DateTime(2026, 5, 1),
                CustomerName  = "O'Brien, Sean",
                Region        = "Auckland",
                PaymentMethod = "Cash",
                Total         = 15m,
            };

            string csv = OrderHistoryForm.BuildHistoryCsv(new[] { record });
            StringAssert.Contains(csv, "\"O'Brien, Sean\"");
        }

        // ── SalesReportForm.BuildSalesReportCsv ───────────────────────────────

        [TestMethod]
        public void BuildSalesReportCsv_ContainsHeader()
        {
            string csv = SalesReportForm.BuildSalesReportCsv(
                new DateTime(2026, 5, 1), new DateTime(2026, 5, 31),
                MakeSummary(), MakeDailySummaries(), MakeTopItems(), MakePayments());

            StringAssert.Contains(csv, "=== PIZZA EXPRESS - SALES REPORT ===");
        }

        [TestMethod]
        public void BuildSalesReportCsv_ContainsPeriodLine()
        {
            string csv = SalesReportForm.BuildSalesReportCsv(
                new DateTime(2026, 5, 1), new DateTime(2026, 5, 31),
                MakeSummary(), MakeDailySummaries(), MakeTopItems(), MakePayments());

            StringAssert.Contains(csv, "Period: 2026-05-01 to 2026-05-31");
        }

        [TestMethod]
        public void BuildSalesReportCsv_ContainsDailyRows()
        {
            string csv = SalesReportForm.BuildSalesReportCsv(
                new DateTime(2026, 5, 1), new DateTime(2026, 5, 31),
                MakeSummary(), MakeDailySummaries(), MakeTopItems(), MakePayments());

            StringAssert.Contains(csv, "DATE,ORDERS,REVENUE,GST");
            StringAssert.Contains(csv, "2026-05-01,3,");
            StringAssert.Contains(csv, "2026-05-02,2,");
        }

        [TestMethod]
        public void BuildSalesReportCsv_ContainsItemRows()
        {
            string csv = SalesReportForm.BuildSalesReportCsv(
                new DateTime(2026, 5, 1), new DateTime(2026, 5, 31),
                MakeSummary(), MakeDailySummaries(), MakeTopItems(), MakePayments());

            StringAssert.Contains(csv, "ITEM,QTY,REVENUE");
            StringAssert.Contains(csv, "\"Large Pizza\",4,");
            StringAssert.Contains(csv, "\"Coke\",6,");
        }

        [TestMethod]
        public void BuildSalesReportCsv_ContainsPaymentRows()
        {
            string csv = SalesReportForm.BuildSalesReportCsv(
                new DateTime(2026, 5, 1), new DateTime(2026, 5, 31),
                MakeSummary(), MakeDailySummaries(), MakeTopItems(), MakePayments());

            StringAssert.Contains(csv, "PAYMENT METHOD,ORDERS,REVENUE");
            StringAssert.Contains(csv, "Cash,3,");
            StringAssert.Contains(csv, "Credit Card,2,");
        }

        [TestMethod]
        public void BuildSalesReportCsv_EmptyData_OnlyContainsSectionHeaders()
        {
            string csv = SalesReportForm.BuildSalesReportCsv(
                new DateTime(2026, 5, 1), new DateTime(2026, 5, 1),
                MakeSummary(0, 0m),
                new List<DailySummary>(),
                new List<TopItem>(),
                new List<PaymentSplit>());

            StringAssert.Contains(csv, "DATE,ORDERS,REVENUE,GST");
            StringAssert.Contains(csv, "ITEM,QTY,REVENUE");
            StringAssert.Contains(csv, "PAYMENT METHOD,ORDERS,REVENUE");
        }

        [TestMethod]
        public void BuildSalesReportCsv_NullPaymentMethod_UsesUnknown()
        {
            var payments = new List<PaymentSplit>
            {
                new PaymentSplit { PaymentMethod = null, OrderCount = 1, Revenue = 30m },
            };

            string csv = SalesReportForm.BuildSalesReportCsv(
                new DateTime(2026, 5, 1), new DateTime(2026, 5, 1),
                MakeSummary(1, 30m),
                new List<DailySummary>(),
                new List<TopItem>(),
                payments);

            StringAssert.Contains(csv, "Unknown,1,");
        }

        // ── EndOfDayForm.BuildZReportCsv ──────────────────────────────────────

        [TestMethod]
        public void BuildZReportCsv_ContainsHeader()
        {
            string csv = EndOfDayForm.BuildZReportCsv(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems());

            StringAssert.Contains(csv, "=== PIZZA EXPRESS - Z-REPORT ===");
        }

        [TestMethod]
        public void BuildZReportCsv_ContainsDateLine()
        {
            string csv = EndOfDayForm.BuildZReportCsv(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems());

            StringAssert.Contains(csv, "Date: 2026-05-11");
        }

        [TestMethod]
        public void BuildZReportCsv_ContainsPaymentRows()
        {
            string csv = EndOfDayForm.BuildZReportCsv(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems());

            StringAssert.Contains(csv, "PAYMENT METHOD,ORDERS,REVENUE");
            StringAssert.Contains(csv, "Cash,3,");
            StringAssert.Contains(csv, "Credit Card,2,");
        }

        [TestMethod]
        public void BuildZReportCsv_ContainsItemRows()
        {
            string csv = EndOfDayForm.BuildZReportCsv(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems());

            StringAssert.Contains(csv, "ITEM,QTY,REVENUE");
            StringAssert.Contains(csv, "\"Large Pizza\",4,");
        }

        [TestMethod]
        public void BuildZReportCsv_ItemWithZeroQty_FallsBackToOne()
        {
            var items = new List<TopItem>
            {
                new TopItem { Item = "Side Salad", TotalQty = 0, TotalRevenue = 5m },
            };

            string csv = EndOfDayForm.BuildZReportCsv(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), items);

            StringAssert.Contains(csv, "\"Side Salad\",1,");
        }

        // ── EndOfDayForm.BuildZReportText ─────────────────────────────────────

        [TestMethod]
        public void BuildZReportText_ContainsSeparatorAndTitle()
        {
            string text = EndOfDayForm.BuildZReportText(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems(),
                printedAt: new DateTime(2026, 5, 11, 23, 0, 0));

            StringAssert.Contains(text, "PIZZA EXPRESS NZ - Z-REPORT");
            StringAssert.Contains(text, new string('=', 44));
        }

        [TestMethod]
        public void BuildZReportText_ContainsDateLine()
        {
            string text = EndOfDayForm.BuildZReportText(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems(),
                printedAt: new DateTime(2026, 5, 11, 23, 0, 0));

            StringAssert.Contains(text, "2026");
        }

        [TestMethod]
        public void BuildZReportText_ContainsPrintedTimestamp()
        {
            string text = EndOfDayForm.BuildZReportText(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems(),
                printedAt: new DateTime(2026, 5, 11, 23, 59, 0));

            StringAssert.Contains(text, "Printed");
            StringAssert.Contains(text, "2026-05-11");
        }

        [TestMethod]
        public void BuildZReportText_ContainsPaymentBreakdownSection()
        {
            string text = EndOfDayForm.BuildZReportText(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems(),
                printedAt: new DateTime(2026, 5, 11, 23, 0, 0));

            StringAssert.Contains(text, "PAYMENT BREAKDOWN");
            StringAssert.Contains(text, "Cash");
            StringAssert.Contains(text, "Credit Card");
        }

        [TestMethod]
        public void BuildZReportText_ContainsTopItemsSection()
        {
            string text = EndOfDayForm.BuildZReportText(
                new DateTime(2026, 5, 11), MakeSummary(), MakePayments(), MakeTopItems(),
                printedAt: new DateTime(2026, 5, 11, 23, 0, 0));

            StringAssert.Contains(text, "TOP ITEMS");
            StringAssert.Contains(text, "Large Pizza");
            StringAssert.Contains(text, "Coke");
        }

        [TestMethod]
        public void BuildZReportText_EmptyPayments_ShowsNoSalesMessage()
        {
            string text = EndOfDayForm.BuildZReportText(
                new DateTime(2026, 5, 11),
                MakeSummary(0, 0m),
                new List<PaymentSplit>(),
                new List<TopItem>(),
                printedAt: new DateTime(2026, 5, 11, 23, 0, 0));

            StringAssert.Contains(text, "(no sales)");
            StringAssert.Contains(text, "(no items sold)");
        }
    }
}
