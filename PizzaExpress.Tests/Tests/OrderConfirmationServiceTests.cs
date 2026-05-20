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

        // ---- Test 1: constructor null guard ----

        [TestMethod]
        public void Constructor_NullValidator_Throws()
        {
            Assert.ThrowsException<System.ArgumentNullException>(
                () => new OrderConfirmationService(null));
        }

        // ---- Test 2: null items treated as empty ----

        [TestMethod]
        public void Confirm_NullItems_TreatedAsEmpty_ValidatorReceivesEmptyList()
        {
            var validator = Substitute.For<IOrderValidator>();
            validator.ValidateOrder(Arg.Any<List<OrderItem>>())
                     .Returns(ValidationResult.Ok());

            var svc = new OrderConfirmationService(validator);
            svc.Confirm(null);

            validator.Received(1).ValidateOrder(
                Arg.Is<List<OrderItem>>(x => x.Count == 0));
        }

        // ---- Test 3: validator fails -> Failed result with propagated message ----

        [TestMethod]
        public void Confirm_WhenValidatorFails_ReturnsFailedResult_WithErrorMessage()
        {
            var validator = Substitute.For<IOrderValidator>();
            validator.ValidateOrder(Arg.Any<List<OrderItem>>())
                     .Returns(ValidationResult.Fail("No pizza"));

            var svc    = new OrderConfirmationService(validator);
            var result = svc.Confirm(new List<OrderItem>());

            Assert.IsFalse(result.IsValid);
            Assert.AreEqual("No pizza", result.ErrorMessage);
            Assert.AreEqual(0m, result.Subtotal);
            Assert.AreEqual(0m, result.Tax);
            Assert.AreEqual(0m, result.TotalDue);
        }
    }
}
