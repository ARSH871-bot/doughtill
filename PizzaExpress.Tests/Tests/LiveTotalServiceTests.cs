using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class LiveTotalServiceTests
    {
        [TestMethod]
        public void Calculate_NullInputs_ReturnsZeroResult()
        {
            var svc    = new LiveTotalService();
            var result = svc.Calculate(null);

            Assert.AreEqual(0m, result.Subtotal);
            Assert.AreEqual(0m, result.Tax);
            Assert.AreEqual(0m, result.Total);
        }

        [TestMethod]
        public void Calculate_StagedSubtotal_ContributesToResult()
        {
            var svc    = new LiveTotalService();
            var result = svc.Calculate(new LiveTotalInputs { StagedSubtotal = 10m });

            Assert.AreEqual(10m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_CurrentPizzaSubtotal_ContributesToResult()
        {
            var svc    = new LiveTotalService();
            var result = svc.Calculate(new LiveTotalInputs { CurrentPizzaSubtotal = 15m });

            Assert.AreEqual(15m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_Drinks_AccumulatedByQtyTimesPrice()
        {
            // 2 x $2.00 + 3 x $1.00 = $7.00
            var svc    = new LiveTotalService();
            var drinks = new List<LiveDrinkInput>
            {
                new LiveDrinkInput { Quantity = 2, UnitPrice = 2m },
                new LiveDrinkInput { Quantity = 3, UnitPrice = 1m },
            };
            var result = svc.Calculate(new LiveTotalInputs { Drinks = drinks });

            Assert.AreEqual(7m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_DrinkWithZeroQty_IsIgnored()
        {
            var svc    = new LiveTotalService();
            var drinks = new List<LiveDrinkInput>
            {
                new LiveDrinkInput { Quantity = 0, UnitPrice = 2m },
            };
            var result = svc.Calculate(new LiveTotalInputs { Drinks = drinks });

            Assert.AreEqual(0m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_DrinkWithNonPositiveUnitPrice_IsIgnored()
        {
            var svc    = new LiveTotalService();
            var drinks = new List<LiveDrinkInput>
            {
                new LiveDrinkInput { Quantity = 2, UnitPrice =  0m },
                new LiveDrinkInput { Quantity = 2, UnitPrice = -1m },
            };
            var result = svc.Calculate(new LiveTotalInputs { Drinks = drinks });

            Assert.AreEqual(0m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_Sides_AccumulatedBySideCountTimesPrice()
        {
            // 3 sides at $5.00 each = $15.00
            var svc    = new LiveTotalService();
            var result = svc.Calculate(new LiveTotalInputs
            {
                SideCount     = 3,
                SideUnitPrice = 5m,
            });

            Assert.AreEqual(15m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_NegativeSideUnitPrice_IsIgnored()
        {
            var svc    = new LiveTotalService();
            var result = svc.Calculate(new LiveTotalInputs
            {
                SideCount     = 2,
                SideUnitPrice = -1m,
            });

            Assert.AreEqual(0m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_TaxAndTotal_CorrectForKnownSubtotal()
        {
            // staged=10, drink: 2 x $2 = 4 => subtotal=14
            // tax = Math.Round(14 * AppConfig.TaxRate, 2)
            // total = subtotal + tax
            var svc    = new LiveTotalService();
            var drinks = new List<LiveDrinkInput>
            {
                new LiveDrinkInput { Quantity = 2, UnitPrice = 2m },
            };
            var result = svc.Calculate(new LiveTotalInputs
            {
                StagedSubtotal = 10m,
                Drinks         = drinks,
            });

            decimal expectedTax = Math.Round(14m * WindowsFormsApplication3.Config.AppConfig.TaxRate, 2);
            Assert.AreEqual(14m,               result.Subtotal);
            Assert.AreEqual(expectedTax,        result.Tax);
            Assert.AreEqual(14m + expectedTax,  result.Total);
        }
    }
}
