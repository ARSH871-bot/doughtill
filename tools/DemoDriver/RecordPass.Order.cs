using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    internal sealed partial class RecordPass
    {
        private IDisposable _dialogScope; // dialogs declared for a step that spans two narration lines (receipt, print preview)

        // ------------------------------------------------------------------ shared dialog helpers

        /// <summary>Waits for a message box, asserts its text against Expected key(s), then clicks the button.</summary>
        private void ReadAndDismiss(string title, string button, TextMatch how, params string[] keys)
        {
            using (_ui.Expect(title))
            {
                AutomationElement w = _ui.Window(title, _ui.DefaultTimeout);
                DumpIfAsked(w, "msg-" + title.Replace(' ', '_'));
                Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
                foreach (string key in keys)
                {
                    AutomationElement win = w;
                    Eq(key, () => _ui.MessageText(win), how);
                }
                Hold(); // the viewer can read the box
                _ui.ClickButton(w, button);
                if (!_ui.WindowGone(title, _pacing.DialogWaitSeconds)) throw new DriverFailure("Message box '" + title + "' did not close after clicking '" + button + "'.");
            }
        }

        /// <summary>Submit Order up to the print preview (the receipt options dialog shows for a moment; only Print is clicked).</summary>
        private void SubmitAndOpenPreview(string submitId)
        {
            _dialogScope = _ui.Expect("Order Confirmed", "Print Preview", "Order Complete");
            _ui.ClickId(_main, submitId);
            AutomationElement receipt = _ui.Window("Order Confirmed", _ui.DefaultTimeout);
            DumpIfAsked(receipt, "receipt-options");
            Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
            _ui.ClickButton(receipt, "Print");
            AutomationElement preview = _ui.Window("Print Preview", _ui.DefaultTimeout);
            DumpIfAsked(preview, "print-preview");
        }

        /// <summary>Closes the print preview with the title-bar close button.</summary>
        private void ClosePreview()
        {
            AutomationElement preview = _ui.Window("Print Preview", _ui.DefaultTimeout);
            _ui.ClickTitleButton(preview, "Close");
            if (!_ui.WindowGone("Print Preview", _pacing.WindowWaitSeconds)) throw new DriverFailure("The print preview did not close.");
        }

        /// <summary>Answers the "Order Complete" box (Yes places another order) and ends the dialog scope of the submit.</summary>
        private void CompleteOrder(bool assertText)
        {
            if (assertText) ReadAndDismiss("Order Complete", "Yes", TextMatch.Contains, "scene4.completeText");
            else _ui.DismissMessageBox("Order Complete", "Yes");
            if (_dialogScope != null) { _dialogScope.Dispose(); _dialogScope = null; }
        }

        private AutomationElement CartRow(string name)
        {
            return _ui.WaitFor(() =>
            {
                AutomationElement list = _ui.FindId(_main, "lvOrder", _ui.DefaultTimeout);
                foreach (AutomationElement item in Ui.ListItemsOf(list))
                    if (Ui.Collapse(Ui.SafeName(item)) == name) return item;
                return null;
            }, _ui.DefaultTimeout, "cart row '" + name + "'");
        }

        private string CartRowsText()
        {
            AutomationElement list = _ui.FindId(_main, "lvOrder", _ui.DefaultTimeout);
            return string.Join(" || ", Ui.ListItemsOf(list).Select(i => Ui.Collapse(Ui.SafeName(i))));
        }

        private void EqTotals(string subKey, string gstKey, string totalKey)
        {
            EqId(subKey, "txtSubtotal");
            EqId(gstKey, "txtTax");
            EqId(totalKey, "txtTotalDue");
        }

        // ------------------------------------------------------------------ scene 3: review the cart

        // The context menu items have no AutomationId; they are found by their text.
        private const string MenuIncrease = "Increase quantity";
        private const string MenuDecrease = "Decrease quantity";
        private const string MenuDuplicate = "Duplicate line";
        private const string MenuEditPizza = "Edit pizza...";
        private const string MenuEditNotes = "Edit notes...";
        private const string MenuRemove = "Remove selected item";

        private const string PizzaBRow = "Normal Crust Medium Pizza";

        private void Scene3()
        {
            _n.Line("s3-01", () =>
            {
                DumpIfAsked(_main, "review");
                EqStatus("scene3.statusConfirm");
                EqTotals("scene3.reviewSubtotal", "scene3.reviewGst", "scene3.reviewTotal");
                _ui.HoverOver(_ui.FindId(_main, "txtTotalDue", _ui.DefaultTimeout), "total due");
            });

            _n.Line("s3-02", () =>
            {
                _ui.RightClickMenu(CartRow("Coke - Can"), "cart row Coke", MenuIncrease);
                EqTotals("scene3.incSubtotal", "scene3.incGst", "scene3.incTotal");
            });

            _n.Line("s3-03", () =>
            {
                _ui.RightClickMenu(CartRow("Coke - Can"), "cart row Coke", MenuDecrease);
                EqId("scene3.reviewTotal", "txtTotalDue");
            });

            _n.Line("s3-04", () =>
            {
                _ui.RightClickMenu(CartRow("Onion Rings"), "cart row Onion Rings", MenuRemove);
                EqTotals("scene3.removeSubtotal", "scene3.removeGst", "scene3.removeTotal");
                EqStatus("scene3.statusRemoved");
            });

            _n.Line("s3-05", () =>
            {
                _ui.RightClickMenu(CartRow("Cheesy Garlic Bread"), "cart row Cheesy Garlic Bread", MenuDuplicate);
                EqTotals("scene3.dupSubtotal", "scene3.dupGst", "scene3.dupTotal");
            });

            _n.Line("s3-06", () =>
            {
                using (_ui.Expect("Notes - "))
                {
                    _ui.RightClickMenu(CartRow(PizzaBRow), "cart row " + PizzaBRow, MenuEditNotes);
                    AutomationElement dlg = _ui.Window("Notes - ", _ui.DefaultTimeout);
                    DumpIfAsked(dlg, "notes");
                    AutomationElement chip = _ui.FindName(dlg, "Well done", ControlType.CheckBox, _ui.DefaultTimeout);
                    _ui.Click(chip, "note chip Well done");
                    _ui.WaitUntil(() => Ui.IsToggledOn(chip), _pacing.ShortWaitSeconds, "the 'Well done' chip to be ticked");
                    // The free-text box is multi-line, which UI Automation reports as a document.
                    AutomationElement edit = _ui.WaitFor(() => dlg.FindFirst(TreeScope.Descendants, new OrCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))), _ui.DefaultTimeout, "the notes text box");
                    _ui.Click(edit, "note free text");
                    _input.TypeText(V("3.15"), "note free text");
                    Hold();
                    _ui.ClickButton(dlg, "OK");
                    if (!_ui.WindowGone("Notes - ", _pacing.DialogWaitSeconds)) throw new DriverFailure("The notes dialog did not close.");
                }
                Eq("scene3.noteRow", NoteRowText);
                EqId("scene3.dupTotal", "txtTotalDue");
            });

            _n.Line("s3-07", () =>
            {
                _dialogScope = _ui.Expect("Edit pizza - ");
                _ui.RightClickMenu(CartRow(PizzaBRow), "cart row " + PizzaBRow, MenuEditPizza);
                AutomationElement dlg = _ui.Window("Edit pizza - ", _ui.DefaultTimeout);
                DumpIfAsked(dlg, "edit-pizza");
                Hold();
            });

            _n.Line("s3-08", () =>
            {
                AutomationElement dlg = _ui.Window("Edit pizza - ", _ui.DefaultTimeout);
                AutomationElement large = _ui.FindName(dlg, "Large", ControlType.RadioButton, _ui.DefaultTimeout);
                _ui.Click(large, "edit pizza size Large");
                Eq("scene3.editPizzaLabel", () => EditPizzaLabel(dlg));
                Hold();
                _ui.ClickButton(dlg, "Save");
                if (!_ui.WindowGone("Edit pizza - ", _pacing.DialogWaitSeconds)) throw new DriverFailure("The edit pizza dialog did not close.");
                _dialogScope.Dispose();
                _dialogScope = null;
                EqTotals("scene3.finalSubtotal", "scene3.finalGst", "scene3.finalTotal");
                EqStatus("scene3.statusFinal");
            });

            _n.Line("s3-09", () =>
            {
                using (_ui.Expect("Clear Order"))
                {
                    _ui.ClickId(_main, "btnClearOrder");
                    AutomationElement box = _ui.Window("Clear Order", _ui.DefaultTimeout);
                    Eq("scene3.clearPrompt", () => _ui.MessageText(box), TextMatch.Contains);
                    Hold();
                    _ui.ClickButton(box, "No");
                    if (!_ui.WindowGone("Clear Order", _pacing.DialogWaitSeconds)) throw new DriverFailure("The Clear Order box did not close.");
                }
                EqId("scene3.finalTotal", "txtTotalDue");
                _ui.ClickId(_main, "btnCheckOut");
                _ui.FindId(_main, "txtFirstName", _ui.DefaultTimeout); // the payment tab is showing
            });
        }

        private string NoteRowText()
        {
            AutomationElement list = _ui.FindId(_main, "lvOrder", _ui.DefaultTimeout);
            foreach (AutomationElement item in Ui.ListItemsOf(list))
            {
                string n = Ui.Collapse(Ui.SafeName(item));
                if (n.StartsWith("- ", StringComparison.Ordinal)) return n;
            }
            return string.Empty;
        }

        private string EditPizzaLabel(AutomationElement dlg)
        {
            foreach (AutomationElement t in dlg.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
            {
                string n = Ui.Collapse(Ui.SafeName(t));
                if (n.StartsWith("Was ", StringComparison.Ordinal)) return n;
            }
            return string.Empty;
        }

        // ------------------------------------------------------------------ scene 4: checkout

        private void Scene4()
        {
            _n.Line("s4-01", () =>
            {
                DumpIfAsked(_main, "payment");
                EqId("scene4.amountDueBeforePromo", "txtAmountDue");
                TypeInto("txtFirstName", V("4.2"));
                TypeInto("txtLastName", V("4.3"));
                TypeInto("txtAddress", V("4.4"));
                TypeInto("txtCity", V("4.5"));
            });

            _n.Line("s4-02", () =>
            {
                // The rest of the customer details (the app keeps checking as they are typed) fill the time the voice needs.
                _ui.SelectCombo(_main, "cboRegion", V("4.6"));
                TypeInto("txtPostalCode", V("4.7"));
                TypeInto("txtContactNo", V("4.8"));
                TypeInto("txtPromoCode", V("4.9"));
                _ui.ClickId(_main, "btnApplyPromo");
                EqId("scene4.promoStatus", "lblPromoStatus");
            });

            _n.Line("s4-03", () =>
            {
                EqId("scene4.totalDue", "txtAmountDue");
                _ui.HoverOver(_ui.FindId(_main, "txtAmountDue", _ui.DefaultTimeout), "amount due");
            });

            _n.Line("s4-04", () =>
            {
                _ui.SelectCombo(_main, "cboPaymentMethod", V("4.13"));
                TypeInto("txtAmountPaid", V("4.14"));
                using (_ui.Expect("Payment Error"))
                {
                    _ui.ClickId(_main, "btnPay");
                    ReadAndDismiss("Payment Error", "OK", TextMatch.Contains, "scene4.shortPayError");
                }
                TypeInto("txtAmountPaid", V("4.18"));
                _ui.ClickId(_main, "btnPay");
                EqId("scene4.change", "txtChange");
            });

            _n.Line("s4-05", () =>
            {
                SubmitAndOpenPreview("btnSubmitOrder");
            });

            _n.Line("s4-06"); // the receipt preview is on screen while this is said

            _n.Line("s4-07", () =>
            {
                ClosePreview();
                CompleteOrder(assertText: true);
                EqStatus("scene4.quickStatus");
                _ui.ClickId(_main, "btnConfirmOrder");
                _ui.FindId(_main, "txtTotalDue", _ui.DefaultTimeout);
                EqTotals("scene4.quickSubtotal", "scene4.quickGst", "scene4.quickTotal");
                _ui.ClickId(_main, "btnCheckOut");
                _ui.FindId(_main, "txtFirstName", _ui.DefaultTimeout);
                TypeInto("txtFirstName", V("4.30"));
                TypeInto("txtLastName", V("4.31"));
                TypeInto("txtAddress", V("4.32"));
                TypeInto("txtPostalCode", V("4.33"));
            });

            _n.Line("s4-08", () =>
            {
                _ui.SelectCombo(_main, "cboPaymentMethod", V("4.34"));
                TypeInto("txtCardOrPromo", V("4.35"));
                TypeInto("txtAmountPaid", V("4.36"));
                _ui.ClickId(_main, "btnPay");
                EqId("scene4.quickTotal", "txtAmountDue");
                EqId("scene4.quickChange", "txtChange");
            });

            _n.Line("s4-09", () =>
            {
                _dialogScope = _ui.Expect("Order Confirmed", "Order Complete");
                _ui.ClickId(_main, "btnSubmitOrder");
                AutomationElement receipt = _ui.Window("Order Confirmed", _ui.DefaultTimeout);
                Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
                _ui.ClickButton(receipt, "Skip");
                CompleteOrder(assertText: false);
                _ui.WaitUntil(() => { AutomationElement b = _ui.TryFindId(_main, "btnConfirmOrder"); return b != null && !Ui.IsOffscreen(b); }, _pacing.LongWaitSeconds, "a fresh Order tab");
            });
        }
    }
}
