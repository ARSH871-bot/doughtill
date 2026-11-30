using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [DoNotParallelize]
    [TestClass]
    public class EditPizzaDialogTests
    {
        private static readonly PizzaGroupBuilder Pizzas = new PizzaGroupBuilder(new CartService());

        private static decimal PriceOf(PizzaChoice c) => PizzaGroupBuilder.Total(Pizzas.Build(c, Guid.Empty));

        private static PizzaChoice Choice(PizzaSize size, CrustType crust, int qty, params string[] toppings)
            => new PizzaChoice { Size = size, Crust = crust, Quantity = qty, Toppings = toppings };

        private static EditPizzaDialog Open(PizzaChoice current)
            => new EditPizzaDialog("Pizza", current, AppConfig.Toppings, PriceOf(current), PriceOf);

        private static void Invoke(EditPizzaDialog dlg, string method)
            => typeof(EditPizzaDialog).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(dlg, null);

        [TestMethod]
        public void Ctor_PreselectsCurrentChoice()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = Open(Choice(PizzaSize.Medium, CrustType.Cheesy, 2, "Ham")))
                {
                    Assert.IsTrue(dlg.SizeButtons[PizzaSize.Medium].Checked);
                    Assert.IsTrue(dlg.CrustButtons[CrustType.Cheesy].Checked);
                    Assert.IsTrue(dlg.ToppingBoxes.Single(b => b.Text == "Ham").Checked);
                    Assert.AreEqual(1, dlg.ToppingBoxes.Count(b => b.Checked));
                    Assert.AreEqual(2m, dlg.NudQuantity.Value);
                    Assert.AreEqual(0m, dlg.PriceDifference);
                }
            });
        }

        [TestMethod]
        public void ChangingSize_UpdatesNowAndDifference()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = Open(Choice(PizzaSize.Medium, CrustType.Normal, 1)))
                {
                    dlg.SizeButtons[PizzaSize.Large].Checked = true;

                    Assert.AreEqual(10.00m, dlg.NewTotal);
                    Assert.AreEqual(3.00m, dlg.PriceDifference);
                    StringAssert.Contains(dlg.LblPrice.Text, "Was $7.00");
                    StringAssert.Contains(dlg.LblPrice.Text, "Now $10.00");
                    StringAssert.Contains(dlg.LblPrice.Text, "Difference +$3.00");
                }
            });
        }

        [TestMethod]
        public void RemovingTopping_ShowsNegativeDifference()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = Open(Choice(PizzaSize.Medium, CrustType.Normal, 1, "Ham")))
                {
                    dlg.ToppingBoxes.Single(b => b.Text == "Ham").Checked = false;

                    Assert.AreEqual(-0.75m, dlg.PriceDifference);
                    StringAssert.Contains(dlg.LblPrice.Text, "Difference -$0.75");
                }
            });
        }

        [TestMethod]
        public void Save_ReturnsOkAndSelectedChoice()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = Open(Choice(PizzaSize.Medium, CrustType.Normal, 1, "Ham")))
                {
                    dlg.CrustButtons[CrustType.Sausage].Checked = true;
                    dlg.NudQuantity.Value = 3;
                    dlg.ToppingBoxes.Single(b => b.Text == "Pepperoni").Checked = true;

                    Invoke(dlg, "OnSave");

                    Assert.AreEqual(DialogResult.OK, dlg.DialogResult);
                    var choice = dlg.SelectedChoice;
                    Assert.AreEqual(PizzaSize.Medium, choice.Size);
                    Assert.AreEqual(CrustType.Sausage, choice.Crust);
                    Assert.AreEqual(3, choice.Quantity);
                    CollectionAssert.AreEqual(new[] { "Pepperoni", "Ham" }, choice.Toppings.ToArray(), "Toppings come back in menu order.");
                }
            });
        }

        [TestMethod]
        public void Cancel_ReturnsCancel()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = Open(Choice(PizzaSize.Small, CrustType.Normal, 1)))
                {
                    Invoke(dlg, "OnCancel");
                    Assert.AreEqual(DialogResult.Cancel, dlg.DialogResult);
                    Assert.AreSame(dlg.BtnCancel, dlg.CancelButton);
                    Assert.AreSame(dlg.BtnSave, dlg.AcceptButton);
                }
            });
        }

        [TestMethod]
        public void Ctor_QuantityAbove20_IsShownNotClamped()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = Open(Choice(PizzaSize.Small, CrustType.Normal, 23)))
                {
                    Assert.AreEqual(23m, dlg.NudQuantity.Value, "A pizza already at 23 must not be silently cut to 20.");
                    Assert.AreEqual(0m, dlg.PriceDifference);
                }
            });
        }
    }
}
