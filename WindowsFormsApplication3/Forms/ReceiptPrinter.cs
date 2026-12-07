using System;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    /// <summary>
    /// Receipt output shared by checkout and Order History reprint: print preview, save to a
    /// text file, copy to the clipboard, and a guard that turns any failure into a warning.
    /// </summary>
    internal static class ReceiptPrinter
    {
        /// <summary>
        /// Runs a receipt action (save/copy/print). The order is already saved, so a locked file,
        /// busy clipboard or printer error must warn the operator, never crash the POS.
        /// </summary>
        internal static bool RunGuarded(IWin32Window owner, Action action, string what)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner,
                    $"Could not {what}.\n\nReason: {ex.Message}\n\nThe order itself is saved in Order History.",
                    "Receipt Problem", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        internal static void SaveToFile(IWin32Window owner, string text, string suggestedFileName)
        {
            using (var sfd = new SaveFileDialog())
            {
                sfd.Filter   = "Text Files (*.txt)|*.txt";
                sfd.FileName = suggestedFileName;
                if (sfd.ShowDialog(owner) == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, text);
                    MessageBox.Show(owner, "Receipt saved.", "Saved");
                }
            }
        }

        internal static void CopyToClipboard(IWin32Window owner, string text)
        {
            Clipboard.SetText(text);
            MessageBox.Show(owner, "Receipt copied to clipboard.", "Copied");
        }

        /// <summary>Shows a print preview of monospaced receipt text, paging and wrapping as needed.</summary>
        internal static void ShowPreview(IWin32Window owner, string receiptText, string documentName)
        {
            // Split the receipt text into lines once; the print handler walks them
            // across as many pages as needed.
            string[] receiptLines  = (receiptText ?? string.Empty).Split('\n');
            int      nextLineIndex = 0;

            var pd = new PrintDocument { DocumentName = documentName };
            pd.PrintPage += (s, ev) =>
            {
                using (var font = new Font("Courier New", 9f))
                {
                    float lineH      = font.GetHeight(ev.Graphics) + 1f;
                    float x          = ev.MarginBounds.Left;
                    float y          = ev.MarginBounds.Top;
                    float pageBottom = ev.MarginBounds.Bottom;

                    while (nextLineIndex < receiptLines.Length)
                    {
                        string text = receiptLines[nextLineIndex].TrimEnd('\r');

                        // Word-wrap: measure and break if the line is too wide
                        float maxW = ev.MarginBounds.Width;
                        SizeF measured = ev.Graphics.MeasureString(text, font);
                        if (measured.Width > maxW)
                        {
                            // Simple char-level truncation for monospaced receipt text
                            int charsPerLine = (int)(maxW / (measured.Width / Math.Max(text.Length, 1)));
                            while (text.Length > 0)
                            {
                                int take = Math.Min(charsPerLine, text.Length);
                                ev.Graphics.DrawString(text.Substring(0, take), font, Brushes.Black, x, y);
                                text = text.Substring(take);
                                y += lineH;
                                if (y + lineH > pageBottom && text.Length > 0)
                                {
                                    ev.HasMorePages = true;
                                    return;
                                }
                            }
                        }
                        else
                        {
                            ev.Graphics.DrawString(text, font, Brushes.Black, x, y);
                            y += lineH;
                        }

                        nextLineIndex++;
                        if (y + lineH > pageBottom && nextLineIndex < receiptLines.Length)
                        {
                            ev.HasMorePages = true;
                            return;
                        }
                    }
                }
                ev.HasMorePages = false;
            };

            using (var preview = new PrintPreviewDialog
            {
                Document = pd,
                Width    = 700,
                Height   = 900,
                Text     = "Print Preview — Order Receipt",
            })
            {
                preview.ShowDialog(owner);
            }
        }
    }
}
