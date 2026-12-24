using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Forms
{
    internal enum ResumeChoice { Resume, Discard }

    /// <summary>
    /// Asks whether to carry on with an unfinished order. Only a confirmed Discard throws it
    /// away: closing the window any other way keeps the order.
    /// </summary>
    internal sealed class ResumeDraftDialog : ScaledForm
    {
        private static readonly CultureInfo Culture = new CultureInfo("en-NZ");

        internal ListBox ItemList   { get; }
        internal Label   NoteLabel  { get; }
        internal Button  BtnResume  { get; }
        internal Button  BtnDiscard { get; }

        internal ResumeChoice Choice { get; private set; } = ResumeChoice.Resume;

        internal static ResumeChoice Ask(IWin32Window owner, DraftOrder draft, string note = null)
        {
            using (var dlg = new ResumeDraftDialog(draft, note))
            {
                dlg.ShowDialog(owner);
                return dlg.Choice;
            }
        }

        internal ResumeDraftDialog(DraftOrder draft, string note = null)
        {
            if (draft == null) throw new ArgumentNullException("draft");

            Text            = "Unfinished Order";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox      = false;
            StartPosition   = FormStartPosition.CenterParent;
            ClientSize      = new Size(380, 300);
            Font            = new Font("Segoe UI", 9.5f);

            string savedAt = draft.SavedAtUtc.ToLocalTime().ToString("ddd d MMM, h:mm tt", Culture);
            Controls.Add(new Label
            {
                Text = "An order was not finished (saved " + savedAt + ").",
                Location = new Point(12, 10), AutoSize = true,
            });

            ItemList = new ListBox
            {
                Location = new Point(14, 34), Size = new Size(352, 140), AccessibleName = "Items in the unfinished order",
                SelectionMode = SelectionMode.None, IntegralHeight = false,
            };
            foreach (var line in draft.Lines)
                ItemList.Items.Add($"{line.Quantity} x {line.Name.Trim()}   {line.LineTotal.ToString("C2", Culture)}");
            Controls.Add(ItemList);

            NoteLabel = new Label
            {
                Text = note ?? string.Empty, Location = new Point(12, 182), Size = new Size(356, 66),
                ForeColor = Color.DarkRed,
            };
            Controls.Add(NoteLabel);

            BtnResume  = new Button { Text = "&Resume order", Location = new Point(138, 258), Size = new Size(122, 28) };
            BtnDiscard = new Button { Text = "&Discard...", Location = new Point(272, 258), Size = new Size(94, 28) };
            BtnResume.Click  += (s, e) => DialogResult = DialogResult.OK;
            BtnDiscard.Click += (s, e) => OnDiscard();
            Controls.Add(BtnResume);
            Controls.Add(BtnDiscard);
            AcceptButton = BtnResume;

            FinishLayout();
        }

        private void OnDiscard()
        {
            if (MessageBox.Show(this,
                    "Discard the unfinished order? This cannot be undone.",
                    "Confirm Discard", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;     // back to the question

            Choice       = ResumeChoice.Discard;
            DialogResult = DialogResult.OK;
        }
    }
}
