using System;
using System.Windows.Forms;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3
{
    // The unfinished order: offering it back at start-up and after a database restore.
    public partial class Form1
    {
        private const string DraftTitle = "Unfinished Order";

        /// <summary>
        /// Asks what to do with an unfinished order (draft, extra note). Tests replace this seam;
        /// the default shows <see cref="ResumeDraftDialog"/>.
        /// </summary>
        internal Func<DraftOrder, string, ResumeChoice> ResumePrompt { get; set; }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            OfferUnfinishedOrder(restored: false);
        }

        /// <summary>
        /// A restored backup can hold an unfinished order: ask about it now, never silently.
        /// Whatever the answer, the order on screen is recorded in the restored database.
        /// </summary>
        internal void OnDatabaseRestored()
        {
            if (_draftRecorder == null) return;
            OfferUnfinishedOrder(restored: true);
            _draftRecorder.Record();
        }

        private void OfferUnfinishedOrder(bool restored)
        {
            if (_draftRecorder == null) return;

            var load = _draftRecorder.Load();
            if (load.WasRejected)
            {
                _logger.Warn("Unfinished order not restored: " + load.RejectReason);
                MessageBox.Show(this,
                    "An unfinished order was found but could not be restored.\n\n" +
                    load.RejectReason + "\n\n" +
                    "Please check whether that order still needs to be taken.",
                    DraftTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (load.Draft == null) return;

            if (ResumePrompt(load.Draft, restored ? RestoredDraftNote() : null) == ResumeChoice.Discard)
            {
                _logger.Info("Unfinished order discarded by the operator");
                _draftRecorder.Record();      // the cart on screen (empty at start-up) replaces it
                return;
            }

            _cartState.RestoreLines(load.Draft.Lines);
            _pizzaPending = false;            // the defaults on screen are not another pizza
            OnReviewCartEdited();
            tabControl1.SelectTab("tabPage2");
            _logger.Info($"Unfinished order resumed  lines={load.Draft.Lines.Count}");
        }

        private string RestoredDraftNote()
        {
            string note = "This order came from the restored backup. It may already have been made or paid for.";
            int current = _cartState.Lines.Count;
            if (current > 0)
                note += $" Resume adds these items to the {current} already in the cart.";
            return note;
        }

        private void ShowDraftWarning()
        {
            if (_draftWarningLabel != null)
                _draftWarningLabel.Available = _draftRecorder != null && _draftRecorder.IsFailing;
        }
    }
}
