using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3;

namespace PizzaExpress.Tests.Tests
{
    // Display and keyboard polish only: status wording, tab order, focus after toolbar dialogs,
    // and the promo controls' font. No amount is computed differently by anything tested here.
    [DoNotParallelize]
    [TestClass]
    public class UxPolishTests
    {
        private static void WithForm(Action<Form1> body)
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var form = new Form1(showReceiptDialogs: false))
                {
                    form.Show();
                    WinFormsTestHelper.PumpEvents();
                    body(form);
                }
            });
        }

        // ---- Status bar wording ------------------------------------------------------------

        private static string StatusText(Form1 form)
            => WinFormsTestHelper.GetPrivateField<ToolStripStatusLabel>(form, "_statusLabel").Text;

        private static string LiveAmount(Form1 form)
        {
            string text = WinFormsTestHelper.GetPrivateField<ToolStripStatusLabel>(form, "_liveTotalLabel").Text;
            return text.Substring(text.IndexOf('$'));
        }

        [TestMethod]
        public void StatusBar_EmptyCartWithPendingPizza_QuotesThePizzaAmount()
        {
            WithForm(form =>
            {
                string status = StatusText(form);
                StringAssert.StartsWith(status, "Cart is empty - current pizza $");
                Assert.AreNotEqual("$0.00", LiveAmount(form), "The default pizza has a price.");
                Assert.AreEqual("Cart is empty - current pizza " + LiveAmount(form), status,
                    "The status must quote the same amount as the live total.");
            });
        }

        [TestMethod]
        public void StatusBar_EmptyCartWithDrinkSelected_SaysCurrentSelection()
        {
            WithForm(form =>
            {
                WinFormsTestHelper.FindByName<CheckBox>(form, "cbCoke").Checked = true;
                WinFormsTestHelper.FindByName<TextBox>(form, "txtQtyCoke").Text = "1";
                WinFormsTestHelper.PumpEvents();

                string status = StatusText(form);
                StringAssert.StartsWith(status, "Cart is empty - current selection $");
                Assert.AreEqual("Cart is empty - current selection " + LiveAmount(form), status);
            });
        }

        [TestMethod]
        public void StatusBar_AfterAddingPizza_ReportsTheCart()
        {
            WithForm(form =>
            {
                using (new WinFormsTestHelper.DialogAutoCloser("Pizza Added"))
                    WinFormsTestHelper.FindByName<Button>(form, "btnAddPizzaToCart").PerformClick();
                WinFormsTestHelper.PumpEvents();

                string status = StatusText(form);
                StringAssert.StartsWith(status, "1 item in cart");
                Assert.IsFalse(status.Contains("Cart is empty"), status);
            });
        }

        [TestMethod]
        public void LiveTotal_IsBoldAndDarkOnTheStatusStrip()
        {
            WithForm(form =>
            {
                var label = WinFormsTestHelper.GetPrivateField<ToolStripStatusLabel>(form, "_liveTotalLabel");
                Assert.IsTrue(label.Font.Bold, "Live total is bold.");
                System.Drawing.Color back = label.Owner.BackColor;
                Assert.IsTrue(Contrast(label.ForeColor, back) >= 4.5,
                    "Live total text " + label.ForeColor + " on " + back + " needs WCAG AA contrast.");

                // The dimmed zero-amount colour must be readable too.
                Assert.IsTrue(Contrast(System.Drawing.Color.FromArgb(70, 70, 70), back) >= 4.5);
            });
        }

        // WCAG relative luminance contrast ratio.
        private static double Contrast(System.Drawing.Color a, System.Drawing.Color b)
        {
            double la = RelativeLuminance(a), lb = RelativeLuminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        private static double RelativeLuminance(System.Drawing.Color c)
        {
            Func<byte, double> lin = v =>
            {
                double s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            };
            return 0.2126 * lin(c.R) + 0.7152 * lin(c.G) + 0.0722 * lin(c.B);
        }

        // ---- Tab order follows the screen --------------------------------------------------

        // Interactive controls in the order Tab visits them: depth first, siblings by TabIndex.
        private static List<Control> TabSequence(Control root)
        {
            var result = new List<Control>();
            void Walk(Control parent)
            {
                var children = parent.Controls.Cast<Control>()
                    .Select((c, i) => new { c, i })
                    .OrderBy(x => x.c.TabIndex).ThenBy(x => x.i)
                    .Select(x => x.c);
                foreach (Control child in children)
                {
                    if (child.TabStop && !(child is TabControl) && !(child is TabPage)
                        && (child is ButtonBase || child is TextBoxBase || child is ComboBox
                            || child is NumericUpDown || child is ListView))
                        result.Add(child);
                    Walk(child);
                }
            }
            Walk(root);
            return result;
        }

        private static void AssertInOrder(Form1 form, params string[] names)
        {
            List<Control> sequence = TabSequence(form);
            int previous = -1;
            string previousName = "(start)";
            foreach (string name in names)
            {
                Control c = WinFormsTestHelper.EnumerateControls<Control>(form).First(x => x.Name == name);
                int position = sequence.IndexOf(c);
                Assert.IsTrue(position >= 0, name + " is not reachable by Tab.");
                Assert.IsTrue(position > previous, name + " must come after " + previousName + " in tab order.");
                previous = position;
                previousName = name;
            }
        }

        [TestMethod]
        public void TabOrder_PlaceYourOrder_FollowsTheScreen()
        {
            WithForm(form => AssertInOrder(form,
                "rbSizeSmall", "nudPizzaQty",   // a radio group is one Tab stop: its checked button
                "rbCrustNormal",
                "cbPepperoni", "cbExtraCheese", "cbJalapeno", "cbPineapple", "cbShreddedChicken",
                "cbCoke", "txtQtyCoke", "cbDietCoke", "txtQtyDietCoke", "cbWater", "txtQtyWater",
                "cbChickenWings", "cbSourCreamDip",
                "btnExit", "btnAddPizzaToCart", "btnConfirmOrder"));
        }

        [TestMethod]
        public void TabOrder_ConfirmYourOrder_FollowsTheScreen()
        {
            WithForm(form => AssertInOrder(form,
                "lvOrder", "btnOrderAgain", "btnClearOrder", "btnCheckOut"));
        }

        [TestMethod]
        public void TabOrder_MakePayment_FollowsTheScreen()
        {
            WithForm(form => AssertInOrder(form,
                "txtFirstName", "txtLastName", "txtAddress", "cboRegion", "txtCity", "txtPostalCode",
                "txtContactNo", "txtEmail",
                "cboPaymentMethod", "txtCardOrPromo", "txtAmountPaid", "txtPromoCode", "btnApplyPromo",
                "btnGoBack", "btnPay", "btnSubmitOrder"));
        }

        [TestMethod]
        public void TabOrder_HeaderToolbar_IsReachedAfterTheTabs()
        {
            WithForm(form =>
            {
                List<Control> sequence = TabSequence(form);
                int lastTabButton = sequence.IndexOf(WinFormsTestHelper.FindByName<Button>(form, "btnSubmitOrder"));
                foreach (string text in new[] { "Order History", "Sales Report", "End of Day", "Settings", "About" })
                {
                    Button b = WinFormsTestHelper.EnumerateControls<Button>(form).First(x => x.Text.Contains(text));
                    Assert.IsTrue(sequence.IndexOf(b) > lastTabButton, text + " must come after the tab contents.");
                }
            });
        }

        [TestMethod]
        public void EnterKey_AcceptButtons_NeverSubmitOrPay()
        {
            WithForm(form =>
            {
                var tabs = WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1");
                var expected = new[] { "btnConfirmOrder", "btnCheckOut", "btnPay" };
                for (int i = 0; i < expected.Length; i++)
                {
                    tabs.SelectedIndex = i;
                    Assert.AreEqual(expected[i], ((Control)form.AcceptButton).Name);
                    Assert.AreNotEqual("btnSubmitOrder", ((Control)form.AcceptButton).Name);
                    Assert.IsTrue(form.CancelButton == null || ((Control)form.CancelButton).Name == "btnGoBack",
                        "Esc may only step back, never exit or clear.");
                }
            });
        }

        // ---- Focus after a toolbar dialog --------------------------------------------------

        [TestMethod]
        public void ToolbarButton_AfterItsDialogCloses_FocusMovesIntoTheCurrentTab()
        {
            WithForm(form =>
            {
                Button about = WinFormsTestHelper.EnumerateControls<Button>(form).First(x => x.Text == "About");
                form.ActiveControl = about;
                Assert.AreSame(about, form.ActiveControl, "Setup: the toolbar button holds focus.");

                using (new WinFormsTestHelper.DialogAutoCloser("About Pizza Express"))
                    about.PerformClick();
                WinFormsTestHelper.PumpEvents();

                Assert.AreNotSame(about, form.ActiveControl, "Enter must not reopen the About dialog.");
                var tabs = WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1");
                Assert.IsNotNull(form.ActiveControl);
                Assert.IsTrue(tabs.SelectedTab.Contains(form.ActiveControl),
                    "Focus belongs to the selected tab, not " + form.ActiveControl.Name);
            });
        }

        [TestMethod]
        public void ToolbarButton_WhenFocusWasElsewhere_FocusIsLeftAlone()
        {
            WithForm(form =>
            {
                Button about = WinFormsTestHelper.EnumerateControls<Button>(form).First(x => x.Text == "About");
                TextBox name = WinFormsTestHelper.FindByName<TextBox>(form, "txtFirstName");
                var tabs = WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1");
                tabs.SelectedIndex = 2;
                form.ActiveControl = name;

                using (new WinFormsTestHelper.DialogAutoCloser("About Pizza Express"))
                    about.PerformClick();
                WinFormsTestHelper.PumpEvents();

                Assert.AreSame(name, form.ActiveControl, "Typing position must not be stolen.");
            });
        }

        // ---- Status and live total agree after an order is finished or cleared -----------------

        // Two pizzas, so the cart total differs from the single default pizza the next order starts with.
        private static void AddDefaultPizzaToCart(Form1 form)
        {
            WinFormsTestHelper.FindByName<NumericUpDown>(form, "nudPizzaQty").Value = 2;
            using (new WinFormsTestHelper.DialogAutoCloser("Pizza Added"))
                WinFormsTestHelper.FindByName<Button>(form, "btnAddPizzaToCart").PerformClick();
            WinFormsTestHelper.PumpEvents();
        }

        private static void AssertStatusAndLiveTotalAgree(Form1 form, string expectedAmount, string when)
        {
            string status = StatusText(form);
            Assert.AreEqual(expectedAmount, LiveAmount(form), "The live total after " + when);
            Assert.AreEqual("Cart is empty - current pizza " + expectedAmount, status,
                "The status text after " + when + " must quote the same amount as the live total.");
        }

        [TestMethod]
        public void LiveTotal_AfterTheFormIsResetForTheNextOrder_AgreesWithTheStatusText()
        {
            WithForm(form =>
            {
                string freshAmount = LiveAmount(form);
                AddDefaultPizzaToCart(form);
                Assert.AreNotEqual(freshAmount, LiveAmount(form), "Test setup: the cart total differs from the default pizza.");

                // The reset that runs after a submitted order and "place another order?" = Yes.
                var reset = typeof(Form1).GetMethod("ResetFullForm",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                reset.Invoke(form, null);
                WinFormsTestHelper.PumpEvents();

                AssertStatusAndLiveTotalAgree(form, freshAmount, "the form is reset after Submit");
            });
        }

        [TestMethod]
        public void LiveTotal_AfterClearOrder_AgreesWithTheStatusText()
        {
            WithForm(form =>
            {
                string freshAmount = LiveAmount(form);
                AddDefaultPizzaToCart(form);

                using (new WinFormsTestHelper.DialogAutoCloser("Clear Order"))
                {
                    var clear = typeof(Form1).GetMethod("btnClearOrder_Click",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    clear.Invoke(form, new object[] { form, EventArgs.Empty });
                }
                WinFormsTestHelper.PumpEvents();

                AssertStatusAndLiveTotalAgree(form, freshAmount, "Clear Order");
            });
        }

        // ---- Enter in the promo box applies the promo, never presses Pay -----------------------

        [TestMethod]
        public void EnterInThePromoBox_AppliesThePromoAndDoesNotPressPay()
        {
            WithForm(form =>
            {
                AddDefaultPizzaToCart(form);
                var tabs = WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1");
                tabs.SelectedIndex = 2;
                WinFormsTestHelper.PumpEvents();
                var promo = WinFormsTestHelper.FindByName<TextBox>(form, "txtPromoCode");
                promo.Text = "PIZZA10";
                promo.Focus();
                Assert.IsTrue(promo.Focused, "Test setup: the promo box must have the focus.");

                int payClicks = 0;
                var pay = WinFormsTestHelper.FindByName<Button>(form, "btnPay");
                pay.Click += (s, e) => payClicks++;

                var processCmdKey = typeof(Form1).GetMethod("ProcessCmdKey",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var msg = new Message();
                var args = new object[] { msg, Keys.Enter };
                bool handled = (bool)processCmdKey.Invoke(form, args);
                WinFormsTestHelper.PumpEvents();

                Assert.IsTrue(handled, "Enter in the promo box must be consumed by the promo handler.");
                Assert.AreEqual("PIZZA10", WinFormsTestHelper.GetPrivateField<string>(form, "_appliedPromoCode"));
                Assert.AreEqual(0, payClicks, "Enter in the promo box must not press Pay.");
                Assert.IsFalse(WinFormsTestHelper.FindByName<Button>(form, "btnSubmitOrder").Enabled,
                    "Nothing was paid, so Submit stays disabled.");
            });
        }

        [TestMethod]
        public void EnterElsewhereOnThePaymentTab_StillFollowsTheAcceptButton()
        {
            WithForm(form =>
            {
                var tabs = WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1");
                tabs.SelectedIndex = 2;
                WinFormsTestHelper.PumpEvents();
                WinFormsTestHelper.FindByName<TextBox>(form, "txtFirstName").Focus();

                var processCmdKey = typeof(Form1).GetMethod("ProcessCmdKey",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                bool handled = (bool)processCmdKey.Invoke(form, new object[] { new Message(), Keys.Enter });

                Assert.IsFalse(handled, "Only the promo box takes Enter itself; other fields keep the AcceptButton behaviour.");
                Assert.AreEqual("btnPay", ((Control)form.AcceptButton).Name);
            });
        }

        // ---- Promo controls ----------------------------------------------------------------

        [TestMethod]
        public void PromoControls_UseTheSameFontAsThePaymentCard()
        {
            WithForm(form =>
            {
                var cardFont = WinFormsTestHelper.FindByName<TextBox>(form, "txtAmountDue").Font;
                var promoLabel = WinFormsTestHelper.EnumerateControls<Label>(form).First(l => l.Text == "Promo code:");
                foreach (Control c in new Control[]
                {
                    promoLabel,
                    WinFormsTestHelper.FindByName<Button>(form, "btnApplyPromo"),
                    WinFormsTestHelper.FindByName<TextBox>(form, "txtPromoCode"),
                })
                {
                    Assert.AreEqual(cardFont.FontFamily.Name, c.Font.FontFamily.Name, c.Name + " font family");
                    Assert.AreEqual(cardFont.SizeInPoints, c.Font.SizeInPoints, 0.01f, c.Name + " font size");
                    Assert.AreEqual(cardFont.Bold, c.Font.Bold, c.Name + " bold");
                }
            });
        }
    }
}
