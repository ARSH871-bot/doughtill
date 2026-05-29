using System;
using System.Collections.Generic;
using WindowsFormsApplication3.Config;

namespace WindowsFormsApplication3.Services
{
    public sealed class LiveTotalService : ILiveTotalService
    {
        public LiveTotalResult Calculate(LiveTotalInputs inputs)
        {
            if (inputs == null)
                return new LiveTotalResult(0m, 0m, 0m);

            decimal subtotal = inputs.StagedSubtotal + inputs.CurrentPizzaSubtotal;

            if (inputs.Drinks != null)
            {
                foreach (var drink in inputs.Drinks)
                {
                    if (drink != null && drink.Quantity > 0 && drink.UnitPrice > 0)
                        subtotal += drink.Quantity * drink.UnitPrice;
                }
            }

            if (inputs.SideCount > 0 && inputs.SideUnitPrice > 0)
                subtotal += inputs.SideCount * inputs.SideUnitPrice;

            decimal tax = MoneyTruthService.RoundMoney(subtotal * AppConfig.TaxRate);
            return new LiveTotalResult(subtotal, tax, subtotal + tax);
        }
    }
}
