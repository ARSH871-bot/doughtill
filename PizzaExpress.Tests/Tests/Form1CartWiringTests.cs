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

        // ── Phase 3A: Increase quantity ───────────────────────────────────────────

        [TestMethod]
        public void ContextMenuIncrease_RaisesQuantityAndTotal()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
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

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;
                        WinFormsTestHelper.PumpEvents();
                        Guid id = (Guid)lvOrder.Items[0].Tag;

                        int     qtyBefore   = cartState.Lines.First(l => l.Id == id).Quantity;
                        decimal totalBefore = cartState.GetTotals().Total;

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var menuIncrease = (ToolStripMenuItem)ctxMenu.Items.Find("menuIncreaseQty", false)[0];
                        var onClick = typeof(ToolStripItem).GetMethod(
                            "OnClick", BindingFlags.NonPublic | BindingFlags.Instance);
                        onClick.Invoke(menuIncrease, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(qtyBefore + 1, cartState.Lines.First(l => l.Id == id).Quantity,
                            "Increase quantity should raise the line quantity by 1.");
                        Assert.IsTrue(cartState.GetTotals().Total > totalBefore,
                            "Increase quantity should raise the cart total.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Phase 3A: Decrease quantity (floors at 1, greys out at qty 1) ──────────

        [TestMethod]
        public void ContextMenuDecrease_FloorsAtOne_AndGreysOutAtQtyOne()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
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

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;
                        WinFormsTestHelper.PumpEvents();
                        Guid id = (Guid)lvOrder.Items[0].Tag;

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var menuDecrease = (ToolStripMenuItem)ctxMenu.Items.Find("menuDecreaseQty", false)[0];
                        var onOpening = typeof(ToolStripDropDown).GetMethod(
                            "OnOpening", BindingFlags.NonPublic | BindingFlags.Instance);
                        var onClick = typeof(ToolStripItem).GetMethod(
                            "OnClick", BindingFlags.NonPublic | BindingFlags.Instance);

                        // At qty 1, Decrease is greyed out.
                        onOpening.Invoke(ctxMenu, new object[] { new System.ComponentModel.CancelEventArgs() });
                        Assert.IsFalse(menuDecrease.Enabled, "Decrease should be disabled at qty 1.");

                        // Raise to qty 2, then Decrease is enabled and floors back to 1.
                        cartState.Increment(id);
                        WinFormsTestHelper.PumpEvents();
                        onOpening.Invoke(ctxMenu, new object[] { new System.ComponentModel.CancelEventArgs() });
                        Assert.IsTrue(menuDecrease.Enabled, "Decrease should be enabled at qty 2.");

                        onClick.Invoke(menuDecrease, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(1, cartState.Lines.First(l => l.Id == id).Quantity,
                            "Decrease should reduce qty 2 -> 1.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Phase 3A: Duplicate line ───────────────────────────────────────────────

        [TestMethod]
        public void ContextMenuDuplicate_AddsMatchingLine()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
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

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;
                        WinFormsTestHelper.PumpEvents();
                        Guid id = (Guid)lvOrder.Items[0].Tag;

                        var src       = cartState.Lines.First(l => l.Id == id);
                        string srcName = src.Name;
                        int    srcQty  = src.Quantity;
                        int    countBefore = cartState.Lines.Count;

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var menuDuplicate = (ToolStripMenuItem)ctxMenu.Items.Find("menuDuplicateLine", false)[0];
                        var onClick = typeof(ToolStripItem).GetMethod(
                            "OnClick", BindingFlags.NonPublic | BindingFlags.Instance);
                        onClick.Invoke(menuDuplicate, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(countBefore + 1, cartState.Lines.Count,
                            "Duplicate should add exactly one line.");
                        Assert.IsTrue(
                            cartState.Lines.Any(l => l.Id != id && l.Name == srcName && l.Quantity == srcQty),
                            "Duplicate should add a line matching the source's Name and Quantity with a new Id.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Phase 3B-1: notes ───────────────────────────────────────────────────

        [TestMethod]
        public void ApplyLineNotes_SetsCartLineNotes_AndRendersIndentedSubRow()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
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

                        Guid id = cartState.Lines[0].Id;

                        typeof(Form1).GetMethod("ApplyLineNotes", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(form, new object[] { id, new List<string> { "No onion", "Extra hot" }, "ring on arrival" });
                        WinFormsTestHelper.PumpEvents();

                        CollectionAssert.AreEqual(new[] { "No onion", "Extra hot" }, cartState.Lines[0].NoteChips.ToArray());
                        Assert.AreEqual("ring on arrival", cartState.Lines[0].FreeTextNote);

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        bool hasNoteRow = lvOrder.Items.Cast<ListViewItem>()
                            .Any(i => i.Text.Contains("No onion, Extra hot - ring on arrival"));
                        Assert.IsTrue(hasNoteRow, "An indented note sub-row should render for the noted line.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        [TestMethod]
        public void EditNotesMenuItem_ExistsAndEnablesOnSelection()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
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

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var edit = (ToolStripMenuItem)ctxMenu.Items.Find("menuEditNotes", false)[0];

                        typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(ctxMenu, new object[] { new System.ComponentModel.CancelEventArgs() });

                        Assert.IsTrue(edit.Enabled, "Edit notes should be enabled when a line is selected.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Phase 3B-2a: group-aware cart actions ────────────────────────────────

        [TestMethod]
        public void ContextMenuDuplicate_OnToppedPizza_DuplicatesWholeGroup()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<CheckBox>(form, "cbExtraCheese").Checked     = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(2, cartState.Lines.Count, "base + topping");
                        Assert.IsTrue(cartState.Lines.All(l => l.GroupId != null), "both lines grouped");
                        var gid = cartState.Lines[0].GroupId;
                        Assert.IsTrue(cartState.Lines.All(l => l.GroupId == gid), "both share one GroupId");

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true; // base row

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var dup = (ToolStripMenuItem)ctxMenu.Items.Find("menuDuplicateLine", false)[0];
                        typeof(ToolStripItem).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(dup, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(4, cartState.Lines.Count, "duplicating a topped pizza duplicates base + topping");
                        var cloneGroupIds = cartState.Lines.Where(l => l.GroupId != gid)
                                                           .Select(l => l.GroupId).Distinct().ToList();
                        Assert.AreEqual(1, cloneGroupIds.Count, "the two clones share exactly one new GroupId");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        [TestMethod]
        public void ContextMenuRemove_OnToppedPizza_FromToppingRow_RemovesWholeGroup()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<CheckBox>(form, "cbExtraCheese").Checked     = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();
                        Assert.AreEqual(2, cartState.Lines.Count);

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        Guid topId = cartState.Lines.First(l => l.Kind == "topping").Id;
                        foreach (ListViewItem it in lvOrder.Items)
                            if (it.Tag is Guid g && g == topId) { it.Selected = true; break; }

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var rem = (ToolStripMenuItem)ctxMenu.Items.Find("menuRemoveItem", false)[0];
                        typeof(ToolStripItem).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(rem, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(0, cartState.Lines.Count, "removing via the topping row removes the whole group");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        [TestMethod]
        public void ContextMenuQuantity_OnToppedPizza_ScalesGroupTogether_AndGreysDecreaseAtOne()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<CheckBox>(form, "cbExtraCheese").Checked     = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();
                        Assert.AreEqual(2, cartState.Lines.Count);

                        Guid baseId = cartState.Lines.First(l => l.Kind == "pizza").Id;
                        Guid topId  = cartState.Lines.First(l => l.Kind == "topping").Id;

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        // RefreshLvOrderFromCartState clears selection on every action, so re-select the base row each time.
                        Action selectBase = () =>
                        {
                            foreach (ListViewItem it in lvOrder.Items)
                                it.Selected = it.Tag is Guid g && g == baseId;
                        };

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var inc = (ToolStripMenuItem)ctxMenu.Items.Find("menuIncreaseQty", false)[0];
                        var dec = (ToolStripMenuItem)ctxMenu.Items.Find("menuDecreaseQty", false)[0];
                        var onClick   = typeof(ToolStripItem).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance);
                        var onOpening = typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance);

                        // Increase: base AND topping go to 2
                        selectBase();
                        onClick.Invoke(inc, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();
                        Assert.AreEqual(2, cartState.Lines.First(l => l.Id == baseId).Quantity, "base quantity rises");
                        Assert.AreEqual(2, cartState.Lines.First(l => l.Id == topId).Quantity, "topping scales with base");

                        // Decrease: base AND topping back to 1
                        selectBase();
                        onClick.Invoke(dec, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();
                        Assert.AreEqual(1, cartState.Lines.First(l => l.Id == baseId).Quantity, "base quantity falls");
                        Assert.AreEqual(1, cartState.Lines.First(l => l.Id == topId).Quantity, "topping tracks base");

                        // At base quantity 1, Decrease greys out via CanDecrementLineOrGroup
                        selectBase();
                        onOpening.Invoke(ctxMenu, new object[] { new System.ComponentModel.CancelEventArgs() });
                        Assert.IsFalse(dec.Enabled, "Decrease greyed out at base quantity 1");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        [TestMethod]
        public void ConfirmToppedPizzaQty3_ReviewSubtotalReflectsBaseAndToppingScaled()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<CheckBox>(form, "cbExtraCheese").Checked     = true;
                        WinFormsTestHelper.FindByName<NumericUpDown>(form, "nudPizzaQty").Value     = 3;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        // Large x3 = 30.00 + Extra Cheese x3 = 2.25 -> subtotal 32.25
                        Assert.AreEqual(32.25m, cartState.GetTotals().Subtotal);
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── v2.77: Review totals and checkout money come from CartState only ──────

        [TestMethod]
        public void ContextMenuIncrease_UpdatesReviewTotalsAndAmountDue()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                SelectRow(form, 0);
                ClickMenu(form, "menuIncreaseQty");

                Assert.AreEqual("$20.00", TextOf(form, "txtSubtotal"), "Review subtotal must follow the cart.");
                Assert.AreEqual("$3.00",  TextOf(form, "txtTax"),      "Review GST must follow the cart.");
                Assert.AreEqual("$23.00", TextOf(form, "txtTotalDue"), "Review total must follow the cart.");

                WinFormsTestHelper.FindByName<Button>(form, "btnCheckOut").PerformClick();
                WinFormsTestHelper.PumpEvents();
                Assert.AreEqual("$23.00", TextOf(form, "txtAmountDue"), "Checkout must ask for the current total.");
            });
        }

        [TestMethod]
        public void ContextMenuRemove_UpdatesReviewTotals()
        {
            RunWithForm((form, repo, cartState) =>
            {
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                WinFormsTestHelper.FindByName<CheckBox>(form, "cbCoke").Checked = true;
                WinFormsTestHelper.FindByName<TextBox>(form, "txtQtyCoke").Text = "2";
                WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                WinFormsTestHelper.PumpEvents();
                Assert.AreEqual("$12.90", TextOf(form, "txtSubtotal"));

                SelectRow(form, RowIndexOf(form, "Coke - Can"));
                ClickMenu(form, "menuRemoveItem");

                Assert.AreEqual("$10.00", TextOf(form, "txtSubtotal"), "Removing a line must update the review subtotal.");
                Assert.AreEqual("$11.50", TextOf(form, "txtTotalDue"));
            });
        }

        [TestMethod]
        public void StaleAmount_AfterIncrease_IsRejectedAtPay()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                SelectRow(form, 0);
                ClickMenu(form, "menuIncreaseQty");
                GoToCheckoutWithCustomer(form);

                WinFormsTestHelper.FindByName<ComboBox>(form, "cboPaymentMethod").SelectedItem = "Cash";
                WinFormsTestHelper.FindByName<TextBox>(form, "txtAmountPaid").Text = "11.50";
                using (new WinFormsTestHelper.DialogAutoCloser("Payment Error"))
                    WinFormsTestHelper.FindByName<Button>(form, "btnPay").PerformClick();
                WinFormsTestHelper.PumpEvents();

                Assert.IsFalse(WinFormsTestHelper.FindByName<Button>(form, "btnSubmitOrder").Enabled,
                    "Paying the pre-edit total (11.50) for a 23.00 cart must be rejected.");
                Assert.AreEqual(0, repo.LoadAll().Count);
            });
        }

        [TestMethod]
        public void EditAfterPayValidated_ReturnViaTabHeader_SubmitBlocked()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                GoToCheckoutWithCustomer(form);
                WinFormsTestHelper.FindByName<ComboBox>(form, "cboPaymentMethod").SelectedItem = "Cash";
                WinFormsTestHelper.FindByName<TextBox>(form, "txtAmountPaid").Text = "11.50";
                WinFormsTestHelper.FindByName<Button>(form, "btnPay").PerformClick();
                WinFormsTestHelper.PumpEvents();
                var btnSubmit = WinFormsTestHelper.FindByName<Button>(form, "btnSubmitOrder");
                Assert.IsTrue(btnSubmit.Enabled, "Precondition: payment validated.");

                var tabs = WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1");
                tabs.SelectedIndex = 1;
                WinFormsTestHelper.PumpEvents();
                SelectRow(form, 0);
                ClickMenu(form, "menuIncreaseQty");
                tabs.SelectedIndex = 2;
                WinFormsTestHelper.PumpEvents();

                Assert.IsFalse(btnSubmit.Enabled, "Editing the cart must invalidate the validated payment.");

                var submit = typeof(Form1).GetMethod("btnSubmitOrder_Click", BindingFlags.NonPublic | BindingFlags.Instance);
                using (new WinFormsTestHelper.DialogAutoCloser("Payment"))
                    submit.Invoke(form, new object[] { form, EventArgs.Empty });
                WinFormsTestHelper.PumpEvents();
                Assert.AreEqual(0, repo.LoadAll().Count, "Submit must not save an order whose payment no longer matches.");
            });
        }

        [TestMethod]
        public void CheckOut_WhenNoPizzaLeft_IsRefused()
        {
            RunWithForm((form, repo, cartState) =>
            {
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                WinFormsTestHelper.FindByName<CheckBox>(form, "cbCoke").Checked = true;
                WinFormsTestHelper.FindByName<TextBox>(form, "txtQtyCoke").Text = "1";
                WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                WinFormsTestHelper.PumpEvents();

                SelectRow(form, 0);
                ClickMenu(form, "menuRemoveItem");

                using (new WinFormsTestHelper.DialogAutoCloser("Order Error"))
                    WinFormsTestHelper.FindByName<Button>(form, "btnCheckOut").PerformClick();
                WinFormsTestHelper.PumpEvents();

                Assert.AreEqual(1, WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1").SelectedIndex,
                    "Check Out must refuse a cart with no pizza, like Confirm does.");
            });
        }

        [TestMethod]
        public void PromoThenCash_RecordsCashAndDiscount()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                SelectRow(form, 0);
                ClickMenu(form, "menuIncreaseQty");
                GoToCheckoutWithCustomer(form);

                ApplyPromo(form, "PIZZA10");
                Assert.AreEqual("$20.70", TextOf(form, "txtAmountDue"), "Promo applies to the current cart.");
                PayCash(form, "20.70");
                WinFormsTestHelper.FindByName<Button>(form, "btnSubmitOrder").PerformClick();
                WinFormsTestHelper.PumpEvents();

                var record = repo.LoadAll().Single();
                Assert.AreEqual("Cash", record.PaymentMethod, "Cash taken on a promo order is recorded as cash.");
                Assert.AreEqual("PIZZA10", record.DiscountDescription);
                Assert.AreEqual(20.00m, record.Subtotal);
                Assert.AreEqual(2.00m,  record.Discount);
                Assert.AreEqual(2.70m,  record.Tax);
                Assert.AreEqual(20.70m, record.Total);
            });
        }

        // ── v2.78: Edit pizza (Phase 3B-2b) ───────────────────────────────────────

        private static PizzaChoice Choice(PizzaSize size, CrustType crust, int qty, params string[] toppings)
            => new PizzaChoice { Size = size, Crust = crust, Quantity = qty, Toppings = toppings };

        private static bool EditPizzaEnabledFor(Form1 form, int row)
        {
            SelectRow(form, row);
            var ctx = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
            typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(ctx, new object[] { new System.ComponentModel.CancelEventArgs() });
            return ctx.Items.Find("menuEditPizza", false)[0].Enabled;
        }

        [TestMethod]
        public void EditPizzaMenu_EnabledForPizzaAndNoteRows_DisabledForDrinks()
        {
            RunWithForm((form, repo, cartState) =>
            {
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                WinFormsTestHelper.FindByName<CheckBox>(form, "cbCoke").Checked = true;
                WinFormsTestHelper.FindByName<TextBox>(form, "txtQtyCoke").Text = "1";
                WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                WinFormsTestHelper.PumpEvents();
                form.ApplyLineNotes(cartState.Lines[0].Id, new[] { "Well done" }, string.Empty);

                Assert.IsTrue(EditPizzaEnabledFor(form, 0), "Pizza row.");
                Assert.IsTrue(EditPizzaEnabledFor(form, 1), "The pizza's note sub-row targets the same pizza.");
                Assert.IsFalse(EditPizzaEnabledFor(form, RowIndexOf(form, "Coke - Can")), "Drinks are not pizzas.");
            });
        }

        [TestMethod]
        public void MenuEditPizza_OpensDialog_CancelLeavesCartUnchanged()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                SelectRow(form, 0);
                string before = string.Join("|", cartState.Lines.Select(l => l.Name + "x" + l.Quantity));

                using (new WinFormsTestHelper.DialogAutoCloser("Edit pizza"))
                    ClickMenu(form, "menuEditPizza");

                Assert.AreEqual(before, string.Join("|", cartState.Lines.Select(l => l.Name + "x" + l.Quantity)));
                Assert.AreEqual("$11.50", TextOf(form, "txtTotalDue"));
            });
        }

        [TestMethod]
        public void ApplyPizzaEdit_ReplacesPizzaInPlace_AndUpdatesReviewTotals()
        {
            RunWithForm((form, repo, cartState) =>
            {
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                WinFormsTestHelper.FindByName<CheckBox>(form, "cbCoke").Checked = true;
                WinFormsTestHelper.FindByName<TextBox>(form, "txtQtyCoke").Text = "1";
                WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                WinFormsTestHelper.PumpEvents();
                Guid g = cartState.Lines[0].GroupId.Value;

                form.ApplyPizzaEdit(g, Choice(PizzaSize.Medium, CrustType.Cheesy, 2, "Pepperoni"));

                var lv = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                Assert.AreEqual("Cheesy Crust Medium Pizza", lv.Items[0].Text, "The edited pizza stays first.");
                Assert.AreEqual("Coke - Can", lv.Items[lv.Items.Count - 1].Text);
                Assert.AreEqual("$16.95", TextOf(form, "txtSubtotal"), "7.00x2 + 0.75x2 + 1.45");
            });
        }

        [TestMethod]
        public void ApplyPizzaEdit_AfterPayValidated_DisablesSubmit()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                Guid g = cartState.Lines[0].GroupId.Value;
                GoToCheckoutWithCustomer(form);
                WinFormsTestHelper.FindByName<ComboBox>(form, "cboPaymentMethod").SelectedItem = "Cash";
                WinFormsTestHelper.FindByName<TextBox>(form, "txtAmountPaid").Text = "11.50";
                WinFormsTestHelper.FindByName<Button>(form, "btnPay").PerformClick();
                WinFormsTestHelper.PumpEvents();
                var btnSubmit = WinFormsTestHelper.FindByName<Button>(form, "btnSubmitOrder");
                Assert.IsTrue(btnSubmit.Enabled, "Precondition: payment validated.");

                form.ApplyPizzaEdit(g, Choice(PizzaSize.ExtraLarge, CrustType.Normal, 1));

                Assert.IsFalse(btnSubmit.Enabled, "Editing a pizza must invalidate the validated payment.");
            });
        }

        [TestMethod]
        public void EditedPizza_IsChargedReceiptedAndPersisted()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                form.ApplyPizzaEdit(cartState.Lines[0].GroupId.Value, Choice(PizzaSize.Medium, CrustType.Cheesy, 2, "Pepperoni"));
                Assert.AreEqual("$17.83", TextOf(form, "txtTotalDue"), "15.50 + 15% GST (2.325 rounds to 2.33)");

                GoToCheckoutWithCustomer(form);
                WinFormsTestHelper.FindByName<ComboBox>(form, "cboPaymentMethod").SelectedItem = "Cash";
                WinFormsTestHelper.FindByName<TextBox>(form, "txtAmountPaid").Text = "17.83";
                WinFormsTestHelper.FindByName<Button>(form, "btnPay").PerformClick();
                WinFormsTestHelper.PumpEvents();
                WinFormsTestHelper.FindByName<Button>(form, "btnSubmitOrder").PerformClick();
                WinFormsTestHelper.PumpEvents();

                var record = repo.LoadAll().Single();
                Assert.AreEqual(17.83m, record.Total);
                Assert.IsTrue(record.Lines.Any(l => l.Item == "Cheesy Crust Medium Pizza" && l.Quantity == 2));
                Assert.IsTrue(record.Lines.Any(l => l.Item == "  Pepperoni Toppings" && l.Quantity == 2));
                Assert.IsFalse(record.Lines.Any(l => l.Item.Contains("Large")), "The original pizza must not be saved.");
                StringAssert.Contains(WinFormsTestHelper.GetPrivateField<string>(form, "_lastReceiptText"), "Cheesy Crust Medium Pizza");
            });
        }

        // ── v2.80: stale-backup warning in the main status bar ───────────────────

        private static ToolStripStatusLabel BackupWarning(Form1 form)
            => (ToolStripStatusLabel)typeof(Form1)
                .GetField("_backupWarningLabel", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(form);

        [TestMethod]
        public void StatusBar_WarnsWhenBackupsAreMissing_AndStaysQuietWhenFresh()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var settings = new SettingsRepository(tempDir);
                    using (var form = new Form1(new OrderRepository(tempDir), new CartService(settings), settings,
                                                showReceiptDialogs: false, dataDirectory: tempDir))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();
                        var warning = BackupWarning(form);
                        Assert.IsNotNull(warning, "No backup exists yet, so the owner must see a warning.");
                        StringAssert.Contains(warning.Text, "no backups yet");
                    }

                    DatabaseBackupService.RunAutoBackup(tempDir);   // today's backup now exists
                    using (var form = new Form1(new OrderRepository(tempDir), new CartService(settings), settings,
                                                showReceiptDialogs: false, dataDirectory: tempDir))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();
                        Assert.IsNull(BackupWarning(form), "Fresh backups: no warning.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── v2.79: the cart is the source of truth; Confirm appends ──────────────

        private static void StageLargePizza(Form1 form)
        {
            WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked = true;
            using (new WinFormsTestHelper.DialogAutoCloser("Pizza Added"))
                WinFormsTestHelper.FindByName<Button>(form, "btnAddPizzaToCart").PerformClick();
            WinFormsTestHelper.PumpEvents();
        }

        private static void Confirm(Form1 form)
        {
            WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
            WinFormsTestHelper.PumpEvents();
        }

        private static void OrderAgain(Form1 form)
        {
            WinFormsTestHelper.FindByName<Button>(form, "btnOrderAgain").PerformClick();
            WinFormsTestHelper.PumpEvents();
        }

        private static void TickDrink(Form1 form, string checkBox, string qtyBox, string qty)
        {
            WinFormsTestHelper.FindByName<CheckBox>(form, checkBox).Checked = true;
            WinFormsTestHelper.FindByName<TextBox>(form, qtyBox).Text = qty;
        }

        [TestMethod]
        public void StageThenConfirm_AddsOnlyTheStagedPizza()
        {
            RunWithForm((form, repo, cartState) =>
            {
                StageLargePizza(form);
                Confirm(form);

                var pizzas = cartState.Lines.Where(l => l.Kind == "pizza").ToList();
                Assert.AreEqual(1, pizzas.Count, "The reset Small/Normal on screen must not be added uninvited.");
                Assert.AreEqual("Normal Crust Large Pizza", pizzas[0].Name);
            });
        }

        [TestMethod]
        public void ReviewRemoval_SurvivesOrderAgainAndConfirm()
        {
            RunWithForm((form, repo, cartState) =>
            {
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked = true;
                TickDrink(form, "cbCoke", "txtQtyCoke", "1");
                Confirm(form);
                SelectRow(form, RowIndexOf(form, "Coke - Can"));
                ClickMenu(form, "menuRemoveItem");

                OrderAgain(form);
                Confirm(form);

                Assert.IsFalse(cartState.Lines.Any(l => l.Name == "Coke - Can"), "A removed item must stay removed.");
                Assert.AreEqual(1, cartState.Lines.Count(l => l.Kind == "pizza"));
            });
        }

        [TestMethod]
        public void EditedPizza_SurvivesOrderAgainAndConfirm()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                form.ApplyPizzaEdit(cartState.Lines[0].GroupId.Value, Choice(PizzaSize.Medium, CrustType.Cheesy, 1));

                OrderAgain(form);
                Confirm(form);

                Assert.AreEqual("Cheesy Crust Medium Pizza", cartState.Lines[0].Name);
                Assert.IsFalse(cartState.Lines.Any(l => l.Name.Contains("Large")), "The original pizza must not come back.");
            });
        }

        [TestMethod]
        public void OrderAgain_AddDrink_MergesIntoExistingLine()
        {
            RunWithForm((form, repo, cartState) =>
            {
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked = true;
                TickDrink(form, "cbCoke", "txtQtyCoke", "2");
                Confirm(form);

                OrderAgain(form);
                TickDrink(form, "cbCoke", "txtQtyCoke", "1");
                Confirm(form);

                var cokes = cartState.Lines.Where(l => l.Name == "Coke - Can").ToList();
                Assert.AreEqual(1, cokes.Count);
                Assert.AreEqual(3, cokes[0].Quantity);
                Assert.AreEqual(1, cartState.Lines.Count(l => l.Kind == "pizza"), "Adding a drink must not add a pizza.");
            });
        }

        [TestMethod]
        public void FreshOrder_ConfirmOnDefaults_AddsOneSmallPizza()
        {
            RunWithForm((form, repo, cartState) =>
            {
                Confirm(form);

                var pizzas = cartState.Lines.Where(l => l.Kind == "pizza").ToList();
                Assert.AreEqual(1, pizzas.Count);
                Assert.AreEqual("Normal Crust Small Pizza", pizzas[0].Name);
            });
        }

        [TestMethod]
        public void ConfirmWithNothingNew_ReturnsToReviewUnchanged()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);

                OrderAgain(form);
                Confirm(form);

                Assert.AreEqual(1, WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1").SelectedIndex);
                Assert.AreEqual(1, cartState.Lines.Count);
                Assert.AreEqual("$11.50", TextOf(form, "txtTotalDue"));
            });
        }

        [TestMethod]
        public void InvalidConfirm_LeavesExistingCartUntouched()
        {
            RunWithForm((form, repo, cartState) =>
            {
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked = true;
                TickDrink(form, "cbCoke", "txtQtyCoke", "1");
                Confirm(form);
                SelectRow(form, 0);
                ClickMenu(form, "menuRemoveItem");     // only the Coke is left
                OrderAgain(form);
                TickDrink(form, "cbWater", "txtQtyWater", "1");

                using (new WinFormsTestHelper.DialogAutoCloser("Order Error"))
                    Confirm(form);

                Assert.AreEqual(1, cartState.Lines.Count, "A refused Confirm adds nothing.");
                Assert.AreEqual("Coke - Can", cartState.Lines[0].Name);
                Assert.IsTrue(WinFormsTestHelper.FindByName<CheckBox>(form, "cbWater").Checked,
                    "The operator's pending selection stays so they can fix it.");
            });
        }

        [TestMethod]
        public void ConfirmResetsOrderTabSelections()
        {
            RunWithForm((form, repo, cartState) =>
            {
                WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked = true;
                WinFormsTestHelper.FindByName<CheckBox>(form, "cbPepperoni").Checked = true;
                TickDrink(form, "cbCoke", "txtQtyCoke", "2");

                Confirm(form);

                Assert.IsFalse(WinFormsTestHelper.FindByName<CheckBox>(form, "cbCoke").Checked);
                Assert.AreEqual(string.Empty, TextOf(form, "txtQtyCoke"));
                Assert.IsFalse(WinFormsTestHelper.FindByName<CheckBox>(form, "cbPepperoni").Checked);
                Assert.IsTrue(WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeSmall").Checked);
            });
        }

        [TestMethod]
        public void LiveTotal_AfterStaging_IncludesOnlyCartAndPendingItems()
        {
            RunWithForm((form, repo, cartState) =>
            {
                StageLargePizza(form);

                var label = WinFormsTestHelper.GetPrivateField<ToolStripStatusLabel>(form, "_liveTotalLabel");
                StringAssert.Contains(label.Text, "$11.50", "Large $10.00 + GST; no phantom Small pizza.");
            });
        }

        // ── v2.81: promo codes are a discount; big discounts need the PIN ─────────

        private static void ApplyPromo(Form1 form, string code)
        {
            WinFormsTestHelper.FindByName<TextBox>(form, "txtPromoCode").Text = code;
            WinFormsTestHelper.FindByName<Button>(form, "btnApplyPromo").PerformClick();
            WinFormsTestHelper.PumpEvents();
        }

        private static void PayCash(Form1 form, string amount)
        {
            WinFormsTestHelper.FindByName<ComboBox>(form, "cboPaymentMethod").SelectedItem = "Cash";
            WinFormsTestHelper.FindByName<TextBox>(form, "txtAmountPaid").Text = amount;
            WinFormsTestHelper.FindByName<Button>(form, "btnPay").PerformClick();
            WinFormsTestHelper.PumpEvents();
        }

        [TestMethod]
        public void BigPromo_PinCancelled_NotApplied()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var settings = new SettingsRepository(tempDir);
                    settings.Set("StaffPin", PinSecurity.Protect("1234"));
                    using (var form = new Form1(new OrderRepository(tempDir), new CartService(settings), settings,
                                                showReceiptDialogs: false))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();
                        ConfirmLargePizza(form);
                        GoToCheckoutWithCustomer(form);

                        using (new WinFormsTestHelper.DialogAutoCloser("Staff Login"))
                            ApplyPromo(form, "FREESHIP");

                        Assert.AreEqual("$11.50", TextOf(form, "txtAmountDue"), "100% off must not apply without the PIN.");
                        StringAssert.Contains(WinFormsTestHelper.FindByName<Label>(form, "lblPromoStatus").Text, "PIN");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        [TestMethod]
        public void BigPromo_NoPinConfigured_MakesOrderFree()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                GoToCheckoutWithCustomer(form);
                ApplyPromo(form, "FREESHIP");
                Assert.AreEqual("$0.00", TextOf(form, "txtAmountDue"));

                WinFormsTestHelper.FindByName<ComboBox>(form, "cboPaymentMethod").SelectedItem = "Cash";
                WinFormsTestHelper.FindByName<Button>(form, "btnPay").PerformClick();   // nothing to pay: blank amount is fine
                WinFormsTestHelper.PumpEvents();
                WinFormsTestHelper.FindByName<Button>(form, "btnSubmitOrder").PerformClick();
                WinFormsTestHelper.PumpEvents();

                var record = repo.LoadAll().Single();
                Assert.AreEqual(0.00m, record.Total);
                Assert.AreEqual(10.00m, record.Discount);
                Assert.AreEqual("FREESHIP", record.DiscountDescription);
            });
        }

        [TestMethod]
        public void Promo_SurvivesCartEdit_AndRetotals()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                GoToCheckoutWithCustomer(form);
                ApplyPromo(form, "PIZZA10");
                Assert.AreEqual("$10.35", TextOf(form, "txtAmountDue"));

                var tabs = WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1");
                tabs.SelectedIndex = 1;
                WinFormsTestHelper.PumpEvents();
                SelectRow(form, 0);
                ClickMenu(form, "menuIncreaseQty");
                WinFormsTestHelper.FindByName<Button>(form, "btnCheckOut").PerformClick();
                WinFormsTestHelper.PumpEvents();

                Assert.AreEqual("$20.70", TextOf(form, "txtAmountDue"), "The promo stays applied and re-totals for the bigger order.");
            });
        }

        [TestMethod]
        public void TypingInPromoBox_DropsAppliedPromo()
        {
            RunWithForm((form, repo, cartState) =>
            {
                ConfirmLargePizza(form);
                GoToCheckoutWithCustomer(form);
                ApplyPromo(form, "PIZZA10");

                WinFormsTestHelper.FindByName<TextBox>(form, "txtPromoCode").Text = "PIZZA1";
                WinFormsTestHelper.PumpEvents();

                Assert.AreEqual("$11.50", TextOf(form, "txtAmountDue"), "Editing the code removes the discount until Apply.");
            });
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        private static void RunWithForm(Action<Form1, OrderRepository, CartStateService> body)
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cartState = new CartStateService();
                    using (var form = new Form1(repo, new CartService(settings), settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null, cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();
                        body(form, repo, cartState);
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        private static void ConfirmLargePizza(Form1 form)
        {
            WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
            WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
            WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
            WinFormsTestHelper.PumpEvents();
            Assert.AreEqual("$11.50", TextOf(form, "txtTotalDue"), "Precondition: Large pizza total.");
        }

        private static void GoToCheckoutWithCustomer(Form1 form)
        {
            WinFormsTestHelper.FindByName<Button>(form, "btnCheckOut").PerformClick();
            WinFormsTestHelper.PumpEvents();
            WinFormsTestHelper.FindByName<TextBox>(form, "txtFirstName").Text  = "Jamie";
            WinFormsTestHelper.FindByName<TextBox>(form, "txtLastName").Text   = "Taylor";
            WinFormsTestHelper.FindByName<TextBox>(form, "txtAddress").Text    = "1 Queen Street";
            WinFormsTestHelper.FindByName<TextBox>(form, "txtPostalCode").Text = "1010";
        }

        private static void SelectRow(Form1 form, int index)
        {
            var lv = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
            lv.SelectedItems.Clear();
            lv.Items[index].Selected = true;
            WinFormsTestHelper.PumpEvents();
        }

        private static int RowIndexOf(Form1 form, string itemText)
        {
            var lv = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
            for (int i = 0; i < lv.Items.Count; i++)
                if (lv.Items[i].Text == itemText) return i;
            Assert.Fail($"Row '{itemText}' not found in lvOrder.");
            return -1;
        }

        private static void ClickMenu(Form1 form, string menuName)
        {
            var ctx  = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
            var item = (ToolStripMenuItem)ctx.Items.Find(menuName, false)[0];
            typeof(ToolStripItem).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(item, new object[] { EventArgs.Empty });
            WinFormsTestHelper.PumpEvents();
        }

        private static string TextOf(Form1 form, string textBoxName)
            => WinFormsTestHelper.FindByName<TextBox>(form, textBoxName).Text;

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
