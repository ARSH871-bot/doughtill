using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    internal sealed class ReceiptOptionsDialog : ScaledForm
    {
        internal Button BtnSave  { get; private set; }
        internal Button BtnCopy  { get; private set; }
        internal Button BtnPrint { get; private set; }
        internal Button BtnSkip  { get; private set; }

        private readonly string         _receiptText;
        private readonly Action<string> _saveReceipt;
        private readonly Action<string> _copyReceipt;
        private readonly Action         _printReceipt;

        internal ReceiptOptionsDialog(
            string         receiptText,
            Action<string> saveReceipt,
            Action<string> copyReceipt,
            Action         printReceipt,
            string         title = null)
        {
            if (receiptText  == null) throw new ArgumentNullException("receiptText");
            if (saveReceipt  == null) throw new ArgumentNullException("saveReceipt");
            if (copyReceipt  == null) throw new ArgumentNullException("copyReceipt");
            if (printReceipt == null) throw new ArgumentNullException("printReceipt");

            _receiptText  = receiptText;
            _saveReceipt  = saveReceipt;
            _copyReceipt  = copyReceipt;
            _printReceipt = printReceipt;

            Text            = title ?? "Order Confirmed — Receipt Options";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            MinimizeBox     = false;
            StartPosition   = FormStartPosition.CenterParent;
            ClientSize      = new Size(304, 140);

            BtnSave  = new Button { Text = "Save to File",      Width = 120, Location = new Point(16,  20) };
            BtnCopy  = new Button { Text = "Copy to Clipboard", Width = 120, Location = new Point(16,  60) };
            BtnPrint = new Button { Text = "Print",             Width = 120, Location = new Point(16, 100) };
            BtnSkip  = new Button { Text = "Skip",              Width = 120, Location = new Point(160, 60) };

            Controls.AddRange(new Control[] { BtnSave, BtnCopy, BtnPrint, BtnSkip });

            BtnSave.Click  += (s, e) => RunAndClose(() => _saveReceipt(_receiptText));
            BtnCopy.Click  += (s, e) => RunAndClose(() => _copyReceipt(_receiptText));
            BtnPrint.Click += (s, e) => RunAndClose(_printReceipt);
            BtnSkip.Click  += (s, e) => Close();

            FinishLayout();
        }

        private void RunAndClose(Action action)
        {
            action();
            Close();
        }

        public static void ShowForReceipt(
            IWin32Window   owner,
            string         receiptText,
            Action<string> saveReceipt,
            Action<string> copyReceipt,
            Action         printReceipt,
            string         title = null)
        {
            using (var dlg = new ReceiptOptionsDialog(
                receiptText, saveReceipt, copyReceipt, printReceipt, title))
            {
                dlg.ShowDialog(owner);
            }
        }
    }
}
