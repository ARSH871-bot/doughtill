using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Forms;

namespace PizzaExpress.Tests.Tests
{
    [DoNotParallelize]
    [TestClass]
    public class ReasonDialogTests
    {
        [TestMethod]
        public void Ok_DisabledUntilReasonChosen()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new ReasonDialog("Void Order", "Void Order"))
                {
                    Assert.IsFalse(dlg.BtnOk.Enabled, "A reason is required.");

                    dlg.ReasonList.SelectedItem = "Test order";

                    Assert.IsTrue(dlg.BtnOk.Enabled);
                    Assert.AreEqual("Test order", dlg.Reason);
                    Assert.AreEqual("Void Order", dlg.BtnOk.Text);
                }
            });
        }

        [TestMethod]
        public void Other_NeedsNote()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new ReasonDialog("Remove Order", "Remove Order"))
                {
                    dlg.ReasonList.SelectedItem = "Other";
                    Assert.IsFalse(dlg.BtnOk.Enabled, "\"Other\" needs a note.");

                    dlg.TxtNote.Text = "  duplicate entry ";

                    Assert.IsTrue(dlg.BtnOk.Enabled);
                    Assert.AreEqual("Other: duplicate entry", dlg.Reason);
                }
            });
        }

        [TestMethod]
        public void Note_IsAppendedToStandardReason()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new ReasonDialog("Void Order", "Void Order"))
                {
                    dlg.ReasonList.SelectedItem = "Wrong order";
                    dlg.TxtNote.Text = "ham instead of bacon";

                    Assert.AreEqual("Wrong order - ham instead of bacon", dlg.Reason);
                    Assert.AreSame(dlg.BtnCancel, dlg.CancelButton);
                }
            });
        }
    }
}
