using System;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Forms;

namespace PizzaExpress.Tests.Tests
{
    [DoNotParallelize]
    [TestClass]
    public class ReceiptOptionsDialogTests
    {
        private const string SampleReceipt = "=== Receipt ===\nOrder Total: $25.00";

        // ── Null-guard tests ──────────────────────────────────────────────────

        [TestMethod]
        public void Constructor_NullReceiptText_Throws()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                Assert.ThrowsException<ArgumentNullException>(() =>
                    new ReceiptOptionsDialog(null, _ => { }, _ => { }, () => { }));
            });
        }

        [TestMethod]
        public void Constructor_NullSaveReceipt_Throws()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                Assert.ThrowsException<ArgumentNullException>(() =>
                    new ReceiptOptionsDialog(SampleReceipt, null, _ => { }, () => { }));
            });
        }

        [TestMethod]
        public void Constructor_NullCopyReceipt_Throws()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                Assert.ThrowsException<ArgumentNullException>(() =>
                    new ReceiptOptionsDialog(SampleReceipt, _ => { }, null, () => { }));
            });
        }

        [TestMethod]
        public void Constructor_NullPrintReceipt_Throws()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                Assert.ThrowsException<ArgumentNullException>(() =>
                    new ReceiptOptionsDialog(SampleReceipt, _ => { }, _ => { }, null));
            });
        }
        // ── Button behavior tests ─────────────────────────────────────────────

        [TestMethod]
        public void BtnSkip_ClosesDialog_WithoutInvokingAnyAction()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                bool saveCalled = false, copyCalled = false, printCalled = false;
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    _ => { saveCalled  = true; },
                    _ => { copyCalled  = true; },
                    () => { printCalled = true; }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();
                    dlg.BtnSkip.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.IsFalse(saveCalled,  "Save action must not be called on Skip");
                    Assert.IsFalse(copyCalled,  "Copy action must not be called on Skip");
                    Assert.IsFalse(printCalled, "Print action must not be called on Skip");
                }
            });
        }

        [TestMethod]
        public void BtnSave_InvokesSaveAction_WithReceiptText()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string captured = null;
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    text => { captured = text; },
                    _ => { },
                    () => { }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();
                    dlg.BtnSave.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.AreEqual(SampleReceipt, captured);
                }
            });
        }

        [TestMethod]
        public void BtnCopy_InvokesCopyAction_WithReceiptText()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string captured = null;
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    _ => { },
                    text => { captured = text; },
                    () => { }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();
                    dlg.BtnCopy.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.AreEqual(SampleReceipt, captured);
                }
            });
        }

        [TestMethod]
        public void BtnPrint_InvokesPrintAction()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                bool printCalled = false;
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    _ => { },
                    _ => { },
                    () => { printCalled = true; }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();
                    dlg.BtnPrint.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.IsTrue(printCalled);
                }
            });
        }

        [TestMethod]
        public void BtnCopy_WhenActionThrows_DoesNotCloseDialog()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    _ => { },
                    _ => { throw new InvalidOperationException("copy failed"); },
                    () => { }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();

                    try { dlg.BtnCopy.PerformClick(); }
                    catch (InvalidOperationException) { /* expected path */ }

                    WinFormsTestHelper.PumpEvents();
                    Assert.IsFalse(dlg.IsDisposed,
                        "Dialog must remain open when the copy action throws");
                }
            });
        }

        // ── Button label test ─────────────────────────────────────────────────

        [TestMethod]
        public void Buttons_HaveExpectedLabels()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt, _ => { }, _ => { }, () => { }))
                {
                    Assert.AreEqual("Save to File",      dlg.BtnSave.Text);
                    Assert.AreEqual("Copy to Clipboard", dlg.BtnCopy.Text);
                    Assert.AreEqual("Print",             dlg.BtnPrint.Text);
                    Assert.AreEqual("Skip",              dlg.BtnSkip.Text);
                }
            });
        }
    }
}
