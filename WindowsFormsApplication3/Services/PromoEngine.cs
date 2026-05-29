using WindowsFormsApplication3.Config;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Applies promotional discount codes to a pre-tax subtotal.
    /// All valid codes live in AppConfig — never hard-coded here.
    /// </summary>
    public class PromoEngine : IPromoEngine
    {
        public PromoResult Apply(string code, decimal subtotal)
        {
            if (string.IsNullOrWhiteSpace(code))
                return new PromoResult { Success = false, Message = "Please enter a promo code." };

            string normalised = code.Trim().ToUpper();

            decimal discountRate;
            if (!AppConfig.PromoCodes.TryGetValue(normalised, out discountRate))
                return new PromoResult { Success = false, Message = "Invalid promo code. Please try again." };

            decimal discountAmount     = MoneyTruthService.RoundMoney(subtotal * discountRate);
            decimal discountedSubtotal = subtotal - discountAmount;
            int     pct                = (int)(discountRate * 100);
            string  msg                = pct == 100
                ? "100% off -- Free Order!"
                : $"{pct}% off applied. Discount: {discountAmount:C2}";

            return new PromoResult { Success = true, DiscountedTotal = discountedSubtotal, Message = msg };
        }
    }
}
