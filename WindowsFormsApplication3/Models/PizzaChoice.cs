using System.Collections.Generic;

namespace WindowsFormsApplication3.Models
{
    /// <summary>
    /// What a pizza is, independent of how it is shown in the cart: size, crust,
    /// quantity and its toppings in menu order. Used to build and to edit a pizza.
    /// </summary>
    public sealed class PizzaChoice
    {
        public PizzaSize             Size     { get; set; }
        public CrustType             Crust    { get; set; }
        public int                   Quantity { get; set; } = 1;
        public IReadOnlyList<string> Toppings { get; set; } = new List<string>();
    }
}
