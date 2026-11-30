using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class PizzaGroupBuilderTests
    {
        private static readonly PizzaGroupBuilder Builder = new PizzaGroupBuilder(new CartService());

        private static PizzaChoice Choice(PizzaSize size, CrustType crust, int qty, params string[] toppings)
            => new PizzaChoice { Size = size, Crust = crust, Quantity = qty, Toppings = toppings };

        [TestMethod]
        public void Build_BaseLineCarriesChoice()
        {
            var groupId = Guid.NewGuid();
            var lines = Builder.Build(Choice(PizzaSize.Large, CrustType.Cheesy, 2, "Pepperoni", "Ham"), groupId);

            var baseLine = lines[0];
            Assert.AreEqual("pizza", baseLine.Kind);
            Assert.AreEqual("Cheesy Crust Large Pizza", baseLine.Name);
            Assert.AreEqual(PizzaSize.Large, baseLine.Size);
            Assert.AreEqual(CrustType.Cheesy, baseLine.Crust);
            Assert.AreEqual(2, baseLine.Quantity);
            Assert.AreEqual(10.00m, baseLine.UnitPrice);
            CollectionAssert.AreEqual(new[] { "Pepperoni", "Ham" }, baseLine.Toppings.ToArray());
            Assert.AreEqual(groupId, baseLine.GroupId);
        }

        [TestMethod]
        public void Build_ToppingLinesScaleWithQuantity()
        {
            var groupId = Guid.NewGuid();
            var lines = Builder.Build(Choice(PizzaSize.Large, CrustType.Cheesy, 2, "Pepperoni", "Ham"), groupId);

            Assert.AreEqual(3, lines.Count);
            Assert.AreEqual("  Pepperoni Toppings", lines[1].Name);
            Assert.AreEqual("topping", lines[1].Kind);
            Assert.AreEqual(2, lines[1].Quantity);
            Assert.AreEqual(0.75m, lines[1].UnitPrice);
            Assert.AreEqual(groupId, lines[1].GroupId);
            Assert.AreEqual("  Ham Toppings", lines[2].Name);
        }

        [TestMethod]
        public void Build_IgnoresBlankToppings()
        {
            var lines = Builder.Build(Choice(PizzaSize.Small, CrustType.Normal, 1, "", "Ham", " "), Guid.NewGuid());

            Assert.AreEqual(2, lines.Count);
            CollectionAssert.AreEqual(new[] { "Ham" }, lines[0].Toppings.ToArray());
        }

        [TestMethod]
        public void Total_SumsLineTotals()
        {
            var lines = Builder.Build(Choice(PizzaSize.Large, CrustType.Normal, 2, "Pepperoni"), Guid.NewGuid());

            Assert.AreEqual(21.50m, PizzaGroupBuilder.Total(lines));   // 10.00x2 + 0.75x2
        }
    }
}
