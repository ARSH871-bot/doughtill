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
