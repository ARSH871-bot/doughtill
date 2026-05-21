using Microsoft.VisualStudio.TestTools.UnitTesting;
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
    }
}
