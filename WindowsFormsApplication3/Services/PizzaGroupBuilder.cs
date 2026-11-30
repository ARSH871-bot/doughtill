using System;
using System.Collections.Generic;
using System.Linq;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Builds the cart lines for one pizza (a base line plus one line per topping, all
    /// sharing a GroupId) from a <see cref="PizzaChoice"/>. The single place that turns
    /// "what the pizza is" into priced cart lines, used both to add and to edit a pizza.
    /// </summary>
    public sealed class PizzaGroupBuilder
    {
        private const string PizzaKind   = "pizza";
        private const string ToppingKind = "topping";

        private readonly ICartService _cart;

        public PizzaGroupBuilder(ICartService cart)
        {
            _cart = cart ?? throw new ArgumentNullException("cart");
        }

        /// <summary>
        /// The base line (carrying size, crust and topping list) followed by one topping line
        /// per non-blank topping; every line gets <paramref name="groupId"/> and the pizza quantity.
        /// </summary>
        public IReadOnlyList<CartLine> Build(PizzaChoice choice, Guid groupId)
        {
            if (choice == null) throw new ArgumentNullException("choice");

            var toppings = (choice.Toppings ?? new List<string>())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .ToList();

            // Names and prices come from the cart service (settings-backed): item 0 is the
            // pizza, items 1..n are the toppings in the order given.
            List<OrderItem> items = _cart.BuildPizzaItems(choice.Size, choice.Crust, choice.Quantity, toppings);

            var lines = new List<CartLine>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                bool isBase = i == 0;
                lines.Add(new CartLine
                {
                    Kind      = isBase ? PizzaKind : ToppingKind,
                    Name      = items[i].Name,
                    Size      = choice.Size,
                    Crust     = choice.Crust,
                    Toppings  = isBase ? new List<string>(toppings) : new List<string>(),
                    Quantity  = items[i].Quantity,
                    UnitPrice = items[i].UnitPrice,
                    GroupId   = groupId,
                });
            }

            return lines;
        }

        /// <summary>Sum of the lines' totals (excluding GST).</summary>
        public static decimal Total(IEnumerable<CartLine> lines)
            => (lines ?? Enumerable.Empty<CartLine>()).Sum(l => l.LineTotal);
    }
}
