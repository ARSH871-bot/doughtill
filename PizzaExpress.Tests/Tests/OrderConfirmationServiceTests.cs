using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using System.Collections.Generic;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class OrderConfirmationServiceTests
    {
        // ---- Test 9: factory methods (no service needed) ----

        [TestMethod]
        public void Failed_And_Succeeded_FactoriesSetFieldsCorrectly()
        {
            var failed = OrderConfirmationResult.Failed("No pizza");
            Assert.IsFalse(failed.IsValid);
            Assert.AreEqual("No pizza", failed.ErrorMessage);
            Assert.AreEqual(0m, failed.Subtotal);
            Assert.AreEqual(0m, failed.Tax);
            Assert.AreEqual(0m, failed.TotalDue);

            var ok = OrderConfirmationResult.Succeeded(10m, 1.5m, 11.5m);
            Assert.IsTrue(ok.IsValid);
            Assert.IsNull(ok.ErrorMessage);
            Assert.AreEqual(10m,   ok.Subtotal);
            Assert.AreEqual(1.5m,  ok.Tax);
            Assert.AreEqual(11.5m, ok.TotalDue);
        }
    }
}
