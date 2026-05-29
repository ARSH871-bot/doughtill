using System;

namespace WindowsFormsApplication3.Models
{
    public sealed class CartEditSession
    {
        public Guid      LineId             { get; set; }
        public CartLine  Original           { get; set; }
        public CartLine  Draft              { get; set; }
        public decimal   OriginalLineTotal  { get; set; }
        public decimal   DraftLineTotal     { get; set; }
        public decimal   PriceDifference    { get; set; }
    }
}
