using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [DoNotParallelize]
    [TestClass]
    public class Form1CartWiringTests
    {
        // ── Test 1: ConfirmOrder populates CartState and renders lvOrder from it ──

        [TestMethod]
        public void ConfirmOrder_PopulatesCartState_AndRendersLvOrderFromIt()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo     = new OrderRepository(tempDir);
                    var settings = new SettingsRepository(tempDir);
                    var cart     = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        // CartState should have lines
                        Assert.IsTrue(cartState.Lines.Count > 0,
                            "CartState should have at least one line after Confirm Order.");

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");

                        // lvOrder should match CartState line count
                        Assert.AreEqual(cartState.Lines.Count, lvOrder.Items.Count,
                            "lvOrder.Items.Count must equal cartState.Lines.Count.");

                        // Each lvi.Tag should be a Guid present in cartState.Lines
                        foreach (ListViewItem lvi in lvOrder.Items)
                        {
                            Assert.IsInstanceOfType(lvi.Tag, typeof(Guid),
                                $"lvi '{lvi.Text}' should have a Guid Tag.");
                            Guid id = (Guid)lvi.Tag;
                            Assert.IsTrue(cartState.Lines.Any(l => l.Id == id),
                                $"Tag Guid {id} should be present in CartState.Lines.");
                        }
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Test 2: Remove via context menu updates CartState and lvOrder ─────────

        [TestMethod]
        public void ContextMenuRemove_UpdatesCartState_AndLvOrder()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo     = new OrderRepository(tempDir);
                    var settings = new SettingsRepository(tempDir);
                    var cart     = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        int initialCount = cartState.Lines.Count;
                        Assert.IsTrue(initialCount > 0, "CartState should have items after Confirm Order.");

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;
                        WinFormsTestHelper.PumpEvents();

                        // Fire the context menu Remove item via reflection (same pattern as FormSmokeTests)
                        var ctxMenu    = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var menuRemove = (ToolStripMenuItem)ctxMenu.Items.Find("menuRemoveItem", false)[0];
                        var onClickMethod = typeof(ToolStripItem).GetMethod(
                            "OnClick", BindingFlags.NonPublic | BindingFlags.Instance);
                        onClickMethod.Invoke(menuRemove, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(initialCount - 1, cartState.Lines.Count,
                            "CartState should have one fewer line after context menu Remove.");
                        Assert.AreEqual(cartState.Lines.Count, lvOrder.Items.Count,
                            "lvOrder.Items.Count must still equal cartState.Lines.Count after Remove.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Test 3: Clear order clears CartState and stagedPizzas ─────────────────

        [TestMethod]
        public void ClearOrder_ClearsCartState_AndLvOrder()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo     = new OrderRepository(tempDir);
                    var settings = new SettingsRepository(tempDir);
                    var cart     = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        Assert.IsTrue(cartState.Lines.Count > 0, "CartState should have items after Confirm Order.");

                        // Auto-close the YesNo "Clear Order" dialog with Yes
                        using (new WinFormsTestHelper.DialogAutoCloser("Clear Order"))
                            WinFormsTestHelper.FindByName<Button>(form, "btnClearOrder").PerformClick();

                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(0, cartState.Lines.Count,
                            "CartState should be empty after Clear Order.");
                        Assert.AreEqual(0, WinFormsTestHelper.FindByName<ListView>(form, "lvOrder").Items.Count,
                            "lvOrder should be empty after Clear Order.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Test 4: UpdateStatusBar uses MoneyTruthService total ──────────────────

        [TestMethod]
        public void UpdateStatusBar_UsesMoneyTruthServiceTotal_NotStaleGrossGst()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo     = new OrderRepository(tempDir);
                    var settings = new SettingsRepository(tempDir);
                    var cart     = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        // Large pizza, no toppings, qty=1 -> subtotal = $10.00 (from AppConfig)
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<NumericUpDown>(form, "nudPizzaQty").Value   = 1;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        // Read status label text via reflection
                        var statusLabel = WinFormsTestHelper.GetPrivateField<ToolStripStatusLabel>(form, "_statusLabel");

                        // Expected: subtotal=10.00, GST=1.50, total=11.50
                        decimal expectedTotal = 10.00m + MoneyTruthService.RoundMoney(10.00m * AppConfig.TaxRate);
                        string  expectedFormatted = expectedTotal.ToString("C2", new CultureInfo("en-NZ"));

                        Assert.IsTrue(
                            statusLabel.Text.Contains(expectedFormatted) ||
                            statusLabel.Text.Contains(expectedTotal.ToString("F2")),
                            $"Status bar should contain '{expectedFormatted}' (or F2 equivalent). " +
                            $"Actual: '{statusLabel.Text}'");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Test 5: AddPizzaToCart stages as CartLine (not ListViewItem) ──────────

        [TestMethod]
        public void AddPizzaToCart_StagesAsCartLine_VisibleInCartStateAfterConfirm()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo     = new OrderRepository(tempDir);
                    var settings = new SettingsRepository(tempDir);
                    var cart     = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        // Stage a Large pizza via "Add Pizza to Cart"
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<NumericUpDown>(form, "nudPizzaQty").Value   = 1;

                        using (new WinFormsTestHelper.DialogAutoCloser("Pizza Added"))
                            WinFormsTestHelper.FindByName<Button>(form, "btnAddPizzaToCart").PerformClick();

                        WinFormsTestHelper.PumpEvents();

                        // After staging, clear the pizza selection so ConfirmOrder only uses the staged pizza
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeSmall").Checked   = false;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = false;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = false;
                        WinFormsTestHelper.PumpEvents();

                        // Confirm order — the staged pizza should end up in CartState
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        Assert.IsTrue(cartState.Lines.Count > 0,
                            "CartState should have lines after Confirm Order with staged pizza.");
                        Assert.IsTrue(cartState.Lines.Any(l => l.Kind == "pizza"),
                            "At least one CartLine should have Kind=='pizza'.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        private static string CreateTempDataDirectory()
        {
            string dir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "PizzaExpressCartWiring_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            return dir;
        }

        private static void DeleteTempDataDirectory(string tempDir)
        {
            if (!string.IsNullOrWhiteSpace(tempDir) && System.IO.Directory.Exists(tempDir))
                System.IO.Directory.Delete(tempDir, true);
        }
    }
}
