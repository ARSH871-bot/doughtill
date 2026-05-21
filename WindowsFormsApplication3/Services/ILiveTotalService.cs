using System.Collections.Generic;

namespace WindowsFormsApplication3.Services
{
    public interface ILiveTotalService
    {
        LiveTotalResult Calculate(LiveTotalInputs inputs);
    }

    public sealed class LiveTotalInputs
    {
        public decimal                       StagedSubtotal       { get; set; }
        public decimal                       CurrentPizzaSubtotal { get; set; }
        public IReadOnlyList<LiveDrinkInput> Drinks               { get; set; }
        public int                           SideCount            { get; set; }
        public decimal                       SideUnitPrice        { get; set; }
    }

    public sealed class LiveDrinkInput
    {
        public int     Quantity  { get; set; }
        public decimal UnitPrice { get; set; }
    }

    public sealed class LiveTotalResult
    {
        public decimal Subtotal { get; }
        public decimal Tax      { get; }
        public decimal Total    { get; }

        internal LiveTotalResult(decimal subtotal, decimal tax, decimal total)
        {
            Subtotal = subtotal;
            Tax      = tax;
            Total    = total;
        }
    }
}
