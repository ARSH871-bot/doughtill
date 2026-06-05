using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Forms;

namespace PizzaExpress.Tests.Tests
{
    [DoNotParallelize]
    [TestClass]
    public class LineNotesDialogTests
    {
        [TestMethod]
        public void Ok_ReturnsSelectedChipsInOrder_AndTrimmedFreeText()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var available = new[] { "No onion", "Extra hot", "Light cheese" };
                using (var dlg = new LineNotesDialog("Large Pizza",
                                                     new List<string> { "Extra hot" }, "old",
                                                     available))
                {
                    Assert.IsTrue(dlg.ChipBoxes.Single(c => c.Text == "Extra hot").Checked);

                    dlg.ChipBoxes.Single(c => c.Text == "No onion").Checked = true;
                    dlg.ChipBoxes.Single(c => c.Text == "Extra hot").Checked = false;
                    dlg.TxtFreeText.Text = "  ring on arrival ";

                    typeof(LineNotesDialog)
                        .GetMethod("OnOk", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(dlg, null);

                    CollectionAssert.AreEqual(new[] { "No onion" }, dlg.SelectedChips.ToArray());
                    Assert.AreEqual("ring on arrival", dlg.FreeText);
                    Assert.AreEqual(DialogResult.OK, dlg.DialogResult);
                }
            });
        }

        [TestMethod]
        public void Cancel_LeavesDialogResultCancel()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new LineNotesDialog("Large Pizza", new List<string>(), "",
                                                     new[] { "No onion" }))
                {
                    typeof(LineNotesDialog)
                        .GetMethod("OnCancel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(dlg, null);
                    Assert.AreEqual(DialogResult.Cancel, dlg.DialogResult);
                }
            });
        }
    }
}
