using System;
using System.Drawing;
using System.Windows.Forms;
using WindowsFormsApplication3.Forms;

namespace WindowsFormsApplication3
{
    // Window layout: header (logo + owner toolbar) on top, the tab control filling the middle,
    // and the status strip (built in Form1_Load) along the bottom.
    public partial class Form1
    {
        /// <summary>
        /// Re-parents the designer controls into the responsive skeleton. Called once, at the end
        /// of construction. Controls built here are not auto-scaled, so any pixel size goes
        /// through <see cref="ScaleToDpi"/>.
        /// </summary>
        private void BuildResponsiveLayout()
        {
            SuspendLayout();

            AutoScroll  = false;   // each region sizes itself; the window never scrolls as a whole
            MinimumSize = new Size(ScaleToDpi(1000), ScaleToDpi(640));
            WindowState = FormWindowState.Maximized;

            Controls.Remove(label21);   // blank designer spacer
            label21.Dispose();

            Controls.Add(BuildHeader());

            // Docking runs from the back of the z-order to the front, so the Fill control must be
            // in front. The status strip is added later, at the back, and so gets the bottom edge.
            tabControl1.Dock = DockStyle.Fill;
            Controls.SetChildIndex(tabControl1, 0);

            ResumeLayout(true);
        }

        private Control BuildHeader()
        {
            var header = new TableLayoutPanel
            {
                Name        = "pnlHeader",
                Dock        = DockStyle.Top,
                Height      = ScaleToDpi(60),
                Padding     = new Padding(ScaleToDpi(8), 0, ScaleToDpi(8), 0),
                ColumnCount = 2,
                RowCount    = 1,
                TabIndex    = 1,   // after tabControl1, so ordering keeps the initial focus
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            pictureBox1.SizeMode = PictureBoxSizeMode.Zoom;
            pictureBox1.Size     = new Size(ScaleToDpi(144), ScaleToDpi(56));
            pictureBox1.Margin   = Padding.Empty;
            pictureBox1.Anchor   = AnchorStyles.Left;
            header.Controls.Add(pictureBox1, 0, 0);
            header.Controls.Add(BuildOwnerToolbar(), 1, 0);

            return header;
        }

        private Control BuildOwnerToolbar()
        {
            var toolbar = new FlowLayoutPanel
            {
                Name         = "flpOwnerToolbar",
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Anchor       = AnchorStyles.Right,
                Margin       = Padding.Empty,
            };

            Color charcoal = Color.FromArgb(55, 55, 55);

            var btnHistory = CreateToolbarButton("Order History", charcoal);
            _toolTip.SetToolTip(btnHistory, "View all past orders (Alt+H)");
            btnHistory.Click += (s, ev) =>
            {
                using (var f = new OrderHistoryForm(_repo, _settings))
                    f.ShowDialog(this);
            };

            var btnSalesReport = CreateToolbarButton("Sales Report", charcoal);
            _toolTip.SetToolTip(btnSalesReport, "View period sales report (Alt+R)");
            btnSalesReport.Click += (s, ev) => OpenSalesReportForm();

            var btnEod = CreateToolbarButton("End of Day", Color.FromArgb(30, 80, 30));
            _toolTip.SetToolTip(btnEod, "Z-Report: today's shift summary (Alt+E)");
            btnEod.Click += (s, ev) => OpenEndOfDayForm();

            var btnSettings = CreateToolbarButton("⚙ Settings", charcoal);
            _toolTip.SetToolTip(btnSettings, "Edit prices and delivery settings (Alt+W)");
            btnSettings.Click += (s, ev) => OpenSettingsForm();

            var btnAbout = CreateToolbarButton("About", charcoal);
            btnAbout.Click += (s, ev) => ShowAboutDialog();

            toolbar.Controls.AddRange(new Control[] { btnHistory, btnSalesReport, btnEod, btnSettings, btnAbout });
            return toolbar;
        }

        private Button CreateToolbarButton(string text, Color backColor)
        {
            var button = new Button
            {
                Text         = text,
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize  = new Size(0, ScaleToDpi(36)),
                Padding      = new Padding(ScaleToDpi(8), 0, ScaleToDpi(8), 0),
                Margin       = new Padding(ScaleToDpi(8), 0, 0, 0),
            };
            StyleButton(button, backColor, Color.White, new Font("Segoe UI", 9f, FontStyle.Bold));
            return button;
        }

        /// <summary>Converts a 96-DPI pixel size to this window's DPI.</summary>
        private int ScaleToDpi(int pixels)
        {
            return (int)Math.Round(pixels * DeviceDpi / 96f);
        }
    }
}
