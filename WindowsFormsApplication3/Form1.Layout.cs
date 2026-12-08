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
        /// A minimum size larger than the screen's working area (a 1366x768 laptop at 125% has about
        /// 1093x574 logical pixels) would push the pinned action bar and status strip off screen. Caps
        /// the minimum size to the area; where 1000x640 (scaled) fits it is left alone.
        /// </summary>
        internal void CapMinimumSizeToWorkingArea(Rectangle area)
        {
            if (area.Width <= 0 || area.Height <= 0)
                return;
            MinimumSize = ScaledForm.FitSize(MinimumSize, area);
        }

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
            BuildConfirmOrderTab();
            BuildPaymentTab();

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

            // Tab order follows the screen: size, crust, toppings, then drinks and other items.
            grpPizzaSize.TabIndex = 0;
            grpCrust.TabIndex     = 1;
            grpToppings.TabIndex  = 2;
            grpDrinks.TabIndex    = 1;
            grpSides.TabIndex     = 2;

            // Each drink is tick box then its quantity, row by row (the designer ticked all
            // boxes first and then all quantities).
            var drinkRows = new (CheckBox Tick, TextBox Qty)[]
            {
                (cbCoke, txtQtyCoke), (cbDietCoke, txtQtyDietCoke), (cbIcedTea, txtQtyIcedTea),
                (cbGingerAle, txtQtyGingerAle), (cbSprite, txtQtySprite), (cbRootBeer, txtQtyRootBeer),
                (cbWater, txtQtyWater),
            };
            for (int i = 0; i < drinkRows.Length; i++)
            {
                drinkRows[i].Tick.TabIndex = i * 2;
                drinkRows[i].Qty.TabIndex  = i * 2 + 1;
            }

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
        /// Confirm Your Order: the list takes all the room that is left, so a long order shows
        /// more rows. The totals sit beside it, under a picture that shrinks to fit.
        /// </summary>
        private void BuildConfirmOrderTab()
        {
            tabPage2.SuspendLayout();

            int gap = ScaleToDpi(8);

            var totals = new TableLayoutPanel
            {
                Name         = "tlpOrderTotals",
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount  = 2,
                RowCount     = 3,
                Anchor       = AnchorStyles.Right,
                Margin       = Padding.Empty,
                TabIndex     = 2,
            };
            var rows = new (Label Caption, TextBox Value)[]
            {
                (label3, txtSubtotal), (label4, txtTax), (label5, txtTotalDue),
            };
            for (int row = 0; row < rows.Length; row++)
            {
                rows[row].Caption.Anchor = AnchorStyles.Right;
                rows[row].Value.Anchor   = AnchorStyles.Left;
                rows[row].Value.Margin   = new Padding(gap, ScaleToDpi(3), 0, ScaleToDpi(3));
                totals.Controls.Add(rows[row].Caption, 0, row);
                totals.Controls.Add(rows[row].Value,   1, row);
            }

            // Stretched to its cell by the anchors. The small own size keeps the picture from
            // deciding how wide or tall anything is.
            pictureBox2.Size   = new Size(ScaleToDpi(200), ScaleToDpi(10));
            pictureBox2.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            pictureBox2.Margin = new Padding(0, 0, 0, gap);

            label2.Margin    = Padding.Empty;
            lvOrder.Dock     = DockStyle.Fill;
            lvOrder.Margin   = new Padding(0, 0, gap * 2, 0);
            lvOrder.TabIndex = 1;

            var review = new TableLayoutPanel
            {
                Name        = "tlpOrderReview",
                Dock        = DockStyle.Fill,
                ColumnCount = 2,
                RowCount    = 3,
                Margin      = Padding.Empty,
                Padding     = new Padding(gap),
            };
            review.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            review.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            review.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            review.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            review.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            review.Controls.Add(label2,      0, 0);
            review.Controls.Add(lvOrder,     0, 1);
            review.Controls.Add(pictureBox2, 1, 1);
            review.Controls.Add(totals,      1, 2);
            review.SetRowSpan(lvOrder, 2);

            lvOrder.SizeChanged += (s, ev) => FitOrderColumns();
            FitOrderColumns();

            Control actionBar = BuildActionBar("pnlReviewActions",
                left:   new Control[] { btnOrderAgain, btnClearOrder },
                middle: null,
                right:  new Control[] { btnCheckOut });

            tabPage2.Padding = Padding.Empty;
            tabPage2.Controls.Add(BuildTabPageLayout("tlpConfirmOrder", review, actionBar));

            tabPage2.ResumeLayout(true);
        }

        /// <summary>
        /// Gives the item column whatever Quantity and Price leave over. Room for a vertical
        /// scrollbar is always kept free, so a long order never adds a horizontal one.
        /// </summary>
        private void FitOrderColumns()
        {
            colQuantity.Width = ScaleToDpi(120);
            colPrice.Width    = ScaleToDpi(150);

            int free = lvOrder.Width - SystemInformation.VerticalScrollBarWidth
                       - 2 * SystemInformation.Border3DSize.Width - colQuantity.Width - colPrice.Width;
            colItem.Width = Math.Max(ScaleToDpi(200), free);
        }

        /// <summary>
        /// Make Payment: the customer and payment cards sit side by side when there is room
        /// (1280 wide and above) and wrap into a scrolling column when there is not.
        /// </summary>
        private void BuildPaymentTab()
        {
            tabPage3.SuspendLayout();

            int gap = ScaleToDpi(8);

            // Each card is only as wide as its fields. The payment card also grows downwards
            // with the promo panel, which Form1_Load adds (see AddPromoPanel).
            grpCustomer.Width       = txtAddress.Right + gap * 2;
            grpPayment.Padding      = new Padding(ScaleToDpi(3), ScaleToDpi(3), gap * 2, gap);
            grpPayment.AutoSize     = true;
            grpPayment.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var cards = new FlowLayoutPanel
            {
                Name          = "flpPaymentCards",
                Dock          = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents  = true,
                AutoScroll    = true,
                Margin        = Padding.Empty,
                Padding       = new Padding(gap, gap, 0, 0),
            };
            cards.Controls.AddRange(new Control[] { grpCustomer, grpPayment });

            var cardMargin = new Padding(0, 0, gap, gap);
            foreach (Control card in cards.Controls)
                card.Margin = cardMargin;

            Control actionBar = BuildActionBar("pnlPaymentActions",
                left:   new Control[] { btnGoBack },
                middle: null,
                right:  new Control[] { btnPay, btnSubmitOrder });

            tabPage3.Padding = Padding.Empty;
            tabPage3.Controls.Add(BuildTabPageLayout("tlpPayment", cards, actionBar));

            tabPage3.ResumeLayout(true);
        }

        /// <summary>
        /// Puts the promo controls under the payment fields: code and Apply on one line, the
        /// result message wrapping below them.
        /// </summary>
        private void AddPromoPanel(Label caption)
        {
            var promo = new FlowLayoutPanel
            {
                Name         = "flpPromo",
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Margin       = Padding.Empty,
            };

            // Same face as the other payment-card controls (they set it in the designer; the
            // new ones would otherwise inherit the larger tab font).
            Font cardFont = label16.Font;
            caption.Font        = cardFont;
            txtPromoCode.Font   = cardFont;
            btnApplyPromo.Font  = cardFont;
            lblPromoStatus.Font = cardFont;

            // Anchored left only, each one is centred vertically on its line.
            caption.Anchor       = AnchorStyles.Left;
            txtPromoCode.Anchor  = AnchorStyles.Left;
            btnApplyPromo.Anchor = AnchorStyles.Left;

            txtPromoCode.Width          = ScaleToDpi(160);
            btnApplyPromo.AutoSize      = true;
            btnApplyPromo.AutoSizeMode  = AutoSizeMode.GrowAndShrink;
            btnApplyPromo.MinimumSize   = new Size(ScaleToDpi(80), ScaleToDpi(30));
            lblPromoStatus.AutoSize     = true;

            promo.Controls.AddRange(new Control[] { caption, txtPromoCode, btnApplyPromo, lblPromoStatus });
            promo.SetFlowBreak(btnApplyPromo, true);
            for (int i = 0; i < promo.Controls.Count; i++)
                promo.Controls[i].TabIndex = i;
            promo.TabIndex = txtChange.TabIndex + 1;   // after the payment fields, as drawn
            grpPayment.Controls.Add(promo);

            // The code box lines up with the fields above it. The caption is measured after
            // joining the card, because it takes the card's font.
            int captionWidth = caption.PreferredWidth + caption.Margin.Horizontal + txtPromoCode.Margin.Left;
            promo.Location = new Point(Math.Max(ScaleToDpi(8), txtChange.Left - captionWidth),
                                       txtChange.Bottom + ScaleToDpi(8));
            lblPromoStatus.MaximumSize = new Size(txtCardOrPromo.Right - promo.Left, 0);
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

            for (int i = 0; i < buttons.Length; i++)
            {
                Control button = buttons[i];
                button.TabIndex = i;   // left to right, as drawn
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
            btnHistory.Click += (s, ev) => RunToolbarAction(btnHistory, () =>
            {
                using (var f = new OrderHistoryForm(_repo, _settings))
                    f.ShowDialog(this);
            });

            var btnSalesReport = CreateToolbarButton("Sales Report", charcoal);
            _toolTip.SetToolTip(btnSalesReport, "View period sales report (Alt+R)");
            btnSalesReport.Click += (s, ev) => RunToolbarAction(btnSalesReport, OpenSalesReportForm);

            var btnEod = CreateToolbarButton("End of Day", Color.FromArgb(30, 80, 30));
            _toolTip.SetToolTip(btnEod, "Z-Report: today's shift summary (Alt+E)");
            btnEod.Click += (s, ev) => RunToolbarAction(btnEod, OpenEndOfDayForm);

            var btnSettings = CreateToolbarButton("⚙ Settings", charcoal);
            _toolTip.SetToolTip(btnSettings, "Edit prices and delivery settings (Alt+W)");
            btnSettings.Click += (s, ev) => RunToolbarAction(btnSettings, OpenSettingsForm);

            var btnAbout = CreateToolbarButton("About", charcoal);
            btnAbout.Click += (s, ev) => RunToolbarAction(btnAbout, ShowAboutDialog);

            toolbar.Controls.AddRange(new Control[] { btnHistory, btnSalesReport, btnEod, btnSettings, btnAbout });
            return toolbar;
        }

        /// <summary>
        /// Runs a toolbar action, then takes focus off the toolbar button. Otherwise it keeps
        /// focus after its dialog closes and Enter would reopen that dialog instead of acting
        /// on the current tab (through the tab's AcceptButton).
        /// </summary>
        private void RunToolbarAction(Button source, Action action)
        {
            action();
            if (!IsDisposed && ActiveControl == source)
                FocusCurrentTab();
        }

        /// <summary>Focuses the first control of the selected tab.</summary>
        internal void FocusCurrentTab()
        {
            var page = tabControl1.SelectedTab;
            if (page == null || !page.SelectNextControl(null, true, true, true, false))
                tabControl1.Focus();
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

        // How far this window is scaled from its 96-DPI design: by WinForms auto-scaling when it
        // is created on a scaled display (AutoScaleMode.Dpi, so 1.25 at 125%), times any later
        // Scale call. Control.DeviceDpi cannot be used for this: a System DPI aware .NET Framework
        // app reports 96 there whatever the display scaling.
        private float _layoutScale = 1f;

        /// <summary>The factor sizes built in code are scaled by (1 at 96 DPI).</summary>
        internal float LayoutScale => _layoutScale;

        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            // One scaling pass can call this twice, for different bounds; the width is in one only.
            if ((specified & BoundsSpecified.Width) != 0)
                _layoutScale *= factor.Width;

            base.ScaleControl(factor, specified);
        }

        /// <summary>
        /// Converts a 96-DPI pixel size to this window's scale, so that sizes built in code match
        /// the auto-scaled designer controls.
        /// </summary>
        private int ScaleToDpi(int pixels)
        {
            return (int)Math.Round(pixels * _layoutScale);
        }
    }
}
