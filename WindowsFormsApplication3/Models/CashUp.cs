using System;

namespace WindowsFormsApplication3.Models
{
    /// <summary>
    /// One end-of-day cash count: the float the drawer started with, the cash sales the
    /// system recorded, and what was actually counted. Expected and variance are derived.
    /// </summary>
    public sealed class CashUp
    {
        public DateTime Day          { get; set; }
        public decimal  OpeningFloat { get; set; }
        public decimal  CashSales    { get; set; }
        public decimal  CountedCash  { get; set; }
        public string   Note         { get; set; }
        public DateTime ClosedAt     { get; set; }

        /// <summary>What should be in the drawer: opening float + cash sales.</summary>
        public decimal ExpectedCash => OpeningFloat + CashSales;

        /// <summary>Counted minus expected: positive = over, negative = short.</summary>
        public decimal Variance => CountedCash - ExpectedCash;
    }
}
