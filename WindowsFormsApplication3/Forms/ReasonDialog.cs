using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    /// <summary>
    /// Asks why an order is being voided or removed. OK stays disabled until a reason is
    /// chosen ("Other" also needs a note). Returns the reason text only; the caller acts on it.
    /// </summary>
    internal sealed class ReasonDialog : ScaledForm
    {
        internal const string OtherReason = "Other";

        internal static readonly IReadOnlyList<string> StandardReasons = new[]
        {
            "Customer cancelled", "Wrong order", "Payment problem", "Test order", OtherReason,
        };

        internal ListBox ReasonList { get; }
        internal TextBox TxtNote    { get; }
        internal Button  BtnOk      { get; }
        internal Button  BtnCancel  { get; }

        /// <summary>"Test order", "Wrong order - note", or "Other: note"; null when nothing valid is chosen.</summary>
        internal string Reason
        {
            get
            {
                string chosen = ReasonList.SelectedItem as string;
                string note   = (TxtNote.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(chosen)) return null;
                if (chosen == OtherReason) return note.Length == 0 ? null : OtherReason + ": " + note;
                return note.Length == 0 ? chosen : chosen + " - " + note;
            }
        }

        internal ReasonDialog(string title, string actionText)
        {
            Text            = title ?? string.Empty;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            MinimizeBox     = false;
            StartPosition   = FormStartPosition.CenterParent;
            ClientSize      = new Size(340, 250);
            Font            = new Font("Segoe UI", 9.5f);

            Controls.Add(new Label { Text = "Reason (required):", Location = new Point(12, 10), AutoSize = true });
            ReasonList = new ListBox { Location = new Point(14, 32), Size = new Size(312, 100), AccessibleName = "Reason" };
            foreach (var reason in StandardReasons) ReasonList.Items.Add(reason);
            Controls.Add(ReasonList);

            Controls.Add(new Label { Text = "Note (required for Other):", Location = new Point(12, 140), AutoSize = true });
            TxtNote = new TextBox { Location = new Point(14, 162), Width = 312, MaxLength = 200, AccessibleName = "Reason note" };
            Controls.Add(TxtNote);

            BtnOk     = new Button { Text = actionText ?? "OK", Location = new Point(134, 206), Width = 100, Enabled = false };
            BtnCancel = new Button { Text = "Cancel", Location = new Point(242, 206), Width = 84 };
            BtnOk.Click     += (s, e) => OnOk();
            BtnCancel.Click += (s, e) => OnCancel();
            Controls.Add(BtnOk);
            Controls.Add(BtnCancel);
            AcceptButton = BtnOk;
            CancelButton = BtnCancel;

            ReasonList.SelectedIndexChanged += (s, e) => UpdateOk();
            TxtNote.TextChanged             += (s, e) => UpdateOk();

            FinishLayout();
        }

        private void UpdateOk() => BtnOk.Enabled = Reason != null;

        // Setting DialogResult ends the modal loop when shown with ShowDialog; safe on an unshown form in tests.
        private void OnOk()
        {
            if (Reason != null) DialogResult = DialogResult.OK;
        }

        private void OnCancel() => DialogResult = DialogResult.Cancel;
    }
}
