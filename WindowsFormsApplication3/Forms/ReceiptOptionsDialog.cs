using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    internal sealed class ReceiptOptionsDialog : Form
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
            Action         printReceipt)
        {
            if (receiptText  == null) throw new ArgumentNullException("receiptText");
            if (saveReceipt  == null) throw new ArgumentNullException("saveReceipt");
            if (copyReceipt  == null) throw new ArgumentNullException("copyReceipt");
            if (printReceipt == null) throw new ArgumentNullException("printReceipt");

            _receiptText  = receiptText;
            _saveReceipt  = saveReceipt;
            _copyReceipt  = copyReceipt;
            _printReceipt = printReceipt;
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
            Action         printReceipt)
        {
            using (var dlg = new ReceiptOptionsDialog(
                receiptText, saveReceipt, copyReceipt, printReceipt))
            {
                dlg.ShowDialog(owner);
            }
        }
    }
}
