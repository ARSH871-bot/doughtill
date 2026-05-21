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
    }
}
