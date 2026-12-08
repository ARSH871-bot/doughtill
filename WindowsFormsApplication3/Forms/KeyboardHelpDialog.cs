using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    /// <summary>The F1 keyboard shortcuts list.</summary>
    internal sealed class KeyboardHelpDialog : ScaledForm
    {
        internal KeyboardHelpDialog()
        {
            Text            = "Keyboard Shortcuts — Pizza Express NZ";
            Size            = new Size(440, 420);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            StartPosition   = FormStartPosition.CenterParent;
            BackColor       = Color.FromArgb(26, 26, 26);
            ForeColor       = Color.FromArgb(240, 240, 240);

            var lv = new ListView
            {
                Dock          = DockStyle.Fill,
                View          = View.Details,
                FullRowSelect = true,
                GridLines     = true,
                MultiSelect   = false,
                BackColor     = Color.FromArgb(32, 32, 32),
                ForeColor     = Color.FromArgb(240, 240, 240),
                BorderStyle   = BorderStyle.None,
                Font          = new Font("Segoe UI", 9.5f),
                HeaderStyle   = ColumnHeaderStyle.Nonclickable,
            };
            lv.Columns.Add("Shortcut", 130);
            lv.Columns.Add("Action",   270);

            var shortcuts = new[]
            {
                new[] { "Alt+C",    "Confirm order (Tab 1 to Tab 2)"        },
                new[] { "Alt+K",    "Proceed to checkout (Tab 2 to Tab 3)"  },
                new[] { "Alt+Y",    "Validate payment (Tab 3)"              },
                new[] { "Escape",   "Navigate back one tab"                 },
                new[] { "Alt+H",    "Open Order History"                    },
                new[] { "Alt+R",    "Open Sales Report (period)"            },
                new[] { "Alt+E",    "Open End-of-Day Z-Report"              },
                new[] { "Alt+W",    "Open Settings (admin prices)"          },
                new[] { "Del",      "Remove selected order (History)"       },
                new[] { "Enter",    "View order details (History)"          },
                new[] { "V",        "Void selected order (History)"         },
                new[] { "F1",       "Show this help"                        },
            };

            foreach (var row in shortcuts)
            {
                var item = new ListViewItem(row[0]);
                item.ForeColor = Color.FromArgb(255, 200, 140);
                item.SubItems.Add(row[1]);
                lv.Items.Add(item);
            }

            var btnClose = new Button
            {
                Text         = "Close",
                Dock         = DockStyle.Bottom,
                Height       = 36,
                DialogResult = DialogResult.OK,
                FlatStyle    = FlatStyle.Flat,
                BackColor    = Color.FromArgb(55, 55, 55),
                ForeColor    = Color.White,
                Font         = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            };
            btnClose.FlatAppearance.BorderSize = 0;

            Controls.Add(lv);
            Controls.Add(btnClose);

            FinishLayout();
        }
    }
}
