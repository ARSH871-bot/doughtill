using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using System;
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
        // ---- Shared setup helper ----

        private static IOrderValidator HappyValidator()
        {
            var v = Substitute.For<IOrderValidator>();
            v.ValidateOrder(Arg.Any<List<OrderItem>>())
             .Returns(ValidationResult.Ok());
            return v;
        }

        // ---- Test 4: validator receives correct item count ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_ValidatorReceivesCorrectItemCount()
        {
            var validator = HappyValidator();
            var svc       = new OrderConfirmationService(validator);

            var items = new List<OrderItem>
            {
                new OrderItem("Pizza Margherita", 1, 10m),
                new OrderItem("Coke - Can",       2,  2m),
            };

            svc.Confirm(items);

            validator.Received(1).ValidateOrder(
                Arg.Is<List<OrderItem>>(x => x.Count == 2));
        }

        // ---- Test 5: subtotal is sum of TotalPrice ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_SubtotalIsSumOfTotalPrices()
        {
            // OrderItem.TotalPrice = Math.Round(UnitPrice * Max(Qty,1), 2)
            // item1: 1 * 10.00 = 10.00, item2: 2 * 2.00 = 4.00 -> subtotal = 14.00
            var svc    = new OrderConfirmationService(HappyValidator());
            var items  = new List<OrderItem>
            {
                new OrderItem("Pizza Margherita", 1, 10m),
                new OrderItem("Coke - Can",       2,  2m),
            };
            var result = svc.Confirm(items);

            Assert.AreEqual(14m, result.Subtotal);
        }

        // ---- Test 6: tax is Math.Round(subtotal * TaxRate, 2) ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_TaxIsRoundedAtTwoDp()
        {
            // subtotal = 14.00, TaxRate = 0.15 -> 2.10 (exact; still tests rounding path)
            var svc    = new OrderConfirmationService(HappyValidator());
            var items  = new List<OrderItem>
            {
                new OrderItem("Pizza Margherita", 1, 10m),
                new OrderItem("Coke - Can",       2,  2m),
            };
            var result = svc.Confirm(items);

            decimal expected = Math.Round(14m * WindowsFormsApplication3.Config.AppConfig.TaxRate, 2);
            Assert.AreEqual(expected, result.Tax);
        }

        // ---- Test 7: TotalDue = Subtotal + Tax ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_TotalDueIsSubtotalPlusTax()
        {
            var svc    = new OrderConfirmationService(HappyValidator());
            var items  = new List<OrderItem>
            {
                new OrderItem("Pizza Margherita", 1, 10m),
                new OrderItem("Coke - Can",       2,  2m),
            };
            var result = svc.Confirm(items);

            Assert.AreEqual(result.Subtotal + result.Tax, result.TotalDue);
        }

        // ---- Test 8: happy path IsValid true, ErrorMessage null ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_IsValidTrueAndErrorMessageNull()
        {
            var svc    = new OrderConfirmationService(HappyValidator());
            var items  = new List<OrderItem> { new OrderItem("Pizza Margherita", 1, 10m) };
            var result = svc.Confirm(items);

            Assert.IsTrue(result.IsValid);
            Assert.IsNull(result.ErrorMessage);
        }
    }
}
