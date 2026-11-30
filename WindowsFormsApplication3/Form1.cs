using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace WindowsFormsApplication3
{
    public partial class Form1 : Form
    {
        // ── Services ─────────────────────────────────────────────────────────
        private readonly ILogger                  _logger;
        private readonly IOrderValidator          _validator;
        private readonly IReceiptWriter           _receiptWriter;
        private readonly ICheckoutWorkflowService _checkout;
        private readonly IOrderRepository         _repo;
        private readonly ICartService             _cart;
        private readonly ISettingsRepository      _settings;
        private readonly bool _showReceiptDialogs;
        private readonly IOrderConfirmationService _confirmationService;
        private readonly ILiveTotalService _liveTotalService;
        private          ICartStateService  _cartState;
        private readonly PizzaGroupBuilder  _pizzaBuilder;

        /// <summary>
        /// WinForms Designer constructor — uses default service implementations.
        /// At runtime, the application always goes through the 3-argument constructor
        /// wired in <see cref="Program"/>.
        /// </summary>
        public Form1() : this(
            new OrderRepository(Program.DefaultDataDirectory()),
            new CartService(),
            null) { }

        /// <summary>
        /// Production constructor — all three services are injected from
        /// <see cref="Program"/>'s composition root.
        /// </summary>
        public Form1(IOrderRepository repo, ICartService cart, ISettingsRepository settings)
            : this(repo, cart, settings, true)
        {
        }

        internal Form1(IOrderRepository repo, ICartService cart, ISettingsRepository settings, bool showReceiptDialogs, IOrderConfirmationService confirmationService = null, ILiveTotalService liveTotalService = null, ICartStateService cartState = null)
        {
            _repo               = repo     ?? throw new ArgumentNullException("repo");
            _cart               = cart     ?? throw new ArgumentNullException("cart");
            _settings           = settings; // null-safe: used only for SettingsForm
            _showReceiptDialogs = showReceiptDialogs;
            _logger        = new FileLogger();
            _validator     = new OrderValidator();
            _receiptWriter = new ReceiptWriter();
            _checkout      = new CheckoutWorkflowService(new PromoEngine(), _validator);
            _confirmationService = confirmationService ?? new OrderConfirmationService(_validator);
            _liveTotalService    = liveTotalService    ?? new LiveTotalService();
            _cartState           = cartState           ?? new CartStateService();
            _pizzaBuilder        = new PizzaGroupBuilder(_cart);
            InitializeComponent();
        }

        internal Form1(bool showReceiptDialogs)
            : this(
                new OrderRepository(Program.DefaultDataDirectory()),
                new CartService(),
                null,
                showReceiptDialogs)
        { }

        // ── Internal test-surface ─────────────────────────────────────────────
        internal string ConfirmOrderButtonText  => btnConfirmOrder.Text;
        internal string CheckOutButtonText      => btnCheckOut.Text;
        internal string PayButtonText           => btnPay.Text;
        internal string SubmitOrderButtonText   => btnSubmitOrder.Text;
        internal AccessibleRole PictureBox1Role => pictureBox1.AccessibleRole;
        internal AccessibleRole PictureBox2Role => pictureBox2.AccessibleRole;
        internal string FirstNameAccessibleName    => txtFirstName.AccessibleName;
        internal string PostalCodeAccessibleName   => txtPostalCode.AccessibleName;
        internal string PaymentMethodAccessibleName => cboPaymentMethod.AccessibleName;

        // ── State ─────────────────────────────────────────────────────────────
        // The cart (_cartState) is the only record of the order. This flag says whether the
        // pizza currently shown on the Order tab should be added by Confirm: true for a
        // brand-new order (defaults count) and whenever the operator changes a pizza control;
        // false right after "Add Pizza to Cart" or a successful Confirm.
        private bool _pizzaPending = true;
        private string _lastReceiptText;   // cached for clipboard / print
        private string _appliedPromoCode;
        private decimal _discountedSubtotal;
        // Total the last successful Pay validated against; null = no valid payment.
        private decimal? _validatedTotalDue;

        // Validation colours
        private static readonly Color ColourValid   = Color.Honeydew;
        private static readonly Color ColourInvalid = Color.MistyRose;
        private static readonly CultureInfo CurrencyCulture = new CultureInfo("en-NZ");

        // UI components added programmatically
        private ToolStripStatusLabel _statusLabel;
        private ToolStripStatusLabel _liveTotalLabel;
        private ContextMenuStrip     _lvContextMenu;
        private ToolTip              _toolTip;

        // =====================================================================
        // Form load
        // =====================================================================

        private void Form1_Load(object sender, EventArgs e)
        {
            // Show version in title bar
            this.Text = $"Pizza Express New Zealand  —  v{Application.ProductVersion}";
            _logger.Info($"Application started  v{Application.ProductVersion}");

            rbSizeSmall.Checked = true;
            rbCrustNormal.Checked = true;
            nudPizzaQty.Value = 1;

            txtSubtotal.Enabled    = false;
            txtTax.Enabled         = false;
            txtTotalDue.Enabled    = false;
            txtAmountDue.Enabled   = false;
            txtChange.Enabled      = false;
            txtCardOrPromo.Enabled = false;
            lblCardOrPromo.Text    = "Reference:";

            foreach (string region in AppConfig.NZRegions)
                cboRegion.Items.Add(region);

            foreach (string method in AppConfig.PaymentMethods)
                cboPaymentMethod.Items.Add(method);

            btnSubmitOrder.Enabled = false;

            // ── Input length limits (security + data quality) ─────────────────
            txtFirstName.MaxLength  = 50;
            txtLastName.MaxLength   = 50;
            txtAddress.MaxLength    = 100;
            txtCity.MaxLength       = 60;
            txtPostalCode.MaxLength = 4;
            txtContactNo.MaxLength  = 15;
            txtEmail.MaxLength      = 100;
            txtCardOrPromo.MaxLength = 30;
            txtAmountPaid.MaxLength  = 12;

            // ── Accessibility labels ───────────────────────────────────────────
            txtFirstName.AccessibleName  = "First Name";
            txtLastName.AccessibleName   = "Last Name";
            txtAddress.AccessibleName    = "Delivery Address";
            txtCity.AccessibleName       = "City";
            cboRegion.AccessibleName     = "Region";
            txtPostalCode.AccessibleName = "Postal Code, 4 digits";
            txtContactNo.AccessibleName  = "Contact Number, optional";
            txtEmail.AccessibleName      = "Email Address, optional";
            cboPaymentMethod.AccessibleName = "Payment Method";
            txtCardOrPromo.AccessibleName   = "Payment Reference or Promo Code";
            txtAmountPaid.AccessibleName    = "Amount Paid";
            txtAmountDue.AccessibleName     = "Amount Due";
            txtChange.AccessibleName        = "Change";
            txtSubtotal.AccessibleName      = "Subtotal";
            txtTax.AccessibleName           = "GST Amount";
            txtTotalDue.AccessibleName      = "Total Due";
            nudPizzaQty.AccessibleName      = "Pizza Quantity, 1 to 20";
            btnConfirmOrder.AccessibleName   = "Confirm Order";
            btnCheckOut.AccessibleName       = "Proceed to Checkout";
            btnGoBack.AccessibleName         = "Go Back";
            btnSubmitOrder.AccessibleName    = "Submit and Pay";
            btnPay.AccessibleName            = "Validate Payment";
            btnClearOrder.AccessibleName     = "Clear Order";
            btnAddPizzaToCart.AccessibleName = "Add Pizza to Cart";
            lvOrder.AccessibleName           = "Order Items. Right-click to remove.";

            // ── Button mnemonics (Alt+key shortcuts) ──────────────────────────
            btnConfirmOrder.Text    = "&Confirm Order";
            btnAddPizzaToCart.Text  = "&Add Pizza to Cart";
            btnCheckOut.Text        = "Chec&k Out";
            btnOrderAgain.Text      = "&Order Again";
            btnClearOrder.Text      = "C&lear Order";
            btnGoBack.Text          = "Go &Back";
            btnPay.Text             = "Pa&y";
            btnSubmitOrder.Text     = "&Submit Order";

            // ── Label mnemonics linking to required checkout fields ───────────
            label6.Text  = "*&First Name:";
            label7.Text  = "*&Last Name:";
            label8.Text  = "*&Address:";
            label14.Text = "*Payment &Method:";

            // ── AcceptButton follows active tab; Escape exits checkout ────────
            this.AcceptButton = btnConfirmOrder;
            tabControl1.SelectedIndexChanged += (s, ev) =>
            {
                switch (tabControl1.SelectedIndex)
                {
                    case 0: this.AcceptButton = btnConfirmOrder; this.CancelButton = null;      break;
                    case 1: this.AcceptButton = btnCheckOut;     this.CancelButton = null;      break;
                    case 2: this.AcceptButton = btnPay;          this.CancelButton = btnGoBack; break;
                }
            };

            // ── Decorative images: exclude from accessibility tree ────────────
            pictureBox1.AccessibleRole = AccessibleRole.None;
            pictureBox2.AccessibleRole = AccessibleRole.None;

            // ── Postal code input masking (digits only, max 4 chars) ──────────
            txtPostalCode.KeyPress += (s, ev) =>
            {
                if (!char.IsDigit(ev.KeyChar) && ev.KeyChar != '\b') ev.Handled = true;
            };
            txtPostalCode.TextChanged += (s, ev) =>
            {
                if (txtPostalCode.Text.Length > 4)
                    txtPostalCode.Text = txtPostalCode.Text.Substring(0, 4);
                txtPostalCode.SelectionStart = txtPostalCode.Text.Length;
            };

            // ── Inline validation wiring ───────────────────────────────────────
            txtPostalCode.Leave += txtPostalCode_Leave;
            txtContactNo.Leave  += txtContactNo_Leave;
            txtEmail.Leave      += txtEmail_Leave;
            txtAmountPaid.TextChanged += (s, ev) =>
            {
                btnSubmitOrder.Enabled = false;
                _validatedTotalDue = null;
                if (cboPaymentMethod.Text != "Promo Card")
                    txtChange.Text = string.Empty;
            };
            txtCardOrPromo.TextChanged += (s, ev) =>
            {
                _appliedPromoCode = null;
                _validatedTotalDue = null;
                btnSubmitOrder.Enabled = false;
                if (cboPaymentMethod.Text == "Promo Card")
                {
                    txtAmountDue.Text = txtTotalDue.Text;
                    txtChange.Text = string.Empty;
                }
            };

            // ── Status bar ─────────────────────────────────────────────────────
            var statusStrip = new StatusStrip { SizingGrip = false };
            _statusLabel = new ToolStripStatusLabel
            {
                Text      = "Cart is empty",
                TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
                Spring    = true,
            };
            _liveTotalLabel = new ToolStripStatusLabel
            {
                Text      = "Current pizza: $0.00",
                TextAlign = System.Drawing.ContentAlignment.MiddleRight,
                ForeColor = Color.DarkGreen,
                Font      = new Font("Segoe UI", 9f, System.Drawing.FontStyle.Bold),
            };
            statusStrip.Items.Add(_statusLabel);
            statusStrip.Items.Add(new ToolStripSeparator());
            statusStrip.Items.Add(_liveTotalLabel);
            this.Controls.Add(statusStrip);

            // ── Pending pizza: any pizza-control change means "this pizza is wanted" ──
            // Wired before the live-total handlers so the total sees the new state.
            EventHandler markPizzaPending = (s, ev) => _pizzaPending = true;
            foreach (var rb in new[] { rbSizeSmall, rbSizeMedium, rbSizeLarge, rbSizeExtraLarge,
                                       rbCrustNormal, rbCrustCheesy, rbCrustSausage })
                rb.CheckedChanged += markPizzaPending;
            foreach (var cb in ToppingCheckBoxes())
                cb.CheckedChanged += markPizzaPending;
            nudPizzaQty.ValueChanged += markPizzaPending;

            // ── Live total: wire all Tab 1 controls ───────────────────────────
            EventHandler liveUpdate = (s, ev) => RecalculateLiveTotal();
            KeyEventHandler liveUpdateKey = (s, ev) => RecalculateLiveTotal();

            // Size + crust radio buttons
            rbSizeSmall.CheckedChanged      += liveUpdate; rbSizeMedium.CheckedChanged   += liveUpdate;
            rbSizeLarge.CheckedChanged      += liveUpdate; rbSizeExtraLarge.CheckedChanged += liveUpdate;
            rbCrustNormal.CheckedChanged    += liveUpdate; rbCrustCheesy.CheckedChanged  += liveUpdate;
            rbCrustSausage.CheckedChanged   += liveUpdate;
            nudPizzaQty.ValueChanged        += liveUpdate;

            // Toppings
            cbPepperoni.CheckedChanged      += liveUpdate; cbExtraCheese.CheckedChanged   += liveUpdate;
            cbMushroom.CheckedChanged       += liveUpdate; cbHam.CheckedChanged           += liveUpdate;
            cbBacon.CheckedChanged          += liveUpdate; cbGroundBeef.CheckedChanged    += liveUpdate;
            cbJalapeno.CheckedChanged       += liveUpdate; cbPineapple.CheckedChanged     += liveUpdate;
            cbDriedShrimps.CheckedChanged   += liveUpdate; cbAnchovies.CheckedChanged     += liveUpdate;
            cbSunDriedTomatoes.CheckedChanged += liveUpdate; cbSpinach.CheckedChanged     += liveUpdate;
            cbRoastedGarlic.CheckedChanged  += liveUpdate; cbShreddedChicken.CheckedChanged += liveUpdate;

            // Drinks
            cbCoke.CheckedChanged     += liveUpdate; cbDietCoke.CheckedChanged  += liveUpdate;
            cbIcedTea.CheckedChanged  += liveUpdate; cbGingerAle.CheckedChanged += liveUpdate;
            cbSprite.CheckedChanged   += liveUpdate; cbRootBeer.CheckedChanged  += liveUpdate;
            cbWater.CheckedChanged    += liveUpdate;
            txtQtyCoke.TextChanged    += liveUpdate; txtQtyDietCoke.TextChanged  += liveUpdate;
            txtQtyIcedTea.TextChanged += liveUpdate; txtQtyGingerAle.TextChanged += liveUpdate;
            txtQtySprite.TextChanged  += liveUpdate; txtQtyRootBeer.TextChanged  += liveUpdate;
            txtQtyWater.TextChanged   += liveUpdate;

            // Sides / dips
            cbChickenWings.CheckedChanged   += liveUpdate; cbPoutine.CheckedChanged      += liveUpdate;
            cbOnionRings.CheckedChanged     += liveUpdate; cbCheesyGarlicBread.CheckedChanged += liveUpdate;
            cbGarlicDip.CheckedChanged      += liveUpdate; cbBBQDip.CheckedChanged       += liveUpdate;
            cbSourCreamDip.CheckedChanged   += liveUpdate;

            RecalculateLiveTotal();

            // ── ListView right-click: per-line quick actions + Remove (Phase 3A) ──
            _lvContextMenu = new ContextMenuStrip();

            // Shared shape: act on the selected line's Guid, then re-render the list,
            // the review totals, and invalidate any validated payment.
            Action<Action<Guid>> runOnSelectedLine = act =>
            {
                if (lvOrder.SelectedItems.Count > 0
                    && lvOrder.SelectedItems[0].Tag is Guid lineId)
                {
                    act(lineId);
                    OnReviewCartEdited();
                }
            };

            var menuIncrease  = new ToolStripMenuItem("Increase quantity") { Name = "menuIncreaseQty" };
            menuIncrease.Click  += (s, ev) => runOnSelectedLine(id => _cartState.IncrementLineOrGroup(id));

            var menuDecrease  = new ToolStripMenuItem("Decrease quantity") { Name = "menuDecreaseQty" };
            menuDecrease.Click  += (s, ev) => runOnSelectedLine(id => _cartState.DecrementLineOrGroup(id));

            var menuDuplicate = new ToolStripMenuItem("Duplicate line") { Name = "menuDuplicateLine" };
            menuDuplicate.Click += (s, ev) => runOnSelectedLine(id => _cartState.DuplicateLineOrGroup(id));

            var menuEditPizza = new ToolStripMenuItem("Edit pizza...") { Name = "menuEditPizza" };
            menuEditPizza.Click += (s, ev) =>
            {
                if (TryGetSelectedPizzaGroup(out Guid editGroupId)) OpenEditPizza(editGroupId);
            };

            var menuEditNotes = new ToolStripMenuItem("Edit notes...") { Name = "menuEditNotes" };
            menuEditNotes.Click += (s, ev) =>
            {
                if (lvOrder.SelectedItems.Count == 0 || !(lvOrder.SelectedItems[0].Tag is Guid noteId)) return;
                CartLine line = null;
                foreach (var l in _cartState.Lines) if (l.Id == noteId) { line = l; break; }
                if (line == null) return;
                using (var dlg = new LineNotesDialog(line.Name, line.NoteChips, line.FreeTextNote, AppConfig.NoteChips))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                        ApplyLineNotes(noteId, dlg.SelectedChips, dlg.FreeText);
                }
            };

            var menuRemove = new ToolStripMenuItem("Remove selected item") { Name = "menuRemoveItem" };
            menuRemove.Click += (s, ev) =>
            {
                if (lvOrder.SelectedItems.Count > 0)
                {
                    var lvi = lvOrder.SelectedItems[0];
                    if (lvi.Tag is Guid lineId)
                        _cartState.RemoveLineOrGroup(lineId);
                    else
                        lvOrder.Items.Remove(lvi);  // fallback if Tag not set
                    OnReviewCartEdited();
                }
            };

            _lvContextMenu.Items.Add(menuIncrease);
            _lvContextMenu.Items.Add(menuDecrease);
            _lvContextMenu.Items.Add(menuDuplicate);
            _lvContextMenu.Items.Add(menuEditPizza);
            _lvContextMenu.Items.Add(menuEditNotes);
            _lvContextMenu.Items.Add(new ToolStripSeparator());
            _lvContextMenu.Items.Add(menuRemove);

            // Grey out actions when there is no valid line selection; "Decrease" also
            // greys at qty 1 (backend Decrement floors at 1, so a click would be a no-op).
            _lvContextMenu.Opening += (s, ev) =>
            {
                bool hasSel = lvOrder.SelectedItems.Count > 0
                              && lvOrder.SelectedItems[0].Tag is Guid;
                menuIncrease.Enabled  = hasSel;
                menuDecrease.Enabled  = hasSel;
                menuDuplicate.Enabled = hasSel;
                menuEditPizza.Enabled = hasSel && TryGetSelectedPizzaGroup(out _);
                menuEditNotes.Enabled = hasSel;
                menuRemove.Enabled    = hasSel;
                if (hasSel && lvOrder.SelectedItems[0].Tag is Guid selId)
                    menuDecrease.Enabled = _cartState.CanDecrementLineOrGroup(selId);
            };

            // Right-click should target the row under the cursor: WinForms ListView
            // does not change selection on right-click by default.
            lvOrder.MouseDown += (s, ev) =>
            {
                if (ev.Button == MouseButtons.Right)
                {
                    var hit = lvOrder.GetItemAt(ev.X, ev.Y);
                    if (hit != null) hit.Selected = true;
                }
            };

            lvOrder.ContextMenuStrip = _lvContextMenu;

            // Double-clicking a pizza row is the fast path to "Edit pizza...".
            lvOrder.DoubleClick += (s, ev) =>
            {
                if (TryGetSelectedPizzaGroup(out Guid dblGroupId)) OpenEditPizza(dblGroupId);
            };

            // ── Tooltips ───────────────────────────────────────────────────────
            _toolTip = new ToolTip { AutoPopDelay = 5000, InitialDelay = 500 };
            _toolTip.SetToolTip(txtPostalCode,  "Enter your 4-digit NZ postal code (e.g. 1010)");
            _toolTip.SetToolTip(txtContactNo,   "Optional — digits only, 7–15 characters (e.g. +6421234567)");
            _toolTip.SetToolTip(txtEmail,       "Optional — used for email receipt in future");
            _toolTip.SetToolTip(nudPizzaQty,    "Select quantity 1–20. Price scales automatically.");
            _toolTip.SetToolTip(txtAmountPaid,  "Enter the amount the customer hands over");
            _toolTip.SetToolTip(btnAddPizzaToCart, "Stage this pizza and configure another. All staged pizzas go into the same order.");
            _toolTip.SetToolTip(btnConfirmOrder,   "Lock in your order and proceed to review (Alt+C)");
            _toolTip.SetToolTip(btnCheckOut,       "Proceed to payment (Alt+K)");
            _toolTip.SetToolTip(btnGoBack,         "Return to order review (Esc)");

            // ── Order History button (programmatic, bottom-right of Tab 2) ────
            var btnHistory = new Button
            {
                Text     = "Order History",
                Width    = 110,
                Height   = 26,
                Location = new Point(btnCheckOut.Left - 120, btnCheckOut.Top),
                Parent   = btnCheckOut.Parent,
            };
            _toolTip.SetToolTip(btnHistory, "View all past orders (Alt+H)");
            btnHistory.Click += (s, ev) =>
            {
                using (var f = new OrderHistoryForm(_repo, _settings))
                    f.ShowDialog(this);
            };
            btnCheckOut.Parent.Controls.Add(btnHistory);

            // ── About button (far right, same row as History) ─────────────────
            var btnAbout = new Button
            {
                Text     = "About",
                Width    = 70,
                Height   = 26,
                Location = new Point(btnCheckOut.Right + 8, btnCheckOut.Top),
                Parent   = btnCheckOut.Parent,
            };
            btnAbout.Click += (s, ev) => ShowAboutDialog();
            btnCheckOut.Parent.Controls.Add(btnAbout);

            // ── Sales Report button (Tab 2) ────────────────────────────────────
            var btnSalesReport = new Button
            {
                Text     = "Sales Report",
                Width    = 100,
                Height   = 26,
                Location = new Point(btnHistory.Left - 110, btnHistory.Top),
                Parent   = btnCheckOut.Parent,
            };
            StyleButton(btnSalesReport, Color.FromArgb(55, 55, 55), Color.White,
                new Font("Segoe UI", 9f, FontStyle.Bold));
            _toolTip.SetToolTip(btnSalesReport, "View period sales report (Alt+R)");
            btnSalesReport.Click += (s, ev) => OpenSalesReportForm();
            btnCheckOut.Parent.Controls.Add(btnSalesReport);

            // ── End of Day button (Z-Report) ───────────────────────────────────
            var btnEod = new Button
            {
                Text     = "End of Day",
                Width    = 95,
                Height   = 26,
                Location = new Point(btnSalesReport.Left - 105, btnHistory.Top),
                Parent   = btnCheckOut.Parent,
            };
            StyleButton(btnEod, Color.FromArgb(30, 80, 30), Color.White,
                new Font("Segoe UI", 9f, FontStyle.Bold));
            _toolTip.SetToolTip(btnEod, "Z-Report: today's shift summary (Alt+E)");
            btnEod.Click += (s, ev) => OpenEndOfDayForm();
            btnCheckOut.Parent.Controls.Add(btnEod);

            // ── Settings button (Admin — Tab 2, left of End of Day) ────────────
            var btnSettings = new Button
            {
                Text   = "\u2699 Settings",
                Width  = 90,
                Height = 26,
                Location = new Point(btnEod.Left - 100, btnHistory.Top),
                Parent = btnCheckOut.Parent,
            };
            StyleButton(btnSettings, Color.FromArgb(55, 55, 55), Color.White,
                new Font("Segoe UI", 9f, FontStyle.Bold));
            _toolTip.SetToolTip(btnSettings, "Edit prices and delivery settings (Alt+W)");
            btnSettings.Click += (s, ev) => OpenSettingsForm();
            btnCheckOut.Parent.Controls.Add(btnSettings);

            // ── World-class UI polish ──────────────────────────────────────────
            ApplyUiPolish(btnHistory, btnAbout);
        }

        private void ApplyUiPolish(Button btnHistory, Button btnAbout)
        {
            // ── 1. Launch maximised so tab control fills the screen ────────────
            //    tabControl1 is 694×882 starting at y=130; form ClientSize is
            //    768×694 (shorter than the tab!) — maximising eliminates
            //    the dead space and the need to scroll.
            this.WindowState = FormWindowState.Maximized;

            // ── 2. Anchor tabControl so it resizes with the window ─────────────
            tabControl1.Anchor = AnchorStyles.Top | AnchorStyles.Left
                               | AnchorStyles.Right | AnchorStyles.Bottom;

            // ── 3. Form chrome: replace the DarkGoldenrod strip with the ────────
            //    brand burnt-orange that matches the tab pages.
            this.BackColor = Color.FromArgb(192, 64, 0);

            // ── 4. Button colour palette ──────────────────────────────────────
            //    Primary   — brand orange-red   → main forward-flow actions
            //    Secondary — charcoal           → backward / neutral actions
            //    Danger    — crimson            → destructive / exit actions
            //    Pay       — forest green       → money / confirm payment
            Color clrPrimary   = Color.FromArgb(200, 60, 0);
            Color clrSecondary = Color.FromArgb(55, 55, 55);
            Color clrDanger    = Color.FromArgb(160, 30, 30);
            Color clrPay       = Color.FromArgb(30, 120, 30);
            Color clrWhite     = Color.White;
            Font  btnFont      = new Font("Segoe UI", 10f, FontStyle.Bold);

            StyleButton(btnConfirmOrder, clrPrimary,   clrWhite, btnFont);
            StyleButton(btnCheckOut,     clrPrimary,   clrWhite, btnFont);
            StyleButton(btnSubmitOrder,  clrPrimary,   clrWhite, btnFont);

            StyleButton(btnAddPizzaToCart, clrSecondary, clrWhite, btnFont);
            StyleButton(btnOrderAgain,     clrSecondary, clrWhite, btnFont);
            StyleButton(btnGoBack,         clrSecondary, clrWhite, btnFont);

            StyleButton(btnClearOrder, clrDanger, clrWhite, btnFont);
            StyleButton(btnExit,       clrDanger, clrWhite, btnFont);

            StyleButton(btnPay, clrPay, clrWhite, btnFont);

            StyleButton(btnHistory, clrSecondary, clrWhite,
                new Font("Segoe UI", 9f, FontStyle.Bold));
            StyleButton(btnAbout, clrSecondary, clrWhite,
                new Font("Segoe UI", 9f, FontStyle.Bold));

            // ── 5. Fix "Add Pizza to Cart" button — size it so text is never ───
            //    clipped (was 148×36 with Calibri 15.75pt Bold).
            btnAddPizzaToCart.AutoSize   = false;
            btnAddPizzaToCart.Size       = new Size(175, 40);
            btnAddPizzaToCart.Font       = btnFont;

            // ── 6. Make all Tab-1 action buttons the same height ──────────────
            btnConfirmOrder.Size = new Size(btnConfirmOrder.Width, 40);
            btnExit.Size         = new Size(btnExit.Width,         40);

            // ── 7. Modernise the logo PictureBox: centre it horizontally ───────
            pictureBox1.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        }

        private static void StyleButton(Button btn, Color backColor, Color foreColor, Font font)
        {
            btn.FlatStyle                   = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize   = 0;
            btn.BackColor                   = backColor;
            btn.ForeColor                   = foreColor;
            btn.Font                        = font;
            btn.Cursor                      = Cursors.Hand;
            btn.UseVisualStyleBackColor     = false;
        }

        private void OpenSalesReportForm()
        {
            using (var f = new SalesReportForm(_repo))
                f.ShowDialog(this);
        }

        private void OpenEndOfDayForm()
        {
            using (var f = new EndOfDayForm(_repo))
                f.ShowDialog(this);
        }

        private void OpenSettingsForm()
        {
            if (_settings == null)
            {
                MessageBox.Show(
                    "Settings are not available in this mode.\n" +
                    "Run the application normally to access settings.",
                    "Settings",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            if (!PinLoginForm.EnsureAuthorized(this, _settings, TimeSpan.FromMinutes(10)))
                return;

            using (var f = new SettingsForm(_settings, Program.DefaultDataDirectory()))
                f.ShowDialog(this);
        }

        private void ShowKeyboardHelp()
        {
            using (var dlg = new Form())
            {
                dlg.Text            = "Keyboard Shortcuts — Pizza Express NZ";
                dlg.Size            = new Size(440, 420);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox     = false;
                dlg.StartPosition   = FormStartPosition.CenterParent;
                dlg.BackColor       = Color.FromArgb(26, 26, 26);
                dlg.ForeColor       = Color.FromArgb(240, 240, 240);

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
                    new[] { "Del",      "Delete selected order (History)"       },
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

                dlg.Controls.Add(lv);
                dlg.Controls.Add(btnClose);
                dlg.ShowDialog(this);
            }
        }

        private void ShowAboutDialog()
        {
            string msg =
                $"Pizza Express New Zealand\n" +
                $"Version {Application.ProductVersion}\n\n" +
                $"A Windows Forms POS system built in C# (.NET Framework 4.8).\n\n" +
                $"Architecture: 3-layer (Models / Services / UI)\n" +
                $"Validation:   Build + automated tests in GitHub Actions\n" +
                $"CI/CD:        GitHub Actions\n\n" +
                $"Data saved to: {Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}\\PizzaExpress\\";

            MessageBox.Show(msg, "About Pizza Express NZ",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // =====================================================================
        // Keyboard shortcuts
        // =====================================================================

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Alt | Keys.C:
                    btnConfirmOrder_Click(this, EventArgs.Empty);
                    return true;

                case Keys.Alt | Keys.H:
                    using (var f = new OrderHistoryForm(_repo, _settings))
                        f.ShowDialog(this);
                    return true;

                case Keys.Alt | Keys.W:
                    OpenSettingsForm();
                    return true;

                case Keys.Alt | Keys.R:
                    OpenSalesReportForm();
                    return true;

                case Keys.Alt | Keys.E:
                    OpenEndOfDayForm();
                    return true;

                case Keys.Alt | Keys.K:
                    if (tabControl1.SelectedTab.Name == "tabPage2")
                        btnCheckOut_Click(this, EventArgs.Empty);
                    return true;

                case Keys.Alt | Keys.Y:
                    if (tabControl1.SelectedTab.Name == "tabPage3")
                        btnPay_Click(this, EventArgs.Empty);
                    return true;

                case Keys.Escape:
                    if (tabControl1.SelectedTab.Name == "tabPage3")
                        tabControl1.SelectTab("tabPage2");
                    else if (tabControl1.SelectedTab.Name == "tabPage2")
                        tabControl1.SelectTab("tabPage1");
                    return true;

                case Keys.F1:
                    ShowKeyboardHelp();
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // =====================================================================
        // Tab 1 — Order Selection
        // =====================================================================

        private void btnConfirmOrder_Click(object sender, EventArgs e)
        {
            // Validate drink quantities
            if (!ValidateDrinkQuantities()) return;

            // The cart is the record: Confirm only APPENDS what is newly selected on the
            // Order tab, so Review-tab edits (remove, duplicate, edit pizza) are never undone.
            var newPizzaLines = _pizzaPending ? BuildCurrentPizzaCartLines() : new List<CartLine>();
            var newExtras     = BuildSelectedDrinkAndSideLines();

            // Validate the would-be order without touching the cart.
            var candidate = BuildOrderItemsFromCartState();
            foreach (var line in newPizzaLines) candidate.Add(ToOrderItem(line));
            foreach (var line in newExtras)     candidate.Add(ToOrderItem(line));
            var confirmation = _confirmationService.Confirm(candidate);
            if (!confirmation.IsValid)
            {
                MessageBox.Show(confirmation.ErrorMessage, "Order Error");
                return;   // nothing added; the operator's selections stay so they can fix them
            }

            foreach (var line in newPizzaLines) _cartState.AddLine(line);
            foreach (var line in newExtras)     _cartState.AddOrMergeLine(line);

            ResetOrderTabSelections();
            OnReviewCartEdited();      // re-render, re-total, invalidate any validated payment
            tabControl1.SelectTab("tabPage2");
        }

        // ── "Add Pizza to Cart" ───────────────────────────────────────────────
        private void btnAddPizzaToCart_Click(object sender, EventArgs e)
        {
            var cartLines = BuildCurrentPizzaCartLines();
            if (cartLines.Count == 0)
            {
                MessageBox.Show("Please select a pizza size and crust before adding to cart.", "Add to Cart");
                return;
            }
            foreach (var line in cartLines)
                _cartState.AddLine(line);
            ResetPizzaAndToppings();
            _pizzaPending = false;     // the reset defaults on screen are not a new pizza
            OnReviewCartEdited();      // the cart changed: re-total and invalidate any validated payment
            MessageBox.Show(
                "Pizza added to cart! Configure another pizza or click Confirm Order when ready.",
                "Pizza Added");
        }

        // =====================================================================
        // Tab 2 — Order Review
        // =====================================================================

        private void btnOrderAgain_Click(object sender, EventArgs e)
        {
            ResetValidatedPayment(clearAmountPaid: true, resetAmountDue: true);
            tabControl1.SelectTab("tabPage1");
        }

        private void btnCheckOut_Click(object sender, EventArgs e)
        {
            if (!EnsureCartIsCheckoutReady()) return;
            tabControl1.SelectTab("tabPage3");
            ResetValidatedPayment(clearAmountPaid: false, resetAmountDue: true);
        }

        private void btnClearOrder_Click(object sender, EventArgs e)
        {
            if (lvOrder.Items.Count == 0 && _cartState.Lines.Count == 0) return;

            if (MessageBox.Show(
                    "This will remove all items from the order. Are you sure?",
                    "Clear Order", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
                != DialogResult.Yes)
                return;

            _cartState.Clear();
            ResetOrderTabSelections();
            _pizzaPending = true;      // a cleared order starts fresh: the defaults count again
            RecalculateLiveTotal();
            lvOrder.Items.Clear();
            txtSubtotal.Text  = "";
            txtTax.Text       = "";
            txtTotalDue.Text  = "";
            ResetValidatedPayment(clearAmountPaid: true, resetAmountDue: true);
            UpdateStatusBar();
        }

        // =====================================================================
        // Tab 3 — Checkout
        // =====================================================================

        private void btnGoBack_Click(object sender, EventArgs e)
        {
            tabControl1.SelectTab("tabPage2");
        }

        private void btnPay_Click(object sender, EventArgs e)
        {
            var customer = BuildCustomer();

            // Validate customer fields
            var customerResult = _checkout.ValidateCustomer(customer);
            if (!customerResult.IsValid) { MessageBox.Show(customerResult.ErrorMessage, "Validation Error"); return; }

            if (!EnsureCartIsCheckoutReady()) { btnSubmitOrder.Enabled = false; return; }

            if (cboPaymentMethod.Text == "Promo Card")
            {
                string  code     = txtCardOrPromo.Text.Trim();
                decimal subtotal = _cartState.GetTotals().Subtotal;   // pre-tax subtotal, from the cart

                var promoResult = _checkout.ApplyPromo(code, subtotal);
                if (!promoResult.Success)
                {
                    _appliedPromoCode   = null;
                    _discountedSubtotal = 0m;
                    btnSubmitOrder.Enabled = false;
                    MessageBox.Show(promoResult.Message, "Promo Error");
                    return;
                }

                // promoResult.DiscountedTotal is the discounted subtotal; recompute final total via canonical path
                _discountedSubtotal = promoResult.DiscountedTotal;
                decimal discountAmount = subtotal - _discountedSubtotal;
                var totals = new MoneyTruthService().Calculate(subtotal, discountAmount);

                _appliedPromoCode  = promoResult.AppliedCode;
                txtAmountDue.Text  = totals.Total.ToString("C2", CurrencyCulture);
                txtAmountPaid.Text = totals.Total.ToString("F2", CultureInfo.InvariantCulture);
                txtChange.Text     = 0m.ToString("C2", CurrencyCulture);
                _validatedTotalDue = totals.Total;
                _logger.Info($"Promo applied  code={code}  savings={discountAmount:C2}");
                MessageBox.Show(promoResult.Message, "Promo Applied");
                btnSubmitOrder.Enabled = true;
                return;
            }

            // Standard payment flow
            if (string.IsNullOrWhiteSpace(cboPaymentMethod.Text) || string.IsNullOrWhiteSpace(txtAmountPaid.Text))
            {
                MessageBox.Show("Please fill in all required fields.", "Validation Error");
                return;
            }

            _appliedPromoCode = null;
            decimal totalDue = _cartState.GetTotals().Total;   // canonical, never the display text
            txtAmountDue.Text = totalDue.ToString("C2", CurrencyCulture);
            decimal amountPaid;
            if (!decimal.TryParse(txtAmountPaid.Text, NumberStyles.Number | NumberStyles.AllowCurrencySymbol, CurrencyCulture, out amountPaid))
            {
                MessageBox.Show("Please enter a valid payment amount.", "Validation Error");
                return;
            }

            var payResult = _checkout.ProcessStandardPayment(cboPaymentMethod.Text, amountPaid, totalDue);
            if (!payResult.Success) { MessageBox.Show(payResult.ErrorMessage, "Payment Error"); btnSubmitOrder.Enabled = false; return; }

            txtChange.Text = payResult.Change.ToString("C2", CurrencyCulture);
            _validatedTotalDue = totalDue;
            btnSubmitOrder.Enabled = true;
        }

        private void btnSubmitOrder_Click(object sender, EventArgs e)
        {
            // Money comes from the cart only; the payment must have been validated
            // against exactly this total (any cart edit since then invalidates it).
            var items  = BuildOrderItemsFromCartState();
            var totals = _cartState.GetTotals(_appliedPromoCode);
            decimal amountPaid = ParseCurrencyOrZero(txtAmountPaid.Text);
            if (!_validatedTotalDue.HasValue || _validatedTotalDue.Value != totals.Total || amountPaid < totals.Total)
            {
                btnSubmitOrder.Enabled = false;
                MessageBox.Show(
                    "The order or payment changed after the payment was validated.\n" +
                    "Please validate the payment again before submitting.",
                    "Payment Changed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var order = _checkout.AssembleOrder(
                BuildCustomer(),
                cboPaymentMethod.Text,
                txtCardOrPromo.Text,
                _appliedPromoCode,
                totals.Subtotal,                                                  // pre-tax subtotal
                totals.Net,                                                       // after discount (= subtotal without promo)
                amountPaid,
                _checkout.GetDeliveryMinutes(_settings),
                items);

            // Persist first: an order that is not in the database must never get a
            // receipt or a "Thanks" - money taken without a record breaks owner trust.
            try
            {
                var record = _checkout.BuildOrderRecord(order, _repo.Exists);
                _repo.Save(record);
                order.OrderId = record.Id;
                // The payment is now spent: a second Submit must not save a duplicate.
                _validatedTotalDue     = null;
                btnSubmitOrder.Enabled = false;
                _logger.Info($"Order saved  id={record.Id}  customer={order.Customer.FullName}" +
                             $"  total={order.AmountDue:C2}  method={order.PaymentMethod}");
            }
            catch (Exception ex)
            {
                _logger.Error("Failed to save order to the database", ex);
                MessageBox.Show(
                    "This order was NOT saved, so no receipt was produced.\n\n" +
                    $"Reason: {ex.Message}\n\n" +
                    "The order is still on screen. Check the disk or database, then press Submit Order again.",
                    "Order Not Saved", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var receiptText  = _receiptWriter.Build(order);
            _lastReceiptText = receiptText;

            if (!_showReceiptDialogs)
                return;

            // ── Receipt options dialog ─────────────────────────────────────────
            ReceiptOptionsDialog.ShowForReceipt(
                this,
                receiptText,
                saveReceipt:  text => RunReceiptAction(this, () => SaveReceiptText(text, order.OrderDate), "save the receipt"),
                copyReceipt:  text => RunReceiptAction(this, () => CopyReceiptText(text), "copy the receipt"),
                printReceipt: () => RunReceiptAction(this, () => PrintReceipt(order), "print the receipt"));

            // Order again or exit
            if (MessageBox.Show(
                    $"Thanks for ordering at Pizza Express!\n" +
                    $"Your order will be delivered in approx. {order.DeliveryMinutes} minutes.\n\n" +
                    "Would you like to place another order?",
                    "Order Complete", MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                ResetFullForm();
                tabControl1.SelectTab("tabPage1");
            }
            else
            {
                this.Close();
            }
        }

        // Receipt save/copy/print happen after the order is saved; a locked file, busy
        // clipboard or printer error must warn the operator, never crash the POS.
        internal static bool RunReceiptAction(IWin32Window owner, Action action, string what)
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

        private void SaveReceiptText(string text, DateTime orderDate)
        {
            using (var sfd = new SaveFileDialog())
            {
                sfd.Filter   = "Text Files (*.txt)|*.txt";
                sfd.FileName = $"Receipt_{orderDate:yyyyMMdd_HHmmss}.txt";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, text);
                    MessageBox.Show("Receipt saved.", "Saved");
                }
            }
        }

        private void CopyReceiptText(string text)
        {
            Clipboard.SetText(text);
            MessageBox.Show("Receipt copied to clipboard.", "Copied");
        }

        private void PrintReceipt(Order order)
        {
            // Split the receipt text into lines once; the print handler walks them
            // across as many pages as needed.
            string[] receiptLines  = _lastReceiptText.Split('\n');
            int      nextLineIndex = 0;

            var pd = new PrintDocument();
            pd.DocumentName = $"Receipt_{order.OrderDate:yyyyMMdd_HHmmss}";
            pd.PrintPage += (s, ev) =>
            {
                using (var font = new Font("Courier New", 9f))
                {
                    float lineH   = font.GetHeight(ev.Graphics) + 1f;
                    float x       = ev.MarginBounds.Left;
                    float y       = ev.MarginBounds.Top;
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
                preview.ShowDialog(this);
            }
        }

        private void cboPaymentMethod_SelectedIndexChanged(object sender, EventArgs e)
        {
            bool isPromo = cboPaymentMethod.Text == "Promo Card";
            bool isCash  = cboPaymentMethod.Text == "Cash";

            txtCardOrPromo.Enabled = !isCash;
            txtCardOrPromo.AccessibleName = isPromo ? "Promo Code" : "Payment Reference";
            lblCardOrPromo.Text = isPromo ? "*Promo Code:" : "Reference:";
            ResetValidatedPayment(clearAmountPaid: true, resetAmountDue: true);
        }

        // =====================================================================
        // Drink quantity key-press guards (digits only)
        // =====================================================================

        private void txtQtyCoke_KeyPress(object sender, KeyPressEventArgs e)  => AllowDigitsOnly(e);
        private void txtQtyDietCoke_KeyPress(object sender, KeyPressEventArgs e)  => AllowDigitsOnly(e);
        private void txtQtyIcedTea_KeyPress(object sender, KeyPressEventArgs e)  => AllowDigitsOnly(e);
        private void txtQtyGingerAle_KeyPress(object sender, KeyPressEventArgs e)  => AllowDigitsOnly(e);
        private void txtQtySprite_KeyPress(object sender, KeyPressEventArgs e)  => AllowDigitsOnly(e);
        private void txtQtyRootBeer_KeyPress(object sender, KeyPressEventArgs e)  => AllowDigitsOnly(e);
        private void txtQtyWater_KeyPress(object sender, KeyPressEventArgs e)  => AllowDigitsOnly(e);

        private void txtAmountPaid_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == '.' && txtAmountPaid.Text.Contains(".")) { e.Handled = true; return; }
            if (!char.IsDigit(e.KeyChar) && e.KeyChar != '\b' && e.KeyChar != '.') e.Handled = true;
        }

        private void lvOrder_SelectedIndexChanged(object sender, EventArgs e) { }

        // =====================================================================
        // Inline field validation (Leave events)
        // =====================================================================

        private void txtPostalCode_Leave(object sender, EventArgs e)
        {
            var result = _validator.ValidatePostalCode(txtPostalCode.Text);
            txtPostalCode.BackColor = result.IsValid ? ColourValid : ColourInvalid;
        }

        private void txtContactNo_Leave(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtContactNo.Text))
            {
                txtContactNo.BackColor = SystemColors.Window;
                return;
            }
            var result = _validator.ValidateContactNo(txtContactNo.Text);
            txtContactNo.BackColor = result.IsValid ? ColourValid : ColourInvalid;
        }

        private void txtEmail_Leave(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtEmail.Text))
            {
                txtEmail.BackColor = SystemColors.Window;
                return;
            }
            var result = _validator.ValidateEmail(txtEmail.Text);
            txtEmail.BackColor = result.IsValid ? ColourValid : ColourInvalid;
        }

        private void btnExit_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("Are you sure you want to exit?", "Exit", MessageBoxButtons.YesNo)
                == DialogResult.Yes)
                this.Close();
        }

        // =====================================================================
        // Private helpers
        // =====================================================================

        private void RecalculateLiveTotal()
        {
            if (_liveTotalLabel == null) return;

            // Live total = what is already in the cart + what Confirm would add now.
            decimal stagedSubtotal = 0m;
            foreach (var line in _cartState.Lines)
                stagedSubtotal += line.LineTotal;

            decimal currentPizzaSubtotal = 0m;
            PizzaSize? size  = null;
            CrustType? crust = null;
            if (rbSizeSmall.Checked)           size  = PizzaSize.Small;
            else if (rbSizeMedium.Checked)     size  = PizzaSize.Medium;
            else if (rbSizeLarge.Checked)      size  = PizzaSize.Large;
            else if (rbSizeExtraLarge.Checked) size  = PizzaSize.ExtraLarge;
            if (rbCrustNormal.Checked)         crust = CrustType.Normal;
            else if (rbCrustCheesy.Checked)    crust = CrustType.Cheesy;
            else if (rbCrustSausage.Checked)   crust = CrustType.Sausage;
            if (_pizzaPending && size.HasValue && crust.HasValue)
            {
                var toppings = CollectSelectedToppingNames();
                var items    = _cart.BuildPizzaItems(size.Value, crust.Value, (int)nudPizzaQty.Value, toppings);
                currentPizzaSubtotal = _cart.CalculateSubtotal(items);
            }

            decimal drinkCanPrice = _cart.GetDrinkCanPrice();
            decimal waterPrice    = _cart.GetWaterPrice();
            decimal sidePrice     = _cart.GetSidePrice();

            var drinks = new List<LiveDrinkInput>();
            AddDrinkIfValid(drinks, BuildDrinkInput(cbCoke,      txtQtyCoke,      drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbDietCoke,  txtQtyDietCoke,  drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbIcedTea,   txtQtyIcedTea,   drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbGingerAle, txtQtyGingerAle, drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbSprite,    txtQtySprite,    drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbRootBeer,  txtQtyRootBeer,  drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbWater,     txtQtyWater,     waterPrice));

            int sideCount = 0;
            if (cbChickenWings.Checked)      sideCount++;
            if (cbPoutine.Checked)           sideCount++;
            if (cbOnionRings.Checked)        sideCount++;
            if (cbCheesyGarlicBread.Checked) sideCount++;

            var inputs = new LiveTotalInputs
            {
                StagedSubtotal       = stagedSubtotal,
                CurrentPizzaSubtotal = currentPizzaSubtotal,
                Drinks               = drinks,
                SideCount            = sideCount,
                SideUnitPrice        = sidePrice,
            };

            var result = _liveTotalService.Calculate(inputs);
            _liveTotalLabel.Text      = $"Live total (incl. GST):  {result.Total:C2}";
            _liveTotalLabel.ForeColor = result.Total > 0 ? Color.DarkGreen : Color.Gray;
        }

        private static LiveDrinkInput BuildDrinkInput(CheckBox cb, TextBox tb, decimal unitPrice)
        {
            if (!cb.Checked) return null;
            int qty;
            return int.TryParse(tb.Text, out qty) && qty > 0
                ? new LiveDrinkInput { Quantity = qty, UnitPrice = unitPrice }
                : null;
        }

        private static void AddDrinkIfValid(List<LiveDrinkInput> drinks, LiveDrinkInput drink)
        {
            if (drink != null)
                drinks.Add(drink);
        }

        private void UpdateStatusBar()
        {
            var lines = _cartState.Lines;
            int count = lines.Count;
            if (count == 0)
            {
                _statusLabel.Text = "Cart is empty";
                return;
            }
            var totals = _cartState.GetTotals();
            _statusLabel.Text = $"{count} item{(count == 1 ? "" : "s")} in cart  |  Total (incl. GST): {totals.Total:C2}";
        }

        private static void AllowDigitsOnly(KeyPressEventArgs e)
        {
            if (!char.IsDigit(e.KeyChar) && e.KeyChar != '\b') e.Handled = true;
        }

        private bool ValidateDrinkQuantities()
        {
            var checks = new (CheckBox cb, TextBox tb, string name)[]
            {
                (cbCoke, txtQtyCoke, "Coke"),
                (cbDietCoke, txtQtyDietCoke, "Diet Coke"),
                (cbIcedTea, txtQtyIcedTea, "Iced Tea"),
                (cbGingerAle, txtQtyGingerAle, "Ginger Ale"),
                (cbSprite, txtQtySprite, "Sprite"),
                (cbRootBeer, txtQtyRootBeer, "Root Beer"),
                (cbWater, txtQtyWater, "Bottled Water"),
            };

            foreach (var (cb, tb, name) in checks)
            {
                int qty;
                if (cb.Checked && (!int.TryParse(tb.Text, out qty) || qty <= 0))
                {
                    MessageBox.Show($"Please enter a valid quantity (greater than 0) for {name}.", "Invalid Quantity");
                    return false;
                }
            }
            return true;
        }

        // Topping checkboxes in the same order as AppConfig.Toppings (the single source of names).
        private CheckBox[] ToppingCheckBoxes() => new[]
        {
            cbPepperoni, cbExtraCheese, cbMushroom, cbHam, cbBacon, cbGroundBeef, cbJalapeno,
            cbPineapple, cbDriedShrimps, cbAnchovies, cbSunDriedTomatoes, cbSpinach,
            cbRoastedGarlic, cbShreddedChicken,
        };

        private List<string> CollectSelectedToppingNames()
        {
            var boxes = ToppingCheckBoxes();
            var names = new List<string>();
            for (int i = 0; i < boxes.Length; i++)
                if (boxes[i].Checked) names.Add(AppConfig.Toppings[i]);
            return names;
        }

        // The drinks and sides currently ticked on the Order tab, as new cart lines
        // (not yet added; Confirm validates first).
        private List<CartLine> BuildSelectedDrinkAndSideLines()
        {
            decimal drinkCanPrice = _cart.GetDrinkCanPrice();
            decimal waterPrice    = _cart.GetWaterPrice();
            decimal sidePrice     = _cart.GetSidePrice();
            var lines = new List<CartLine>();

            AddDrinkIfTicked(lines, cbCoke,      txtQtyCoke,      "Coke - Can",       drinkCanPrice);
            AddDrinkIfTicked(lines, cbDietCoke,  txtQtyDietCoke,  "Diet Coke - Can",  drinkCanPrice);
            AddDrinkIfTicked(lines, cbIcedTea,   txtQtyIcedTea,   "Iced Tea - Can",   drinkCanPrice);
            AddDrinkIfTicked(lines, cbGingerAle, txtQtyGingerAle, "Ginger Ale - Can", drinkCanPrice);
            AddDrinkIfTicked(lines, cbSprite,    txtQtySprite,    "Sprite - Can",     drinkCanPrice);
            AddDrinkIfTicked(lines, cbRootBeer,  txtQtyRootBeer,  "Root Beer - Can",  drinkCanPrice);
            AddDrinkIfTicked(lines, cbWater,     txtQtyWater,     "Bottled Water",    waterPrice);

            AddSideIfTicked(lines, cbChickenWings,      "Chicken Wings",       sidePrice);
            AddSideIfTicked(lines, cbPoutine,           "Poutine",             sidePrice);
            AddSideIfTicked(lines, cbOnionRings,        "Onion Rings",         sidePrice);
            AddSideIfTicked(lines, cbCheesyGarlicBread, "Cheesy Garlic Bread", sidePrice);
            AddSideIfTicked(lines, cbGarlicDip,         "Garlic Dip",          0m);
            AddSideIfTicked(lines, cbBBQDip,            "BBQ Dip",             0m);
            AddSideIfTicked(lines, cbSourCreamDip,      "Sour Cream Dip",      0m);
            return lines;
        }

        private static void AddDrinkIfTicked(List<CartLine> lines, CheckBox cb, TextBox qtyBox, string name, decimal unitPrice)
        {
            int qty;
            if (!cb.Checked || !int.TryParse(qtyBox.Text, out qty) || qty <= 0) return;
            lines.Add(new CartLine { Kind = "drink", Name = name, Quantity = qty, UnitPrice = unitPrice });
        }

        private static void AddSideIfTicked(List<CartLine> lines, CheckBox cb, string name, decimal price)
        {
            if (!cb.Checked) return;
            lines.Add(new CartLine { Kind = "side", Name = name, Quantity = 1, UnitPrice = price });
        }

        // After items move into the cart, the Order tab becomes an empty "add more" screen.
        private void ResetOrderTabSelections()
        {
            ResetPizzaAndToppings();
            foreach (var cb in new[] { cbCoke, cbDietCoke, cbIcedTea, cbGingerAle, cbSprite, cbRootBeer, cbWater,
                                       cbChickenWings, cbPoutine, cbOnionRings, cbCheesyGarlicBread,
                                       cbGarlicDip, cbBBQDip, cbSourCreamDip })
                cb.Checked = false;
            foreach (var tb in new[] { txtQtyCoke, txtQtyDietCoke, txtQtyIcedTea, txtQtyGingerAle,
                                       txtQtySprite, txtQtyRootBeer, txtQtyWater })
                tb.Text = string.Empty;
            _pizzaPending = false;     // the reset defaults on screen are not a new pizza
        }

        private static OrderItem ToOrderItem(CartLine line)
            => new OrderItem(line.Name, line.Quantity, line.UnitPrice)
            {
                Notes = NoteFormatter.Format(line.NoteChips, line.FreeTextNote),
            };

        // Converts CartState lines to OrderItem list for checkout/submission
        private List<OrderItem> BuildOrderItemsFromCartState()
        {
            var items = new List<OrderItem>();
            foreach (var line in _cartState.Lines)
                items.Add(ToOrderItem(line));
            return items;
        }

        // Refreshes lvOrder from CartState lines; stores CartLine.Id in lvi.Tag
        private void RefreshLvOrderFromCartState()
        {
            lvOrder.Items.Clear();
            foreach (var line in _cartState.Lines)
            {
                var lvi = new ListViewItem(line.Name);
                lvi.SubItems.Add(line.Quantity > 0 ? line.Quantity.ToString() : "");
                lvi.SubItems.Add(line.LineTotal.ToString("F2"));
                lvi.Tag = line.Id;
                lvOrder.Items.Add(lvi);

                string notes = NoteFormatter.Format(line.NoteChips, line.FreeTextNote);
                if (notes.Length > 0)
                {
                    var noteRow = new ListViewItem("  - " + notes) { Tag = line.Id };
                    lvOrder.Items.Add(noteRow);
                }
            }
        }

        // Applies a line's notes through the cart service, then re-renders. The
        // "Edit notes..." menu handler calls this on dialog OK; tests call it directly.
        internal void ApplyLineNotes(Guid lineId, System.Collections.Generic.IEnumerable<string> chips, string freeText)
        {
            _cartState.SetNoteChips(lineId, chips);
            _cartState.SetFreeTextNote(lineId, freeText);
            RefreshLvOrderFromCartState();
            UpdateStatusBar();
        }

        // Applies an edited pizza through the cart service (same position, ids, notes),
        // then re-totals and invalidates any validated payment. The "Edit pizza..." dialog
        // calls this on Save; tests call it directly.
        internal void ApplyPizzaEdit(Guid groupId, PizzaChoice choice)
        {
            if (choice == null) return;
            if (_cartState.ReplaceGroup(groupId, _pizzaBuilder.Build(choice, groupId)))
                OnReviewCartEdited();
        }

        // True when the selected lvOrder row (pizza, topping or note sub-row) belongs to a pizza.
        private bool TryGetSelectedPizzaGroup(out Guid groupId)
        {
            groupId = Guid.Empty;
            if (lvOrder.SelectedItems.Count == 0 || !(lvOrder.SelectedItems[0].Tag is Guid lineId))
                return false;

            foreach (var line in _cartState.Lines)
            {
                if (line.Id != lineId) continue;
                if (!line.GroupId.HasValue || _cartState.GetPizzaChoice(line.GroupId.Value) == null)
                    return false;
                groupId = line.GroupId.Value;
                return true;
            }
            return false;
        }

        private void OpenEditPizza(Guid groupId)
        {
            var current = _cartState.GetPizzaChoice(groupId);
            if (current == null) return;

            var groupLines = _cartState.GetGroupLines(groupId);
            string pizzaName = groupLines.Count > 0 ? groupLines[0].Name : "Pizza";
            using (var dlg = new EditPizzaDialog(pizzaName, current, AppConfig.Toppings,
                       _cartState.GroupTotal(groupId),
                       choice => PizzaGroupBuilder.Total(_pizzaBuilder.Build(choice, Guid.Empty))))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    ApplyPizzaEdit(groupId, dlg.SelectedChoice);
            }
        }

        // Builds CartLine list from current pizza selection (replaces BuildCurrentPizzaItems for cart use)
        private List<CartLine> BuildCurrentPizzaCartLines()
        {
            PizzaSize? size  = null;
            CrustType? crust = null;

            if (rbSizeSmall.Checked)           size  = PizzaSize.Small;
            else if (rbSizeMedium.Checked)     size  = PizzaSize.Medium;
            else if (rbSizeLarge.Checked)      size  = PizzaSize.Large;
            else if (rbSizeExtraLarge.Checked) size  = PizzaSize.ExtraLarge;
            if (rbCrustNormal.Checked)         crust = CrustType.Normal;
            else if (rbCrustCheesy.Checked)    crust = CrustType.Cheesy;
            else if (rbCrustSausage.Checked)   crust = CrustType.Sausage;

            if (!size.HasValue || !crust.HasValue) return new List<CartLine>();

            var choice = new PizzaChoice
            {
                Size     = size.Value,
                Crust    = crust.Value,
                Quantity = (int)nudPizzaQty.Value,
                Toppings = CollectSelectedToppingNames(),
            };
            return new List<CartLine>(_pizzaBuilder.Build(choice, Guid.NewGuid()));
        }

        private Customer BuildCustomer() => _checkout.BuildCustomer(
            txtFirstName.Text.Trim(), txtLastName.Text.Trim(),
            txtAddress.Text.Trim(), txtCity.Text.Trim(), cboRegion.Text,
            txtPostalCode.Text.Trim(), txtContactNo.Text.Trim(), txtEmail.Text.Trim());

        // Writes the cart's canonical totals into the Review boxes (display only).
        private void RefreshReviewTotals()
        {
            var totals = _cartState.GetTotals();
            txtSubtotal.Text = totals.Subtotal.ToString("C2", CurrencyCulture);
            txtTax.Text      = totals.Gst.ToString("C2", CurrencyCulture);
            txtTotalDue.Text = totals.Total.ToString("C2", CurrencyCulture);
        }

        // Any cart edit on the Review tab: re-render, re-total, and drop a validated payment.
        private void OnReviewCartEdited()
        {
            RefreshLvOrderFromCartState();
            RefreshReviewTotals();
            ResetValidatedPayment(clearAmountPaid: true, resetAmountDue: true);
            UpdateStatusBar();
            RecalculateLiveTotal();    // the Order-tab live total includes the cart
        }

        // Same rule Confirm applies (at least one pizza) - Review edits can break it.
        private bool EnsureCartIsCheckoutReady()
        {
            var check = _confirmationService.Confirm(BuildOrderItemsFromCartState());
            if (check.IsValid) return true;
            MessageBox.Show(check.ErrorMessage, "Order Error");
            return false;
        }

        private void ResetValidatedPayment(bool clearAmountPaid, bool resetAmountDue)
        {
            _appliedPromoCode   = null;
            _discountedSubtotal = 0m;
            _validatedTotalDue  = null;
            btnSubmitOrder.Enabled = false;
            txtChange.Text = string.Empty;

            if (resetAmountDue)
                txtAmountDue.Text = txtTotalDue.Text;

            if (clearAmountPaid)
                txtAmountPaid.Text = string.Empty;
        }

        private static decimal ParseCurrencyOrZero(string text)
            => CheckoutWorkflowService.ParseCurrencyOrZero(text);

        private void ResetPizzaAndToppings()
        {
            rbSizeSmall.Checked   = true;
            rbCrustNormal.Checked = true;
            nudPizzaQty.Value     = 1;

            // Toppings
            cbPepperoni.Checked = false;       cbExtraCheese.Checked = false;
            cbMushroom.Checked  = false;       cbHam.Checked         = false;
            cbBacon.Checked     = false;       cbGroundBeef.Checked  = false;
            cbJalapeno.Checked  = false;       cbPineapple.Checked   = false;
            cbDriedShrimps.Checked = false;    cbAnchovies.Checked   = false;
            cbSunDriedTomatoes.Checked = false; cbSpinach.Checked    = false;
            cbRoastedGarlic.Checked = false;   cbShreddedChicken.Checked = false;
        }

        private void ResetFullForm()
        {
            // Toppings
            cbPepperoni.Checked = false;       cbExtraCheese.Checked = false;
            cbMushroom.Checked  = false;       cbHam.Checked         = false;
            cbBacon.Checked     = false;       cbGroundBeef.Checked  = false;
            cbJalapeno.Checked  = false;       cbPineapple.Checked   = false;
            cbDriedShrimps.Checked = false;    cbAnchovies.Checked   = false;
            cbSunDriedTomatoes.Checked = false; cbSpinach.Checked    = false;
            cbRoastedGarlic.Checked = false;   cbShreddedChicken.Checked = false;

            // Drinks
            cbCoke.Checked = false;    cbDietCoke.Checked = false;
            cbIcedTea.Checked = false; cbGingerAle.Checked = false;
            cbSprite.Checked = false;  cbRootBeer.Checked = false;
            cbWater.Checked = false;

            // Sides / dips
            cbChickenWings.Checked = false;    cbPoutine.Checked = false;
            cbOnionRings.Checked = false;      cbCheesyGarlicBread.Checked = false;
            cbGarlicDip.Checked = false;       cbBBQDip.Checked = false;
            cbSourCreamDip.Checked = false;

            // Drink qty boxes
            txtQtyCoke.Text = ""; txtQtyDietCoke.Text = ""; txtQtyIcedTea.Text = "";
            txtQtyGingerAle.Text = ""; txtQtySprite.Text = "";
            txtQtyRootBeer.Text = ""; txtQtyWater.Text = "";

            // Order summary
            lvOrder.Items.Clear();
            txtSubtotal.Text  = "";
            txtTax.Text  = "";
            txtTotalDue.Text = "";

            // Customer / payment
            txtFirstName.Text = ""; txtLastName.Text = ""; txtAddress.Text = "";
            txtCity.Text = ""; txtPostalCode.Text = ""; txtContactNo.Text = "";
            txtEmail.Text = ""; txtCardOrPromo.Text = ""; txtAmountDue.Text = "";
            txtAmountPaid.Text = ""; txtChange.Text = "";
            cboRegion.Text = ""; cboPaymentMethod.Text = "";

            // Pizza defaults
            rbSizeSmall.Checked  = true;
            rbCrustNormal.Checked  = true;
            nudPizzaQty.Value  = 1;
            _cartState.Clear();
            _pizzaPending = true;      // next order starts fresh: the defaults count again

            // Payment state
            btnSubmitOrder.Enabled = false;
            txtCardOrPromo.Enabled = false;
            _appliedPromoCode      = null;
            _discountedSubtotal    = 0m;
            lblCardOrPromo.Text    = "Reference:";
            txtCardOrPromo.AccessibleName = "Payment Reference or Promo Code";

            // Reset inline-validation colours
            txtPostalCode.BackColor = SystemColors.Window;
            txtContactNo.BackColor  = SystemColors.Window;
            txtEmail.BackColor      = SystemColors.Window;

            // Reset status bar
            UpdateStatusBar();
        }
    }
}
