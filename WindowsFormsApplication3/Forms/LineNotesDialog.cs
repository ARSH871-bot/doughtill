using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    /// <summary>
    /// Modal editor for a cart line's note chips + free text. Returns state only;
    /// it never touches cart state. The caller applies SelectedChips / FreeText on OK.
    /// </summary>
    internal sealed class LineNotesDialog : ScaledForm
    {
        internal IReadOnlyList<CheckBox> ChipBoxes { get; }
        internal TextBox TxtFreeText { get; }
        internal Button  BtnOk { get; }
        internal Button  BtnCancel { get; }

        internal IReadOnlyList<string> SelectedChips =>
            ChipBoxes.Where(c => c.Checked).Select(c => c.Text).ToList();

        internal string FreeText => (TxtFreeText.Text ?? string.Empty).Trim();

        internal LineNotesDialog(string lineName, IReadOnlyList<string> currentChips,
                                 string currentFreeText, IReadOnlyList<string> availableChips)
        {
            if (availableChips == null) throw new ArgumentNullException("availableChips");
            var current = new HashSet<string>(currentChips ?? new List<string>());

            Text            = "Notes - " + (lineName ?? string.Empty);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            MinimizeBox     = false;
            StartPosition   = FormStartPosition.CenterParent;
            ClientSize      = new Size(320, 70 + availableChips.Count * 26 + 90);

            int y = 12;
            var lblChips = new Label { Text = "Quick chips:", Location = new Point(12, y), AutoSize = true };
            Controls.Add(lblChips);
            y += 22;

            var boxes = new List<CheckBox>();
            foreach (var chip in availableChips)
            {
                var cb = new CheckBox
                {
                    Text = chip,
                    Checked = current.Contains(chip),
                    Location = new Point(16, y),
                    AutoSize = true,
                };
                boxes.Add(cb);
                Controls.Add(cb);
                y += 26;
            }
            ChipBoxes = boxes;

            var lblNote = new Label { Text = "Note (allergy specifics here):", Location = new Point(12, y), AutoSize = true };
            Controls.Add(lblNote);
            y += 22;

            TxtFreeText = new TextBox
            {
                Multiline = true,
                Text = currentFreeText ?? string.Empty,
                Location = new Point(16, y),
                Size = new Size(288, 44),
            };
            Controls.Add(TxtFreeText);
            y += 52;

            BtnOk     = new Button { Text = "OK",     Location = new Point(148, y), Width = 70 };
            BtnCancel = new Button { Text = "Cancel", Location = new Point(232, y), Width = 70 };
            BtnOk.Click     += (s, e) => OnOk();
            BtnCancel.Click += (s, e) => OnCancel();
            Controls.Add(BtnOk);
            Controls.Add(BtnCancel);

            AcceptButton = BtnOk;
            CancelButton = BtnCancel;

            FinishLayout();
        }

        // Setting DialogResult to a non-None value ends the modal loop (closes the
        // dialog) when shown via ShowDialog; safe to set on an unshown form in tests.
        private void OnOk()     => DialogResult = DialogResult.OK;
        private void OnCancel() => DialogResult = DialogResult.Cancel;
    }
}
