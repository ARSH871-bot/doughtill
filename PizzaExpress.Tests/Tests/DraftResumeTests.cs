using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using WindowsFormsApplication3;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    /// <summary>v2.83: the unfinished order is offered at start-up and cleared at the right moments.</summary>
    [DoNotParallelize]
    [TestClass]
    public class DraftResumeTests
    {
        private string _dir;

        [TestInitialize]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "PizzaExpressResume_" + Guid.NewGuid().ToString("N"));
            DatabaseMigrator.Run(_dir);
        }

        [TestCleanup]
        public void TearDown()
        {
            SQLiteConnection.ClearAllPools();
            try { Directory.Delete(_dir, true); } catch (IOException) { }
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private static List<CartLine> SavedOrder()
        {
            var choice = new PizzaChoice
            {
                Size = PizzaSize.Large, Crust = CrustType.Normal, Quantity = 2, Toppings = new[] { "Ham" },
            };
            var lines = new List<CartLine>(new PizzaGroupBuilder(new CartService()).Build(choice, Guid.NewGuid()));
            lines.Add(new CartLine { Kind = "drink", Name = "Coke - Can", Quantity = 1, UnitPrice = 1.45m });
            return lines;
        }

        private Form1 NewForm(CartStateService cart, IDraftRepository drafts,
                              IOrderRepository repo = null, ISettingsRepository settings = null)
            => new Form1(repo ?? new OrderRepository(_dir), new CartService(), settings,
                         showReceiptDialogs: false, cartState: cart, drafts: drafts);

        private static void Show(Form1 form)
        {
            form.Show();
            WinFormsTestHelper.PumpEvents();
        }

        private static T Find<T>(Control root, string name) where T : Control
            => WinFormsTestHelper.FindByName<T>(root, name);

        private static void Click(Form1 form, string button)
        {
            Find<Button>(form, button).PerformClick();
            WinFormsTestHelper.PumpEvents();
        }

        private static void ConfirmLargePizza(Form1 form)
        {
            Find<RadioButton>(form, "rbSizeLarge").Checked = true;
            Click(form, "btnConfirmOrder");
        }

        private static void PayCash(Form1 form)
        {
            Click(form, "btnCheckOut");
            Find<TextBox>(form, "txtFirstName").Text = "Grace";
            Find<TextBox>(form, "txtLastName").Text = "Hallworth";
            Find<TextBox>(form, "txtAddress").Text = "17 Kowhai Road";
            Find<TextBox>(form, "txtCity").Text = "Auckland";
            Find<ComboBox>(form, "cboRegion").SelectedIndex = 0;
            Find<TextBox>(form, "txtPostalCode").Text = "1010";
            Find<TextBox>(form, "txtContactNo").Text = "0215550199";
            Find<ComboBox>(form, "cboPaymentMethod").SelectedItem = "Cash";
            Find<TextBox>(form, "txtAmountPaid").Text = "100.00";
            Click(form, "btnPay");
            Assert.IsTrue(Find<Button>(form, "btnSubmitOrder").Enabled, "Precondition: payment validated.");
        }

        private static ToolStripStatusLabel DraftWarning(Form1 form)
            => (ToolStripStatusLabel)typeof(Form1)
                .GetField("_draftWarningLabel", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);

        private string Scalar(string sql)
        {
            using (var conn = new SQLiteConnection($"Data Source={Path.Combine(_dir, "orders.db")};Version=3;"))
            {
                conn.Open();
                using (var command = new SQLiteCommand(sql, conn))
                    return Convert.ToString(command.ExecuteScalar());
            }
        }

        // ── Start-up ─────────────────────────────────────────────────────────

        [TestMethod]
        public void Startup_WithDraft_Resume_RestoresCartOnConfirmTab()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                var saved = SavedOrder();
                drafts.Save(saved);
                var cart = new CartStateService();
                int asked = 0;

                using (var form = NewForm(cart, drafts))
                {
                    form.ResumePrompt = (draft, note) => { asked++; return ResumeChoice.Resume; };
                    Show(form);

                    Assert.AreEqual(1, asked);
                    CollectionAssert.AreEqual(saved.Select(l => l.Id).ToList(), cart.Lines.Select(l => l.Id).ToList());
                    Assert.AreEqual(1, Find<TabControl>(form, "tabControl1").SelectedIndex);
                    Assert.AreEqual(cart.Lines.Count, Find<ListView>(form, "lvOrder").Items.Count);
                    Assert.AreNotEqual(string.Empty, Find<TextBox>(form, "txtTotalDue").Text);
                    Assert.AreEqual(saved.Count, drafts.Load().Draft.Lines.Count, "Still a draft until submitted.");

                    // Adding a drink to a resumed order must not slip in the pizza shown on screen.
                    Click(form, "btnOrderAgain");
                    Find<CheckBox>(form, "cbSprite").Checked = true;
                    Find<TextBox>(form, "txtQtySprite").Text = "1";
                    Click(form, "btnConfirmOrder");
                    Assert.AreEqual(saved.Count + 1, cart.Lines.Count);
                }
            });
        }

        [TestMethod]
        public void Startup_WithDraft_Discard_Confirmed_ClearsDraft()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                drafts.Save(SavedOrder());
                var cart = new CartStateService();

                using (var form = NewForm(cart, drafts))
                {
                    // The real dialog: Discard..., then Yes on the confirmation.
                    using (new WinFormsTestHelper.DialogButtonClicker("Unfinished Order", "&Discard..."))
                    using (new WinFormsTestHelper.DialogAutoCloser("Confirm Discard"))
                        Show(form);

                    Assert.AreEqual(0, cart.Lines.Count);
                    Assert.IsNull(drafts.Load().Draft);
                }
            });
        }

        [TestMethod]
        public void Startup_Discard_No_ReturnsToQuestion()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var draft = new DraftOrder { Lines = SavedOrder(), SavedAtUtc = DateTime.UtcNow };
                using (var dialog = new ResumeDraftDialog(draft))
                {
                    dialog.Show();
                    WinFormsTestHelper.PumpEvents();

                    using (new WinFormsTestHelper.DialogAutoCloser("Confirm Discard", respondNo: true))
                        dialog.BtnDiscard.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.IsTrue(dialog.Visible, "No returns to the resume question.");
                    Assert.AreEqual(ResumeChoice.Resume, dialog.Choice);
                    Assert.AreEqual(DialogResult.None, dialog.DialogResult);

                    using (new WinFormsTestHelper.DialogAutoCloser("Confirm Discard"))
                        dialog.BtnDiscard.PerformClick();
                    Assert.AreEqual(ResumeChoice.Discard, dialog.Choice);
                }
            });
        }

        [TestMethod]
        public void ResumeDialog_ClosedWithoutAnAnswer_KeepsTheOrder()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var draft = new DraftOrder { Lines = SavedOrder(), SavedAtUtc = DateTime.UtcNow };
                using (var dialog = new ResumeDraftDialog(draft, "From a backup."))
                {
                    dialog.Show();
                    Assert.AreEqual(draft.Lines.Count, dialog.ItemList.Items.Count);
                    Assert.AreEqual("From a backup.", dialog.NoteLabel.Text);
                    dialog.Close();
                    Assert.AreEqual(ResumeChoice.Resume, dialog.Choice);
                }
            });
        }

        [TestMethod]
        public void Startup_CorruptDraft_ReportedOnce_TillStarts()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                drafts.Save(SavedOrder());
                Scalar("UPDATE DraftOrder SET CartJson = '{half'");
                var cart = new CartStateService();

                using (var form = NewForm(cart, drafts))
                {
                    form.ResumePrompt = (d, n) => throw new AssertFailedException("Nothing to resume.");
                    using (new WinFormsTestHelper.DialogAutoCloser("Unfinished Order"))
                        Show(form);

                    Assert.AreEqual(0, cart.Lines.Count);
                    Assert.AreEqual("1", Scalar("SELECT COUNT(*) FROM DraftOrderRejected"));
                }
            });
        }

        [TestMethod]
        public void Startup_LoadThrows_ReportedAndTillStarts()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = Substitute.For<IDraftRepository>();
                drafts.Load().Returns(x => throw new IOException("database is locked"));
                var cart = new CartStateService();

                using (var form = NewForm(cart, drafts))
                {
                    using (new WinFormsTestHelper.DialogAutoCloser("Unfinished Order"))
                        Show(form);

                    drafts.Received(1).Load();
                    ConfirmLargePizza(form);
                    Assert.AreEqual(1, cart.Lines.Count, "The till keeps working.");
                }
            });
        }

        // ── Saving, clearing ─────────────────────────────────────────────────

        [TestMethod]
        public void SaveFailure_ShownInStatusBar_TillKeepsWorking()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = Substitute.For<IDraftRepository>();
                drafts.Load().Returns(new DraftLoad());
                drafts.When(r => r.Save(Arg.Any<IReadOnlyList<CartLine>>())).Do(c => throw new IOException("disk full"));
                var cart = new CartStateService();

                using (var form = NewForm(cart, drafts))
                {
                    Show(form);
                    Assert.IsFalse(DraftWarning(form).Available);

                    ConfirmLargePizza(form);

                    Assert.AreEqual(1, cart.Lines.Count);
                    Assert.IsTrue(DraftWarning(form).Available);
                    StringAssert.Contains(DraftWarning(form).Text, "NOT being saved");
                }
            });
        }

        [TestMethod]
        public void Submit_Success_ClearsDraftBeforeReceipt()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                var cart = new CartStateService();
                // A substitute order store, so only the form's own clearing is under test.
                var orders = Substitute.For<IOrderRepository>();
                // The shop name is first read while the receipt is built: make that step fail.
                var settings = Substitute.For<ISettingsRepository>();
                settings.Get("ShopName", Arg.Any<string>()).Returns(x => throw new IOException("receipt step failed"));

                using (var form = NewForm(cart, drafts, orders, settings))
                {
                    Show(form);
                    ConfirmLargePizza(form);
                    PayCash(form);
                    Assert.IsNotNull(drafts.Load().Draft, "Precondition: the order is a draft until submitted.");

                    var submit = typeof(Form1).GetMethod("btnSubmitOrder_Click", BindingFlags.NonPublic | BindingFlags.Instance);
                    var error = Assert.ThrowsException<TargetInvocationException>(
                        () => submit.Invoke(form, new object[] { form, EventArgs.Empty }));

                    Assert.IsInstanceOfType(error.InnerException, typeof(IOException));
                    orders.Received(1).Save(Arg.Any<OrderRecord>());
                    Assert.IsNull(drafts.Load().Draft, "A saved order must never be offered for resume.");
                }
            });
        }

        [TestMethod]
        public void Submit_SaveFails_KeepsDraft()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                var orders = Substitute.For<IOrderRepository>();
                orders.When(r => r.Save(Arg.Any<OrderRecord>())).Do(c => throw new IOException("disk full"));

                using (var form = NewForm(new CartStateService(), drafts, orders))
                {
                    Show(form);
                    ConfirmLargePizza(form);
                    PayCash(form);
                    using (new WinFormsTestHelper.DialogAutoCloser("Order Not Saved"))
                        Click(form, "btnSubmitOrder");

                    Assert.IsNotNull(drafts.Load().Draft, "The order was not saved, so it is still unfinished.");
                }
            });
        }

        [TestMethod]
        public void ClearOrder_Confirmed_ClearsDraft()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                using (var form = NewForm(new CartStateService(), drafts))
                {
                    Show(form);
                    ConfirmLargePizza(form);
                    Assert.IsNotNull(drafts.Load().Draft);

                    using (new WinFormsTestHelper.DialogAutoCloser("Clear Order"))
                        Click(form, "btnClearOrder");

                    Assert.IsNull(drafts.Load().Draft);
                }
            });
        }

        [TestMethod]
        public void Draft_NeverContainsCustomerOrPayment()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                using (var form = NewForm(new CartStateService(), drafts))
                {
                    Show(form);
                    ConfirmLargePizza(form);
                    PayCash(form);
                    Find<ComboBox>(form, "cboPaymentMethod").SelectedItem = "EFTPOS";
                    Find<TextBox>(form, "txtCardOrPromo").Text = "REF98765";
                    Find<TextBox>(form, "txtPromoCode").Text = "PIZZA10";
                    Click(form, "btnApplyPromo");
                    Click(form, "btnGoBack");
                    ClickIncrease(form);     // one more save, after everything was typed

                    string json = Scalar("SELECT CartJson FROM DraftOrder");
                    foreach (string secret in new[] { "Grace", "Hallworth", "Kowhai", "Auckland", "1010",
                                                      "0215550199", "Cash", "EFTPOS", "REF98765", "PIZZA10", "100.0" })
                        Assert.IsFalse(json.IndexOf(secret, StringComparison.OrdinalIgnoreCase) >= 0,
                            secret + " must not be in the draft: " + json);
                    StringAssert.Contains(json, "Large");
                }
            });
        }

        private static void ClickIncrease(Form1 form)
        {
            Find<ListView>(form, "lvOrder").Items[0].Selected = true;
            var menu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
            typeof(ToolStripItem).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(menu.Items.Find("menuIncreaseQty", false)[0], new object[] { EventArgs.Empty });
            WinFormsTestHelper.PumpEvents();
        }

        // ── Database restore ─────────────────────────────────────────────────

        /// <summary>A backup taken before migration 0008 existed.</summary>
        private string OldSchemaBackup()
        {
            string backup = Path.Combine(_dir, "old.db");
            string oldDir = Path.Combine(_dir, "old");
            DatabaseMigrator.Run(oldDir);
            using (var conn = new SQLiteConnection($"Data Source={Path.Combine(oldDir, "orders.db")};Version=3;"))
            {
                conn.Open();
                using (var command = new SQLiteCommand(
                    "DROP TABLE DraftOrder; DROP TABLE DraftOrderRejected; " +
                    "DELETE FROM SchemaHistory WHERE Script LIKE '0008%'", conn))
                    command.ExecuteNonQuery();
            }
            SQLiteConnection.ClearAllPools();
            File.Copy(Path.Combine(oldDir, "orders.db"), backup);
            return backup;
        }

        [TestMethod]
        public void Restore_OfAnOldBackup_RunsMigrationsAgain()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string backup = OldSchemaBackup();
                using (var form = new SettingsForm(new SettingsRepository(_dir), _dir))
                {
                    Assert.IsFalse(form.DatabaseRestored);

                    form.RestoreDatabase(backup);

                    Assert.IsTrue(form.DatabaseRestored);
                    var drafts = new DraftRepository(_dir);
                    drafts.Save(SavedOrder());
                    Assert.IsNotNull(drafts.Load().Draft);
                }
            });
        }

        [TestMethod]
        public void Restore_BringingBackADraft_AsksImmediately_WithAWarning()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                var cart = new CartStateService();
                using (var form = NewForm(cart, drafts))
                {
                    Show(form);
                    ConfirmLargePizza(form);
                    drafts.Save(SavedOrder());           // stands in for the restored database
                    string asked = null;
                    form.ResumePrompt = (d, note) => { asked = note; return ResumeChoice.Resume; };

                    form.OnDatabaseRestored();

                    StringAssert.Contains(asked, "restored backup");
                    StringAssert.Contains(asked, "adds these items");
                    Assert.AreEqual(1 + SavedOrder().Count, cart.Lines.Count, "Nothing on screen is lost.");
                    Assert.AreEqual(cart.Lines.Count, drafts.Load().Draft.Lines.Count);
                }
            });
        }

        [TestMethod]
        public void Restore_DiscardingTheRestoredDraft_KeepsTheCurrentCartRecorded()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var drafts = new DraftRepository(_dir);
                var cart = new CartStateService();
                using (var form = NewForm(cart, drafts))
                {
                    Show(form);
                    ConfirmLargePizza(form);
                    drafts.Save(SavedOrder());
                    form.ResumePrompt = (d, note) => ResumeChoice.Discard;

                    form.OnDatabaseRestored();

                    Assert.AreEqual(1, cart.Lines.Count);
                    Assert.AreEqual(cart.Lines[0].Id, drafts.Load().Draft.Lines.Single().Id);
                }
            });
        }

        // ── Unusable data folder ─────────────────────────────────────────────

        [TestMethod]
        public void Main_UnusableDataDirectoryOverride_GivesAMessageAndNoFolder()
        {
            string previous = Environment.GetEnvironmentVariable(Program.DataDirectoryEnvVar);
            try
            {
                Environment.SetEnvironmentVariable(Program.DataDirectoryEnvVar, "C:\\pe|unusable");
                Program.ResetDataDirectoryCache();

                Assert.IsFalse(Program.TryGetStartupDataDirectory(out string dir, out string error));

                Assert.IsNull(dir, "It must never fall back to the real data folder.");
                StringAssert.Contains(error, Program.DataDirectoryEnvVar);
                StringAssert.Contains(error, "will close");
            }
            finally
            {
                Environment.SetEnvironmentVariable(Program.DataDirectoryEnvVar, previous);
                Program.ResetDataDirectoryCache();
            }
        }
    }
}
