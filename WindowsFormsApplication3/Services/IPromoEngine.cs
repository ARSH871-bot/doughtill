namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Applies promotional discount codes to a pre-tax subtotal.
    /// </summary>
    public interface IPromoEngine
    {
        /// <summary>
        /// Attempts to apply <paramref name="code"/> to <paramref name="subtotal"/> (pre-tax).
        /// Returns a <see cref="PromoResult"/> where DiscountedTotal is the discounted pre-tax subtotal.
        /// </summary>
        PromoResult Apply(string code, decimal subtotal);
    }
}
