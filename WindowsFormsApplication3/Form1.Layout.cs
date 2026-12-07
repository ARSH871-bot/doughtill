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

            BuildPlaceOrderTab();

            ResumeLayout(true);
        }

        /// <summary>
        /// Place Your Order: the cards wrap in a scrolling area and the action bar stays pinned
        /// below it. At 1280 wide and above the three cards sit side by side with no scrolling.
        /// </summary>
        private void BuildPlaceOrderTab()
        {
            tabPage1.SuspendLayout();

            // The group boxes keep their designer layout inside. Other Items only needs the
            // width of Drinks, which lets all three cards share a row at 1280 wide.
            grpSides.Width = grpDrinks.Width;

            int gap = ScaleToDpi(6);
            grpPizzaSize.Margin = new Padding(0, 0, 0, gap);
            grpCrust.Margin     = new Padding(0, 0, 0, gap);
            grpToppings.Margin  = Padding.Empty;

            var pizzaColumn = new FlowLayoutPanel
            {
                Name          = "flpPizzaColumn",
                FlowDirection = FlowDirection.TopDown,
                WrapContents  = false,
                AutoSize      = true,
                AutoSizeMode  = AutoSizeMode.GrowAndShrink,
                TabIndex      = 0,
            };
            pizzaColumn.Controls.AddRange(new Control[] { grpPizzaSize, grpCrust, grpToppings });

            var cards = new FlowLayoutPanel
            {
                Name          = "flpOrderCards",
                Dock          = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents  = true,
                AutoScroll    = true,
                Margin        = Padding.Empty,
                Padding       = new Padding(ScaleToDpi(8), ScaleToDpi(8), 0, 0),
                TabIndex      = 0,
            };
            cards.Controls.AddRange(new Control[] { pizzaColumn, grpDrinks, grpSides });

            var cardMargin = new Padding(0, 0, ScaleToDpi(8), ScaleToDpi(8));
            foreach (Control card in cards.Controls)
                card.Margin = cardMargin;

            Control actionBar = BuildActionBar("pnlOrderActions",
                left:   new Control[] { btnExit },
                middle: label20,
                right:  new Control[] { btnAddPizzaToCart, btnConfirmOrder });

            tabPage1.Padding = Padding.Empty;
            tabPage1.Controls.Add(BuildTabPageLayout("tlpPlaceOrder", cards, actionBar));

            tabPage1.ResumeLayout(true);
        }

        /// <summary>
        /// A tab page body: the content fills the space and scrolls by itself (row 0), the
        /// action bar takes the height it needs and stays pinned at the bottom (row 1).
        /// </summary>
        private static Control BuildTabPageLayout(string name, Control content, Control actionBar)
        {
            var layout = new TableLayoutPanel
            {
                Name        = name,
                Dock        = DockStyle.Fill,
                ColumnCount = 1,
                RowCount    = 2,
                Margin      = Padding.Empty,
                Padding     = Padding.Empty,
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            content.TabIndex   = 0;
            actionBar.TabIndex = 1;
            layout.Controls.Add(content,   0, 0);
            layout.Controls.Add(actionBar, 0, 1);
            return layout;
        }

        /// <summary>
        /// Back and destructive actions on the left, forward actions on the right, and an
        /// optional label in the space between them.
        /// </summary>
        private Control BuildActionBar(string name, Control[] left, Control middle, Control[] right)
        {
            var bar = new TableLayoutPanel
            {
                Name         = name,
                Dock         = DockStyle.Fill,
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount  = 3,
                RowCount     = 1,
                Margin       = Padding.Empty,
                Padding      = new Padding(ScaleToDpi(8), ScaleToDpi(6), ScaleToDpi(8), ScaleToDpi(6)),
                BackColor    = Color.FromArgb(150, 45, 0),   // a darker band marks the pinned bar
            };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            bar.Controls.Add(BuildButtonGroup(name + "Left", left, 0), 0, 0);
            if (middle != null)
            {
                middle.Anchor = AnchorStyles.None;   // centred in the free space
                middle.Margin = Padding.Empty;
                bar.Controls.Add(middle, 1, 0);
            }
            bar.Controls.Add(BuildButtonGroup(name + "Right", right, 2), 2, 0);
            return bar;
        }

        private FlowLayoutPanel BuildButtonGroup(string name, Control[] buttons, int tabIndex)
        {
            var group = new FlowLayoutPanel
            {
                Name         = name,
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Anchor       = AnchorStyles.None,
                Margin       = Padding.Empty,
                TabIndex     = tabIndex,
            };

            foreach (Control button in buttons)
            {
                button.AutoSize = true;
                if (button is Button b)
                    b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                button.MinimumSize = new Size(ScaleToDpi(148), ScaleToDpi(40));
                button.Padding     = new Padding(ScaleToDpi(8), 0, ScaleToDpi(8), 0);
                button.Margin      = new Padding(ScaleToDpi(4), 0, ScaleToDpi(4), 0);
            }

            group.Controls.AddRange(buttons);
            return group;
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
