using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace WindowsFormsApplication3.Forms
{
    /// <summary>
    /// End-of-Day (Z-Report) form — shows a full shift summary for the current
    /// calendar day: order count, revenue, GST, average, payment-method breakdown,
    /// and top-selling items.  Printable with a single button click.
    ///
    /// Standard on every professional POS system; used by the cashier at close
    /// of shift to reconcile the till.
    /// </summary>
    public class EndOfDayForm : ScaledForm
    {
        // ── Design tokens ─────────────────────────────────────────────────────
        private static readonly Color ClrBg      = Color.FromArgb(26,  26,  26);
        private static readonly Color ClrSurface = Color.FromArgb(38,  38,  38);
        private static readonly Color ClrBrand   = Color.FromArgb(200, 60,   0);
        private static readonly Color ClrNeutral = Color.FromArgb(55,  55,  55);
        private static readonly Color ClrText    = Color.FromArgb(240, 240, 240);
        private static readonly Color ClrMuted   = Color.FromArgb(160, 160, 160);
        private static readonly Color ClrAmber   = Color.FromArgb(255, 200, 140);
        private static readonly Color ClrGreen   = Color.FromArgb(100, 200, 100);

        private static readonly CultureInfo NZD = new CultureInfo("en-NZ");

        private readonly IOrderRepository _repo;
        private readonly DateTime         _day;   // the day being reported

        // Report data (loaded once)
        private OrderSummary         _summary;
        private List<PaymentSplit>   _payments;
        private List<TopItem>        _topItems;

        // Cached plain-text version for printing
        private string _reportText;

        // ── Controls ──────────────────────────────────────────────────────────
        private Label _lblOrders;
        private Label _lblRevenue;
        private Label _lblGst;
        private Label _lblAvg;

        private ListView _lvPayments;
        private ListView _lvItems;

        // ── Cash-up + voids/discounts (v2.81) ─────────────────────────────────
        private readonly ISettingsRepository _settings;
        private readonly ICashUpRepository   _cashUps;
        private StatusSummary      _status    = new StatusSummary();
        private List<DiscountLine> _discounts = new List<DiscountLine>();
        private decimal            _cashSales;

        internal TextBox TxtFloat        { get; private set; }
        internal Label   LblCashSales    { get; private set; }
        internal Label   LblExpected     { get; private set; }
        internal TextBox TxtCounted      { get; private set; }
        internal Label   LblVariance     { get; private set; }
        internal TextBox TxtNote         { get; private set; }
        internal Button  BtnSaveCashUp   { get; private set; }
        internal Label   LblCashUpStatus { get; private set; }
        internal Label   LblTrustSummary { get; private set; }

        public EndOfDayForm(IOrderRepository repo, DateTime? day = null,
                            ISettingsRepository settings = null, ICashUpRepository cashUps = null)
        {
            _repo     = repo ?? throw new ArgumentNullException("repo");
            _day      = (day ?? DateTime.Today).Date;
            _settings = settings;
            _cashUps  = cashUps;
            BuildUi();
            LoadData();
        }

        // ── UI construction ───────────────────────────────────────────────────

        private void BuildUi()
        {
            Text            = $"Pizza Express — End of Day Report  ({_day:dddd d MMMM yyyy})";
            Size            = new Size(820, 820);
            MinimumSize     = new Size(680, 620);
            StartPosition   = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox     = true;
            BackColor       = ClrBg;
            ForeColor       = ClrText;
            Font            = new Font("Segoe UI", 9.5f);

            // ── Header ────────────────────────────────────────────────────────
            var header = new Panel
            {
                Dock      = DockStyle.Top,
                Height    = 60,
                BackColor = Color.FromArgb(40, 20, 0),
            };
            header.Controls.Add(new Label
            {
                Text     = "Z-Report  —  End of Day",
                Font     = new Font("Segoe UI", 14f, FontStyle.Bold),
                ForeColor = ClrAmber,
                AutoSize  = true,
                Location  = new Point(14, 8),
            });
            header.Controls.Add(new Label
            {
                Text      = _day.ToString("dddd, d MMMM yyyy"),
                Font      = new Font("Segoe UI", 10f),
                ForeColor = ClrMuted,
                AutoSize  = true,
                Location  = new Point(16, 34),
            });

            // ── KPI row ───────────────────────────────────────────────────────
            var kpiPanel = new Panel
            {
                Dock      = DockStyle.Top,
                Height    = 82,
                BackColor = ClrBg,
                Padding   = new Padding(8, 8, 8, 4),
            };
            _lblOrders  = MakeKpiBox(kpiPanel, "ORDERS",     0);
            _lblRevenue = MakeKpiBox(kpiPanel, "REVENUE",    1);
            _lblGst     = MakeKpiBox(kpiPanel, "GST",        2);
            _lblAvg     = MakeKpiBox(kpiPanel, "AVG ORDER",  3);

            // ── Detail panels ─────────────────────────────────────────────────
            var detail = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 2,
                RowCount    = 1,
                BackColor   = ClrBg,
                Padding     = new Padding(6),
            };
            detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));

            _lvPayments = MakeList(new[] { "Payment Method", "Orders", "Revenue" },
                                   new[] { 140, 70, 110 });
            _lvItems    = MakeList(new[] { "Item",           "Qty",    "Revenue" },
                                   new[] { 210, 55, 100 });

            detail.Controls.Add(WrapInGroup("Payment Method Breakdown", _lvPayments), 0, 0);
            detail.Controls.Add(WrapInGroup("Top Items Today",          _lvItems),    1, 0);

            // ── Footer timestamp ──────────────────────────────────────────────
            var lblGenerated = new Label
            {
                Text      = $"Generated: {DateTime.Now:yyyy-MM-dd  HH:mm:ss}  —  Pizza Express NZ",
                Dock      = DockStyle.Bottom,
                Height    = 22,
                ForeColor = ClrMuted,
                Font      = new Font("Segoe UI", 8f, FontStyle.Italic),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = ClrBg,
            };

            // ── Button bar ────────────────────────────────────────────────────
            var btnPrint = new Button { Text = "Print Report", Width = 120, Height = 34 };
            ApplyBtn(btnPrint, ClrBrand, Color.White);
            btnPrint.Click += (s, e) => PrintReport();

            var btnExport = new Button { Text = "Export CSV", Width = 110, Height = 34 };
            ApplyBtn(btnExport, ClrNeutral, ClrText);
            btnExport.Click += (s, e) => ExportCsv();

            var btnClose = new Button { Text = "Close", Width = 90, Height = 34 };
            ApplyBtn(btnClose, ClrNeutral, ClrText);
            btnClose.Click += (s, e) => Close();

            var btnPanel = new FlowLayoutPanel
            {
                Dock          = DockStyle.Bottom,
                Height        = 50,
                FlowDirection = FlowDirection.RightToLeft,
                Padding       = new Padding(6),
                BackColor     = ClrSurface,
            };
            btnPanel.Controls.Add(btnClose);
            btnPanel.Controls.Add(btnExport);
            btnPanel.Controls.Add(btnPrint);

            Controls.Add(detail);
            Controls.Add(kpiPanel);
            Controls.Add(header);
            Controls.Add(BuildCashUpPanel());
            Controls.Add(lblGenerated);
            Controls.Add(btnPanel);

            FinishLayout();
        }

        // ── Data ──────────────────────────────────────────────────────────────

        private void LoadData()
        {
            DateTime from = _day;
            DateTime to   = _day.AddDays(1).AddTicks(-1);

            _summary  = _repo.GetSummaryForPeriod(from, to);
            _payments = _repo.GetPaymentBreakdown(from, to);
            _topItems = _repo.GetTopItems(from, to, 15);

            // KPIs
            _lblOrders.Text  = _summary.TotalOrders.ToString();
            _lblRevenue.Text = _summary.TotalRevenue.ToString("C2", NZD);
            _lblGst.Text     = _summary.TotalGst.ToString("C2", NZD);
            _lblAvg.Text     = _summary.AverageOrderValue.ToString("C2", NZD);

            // Payment breakdown
            foreach (var p in _payments)
            {
                var item = new ListViewItem(p.PaymentMethod ?? "Unknown");
                item.SubItems.Add(p.OrderCount.ToString());
                item.SubItems.Add(p.Revenue.ToString("C2", NZD));
                _lvPayments.Items.Add(item);
            }
            if (_payments.Count == 0)
                _lvPayments.Items.Add(new ListViewItem("No sales today"));

            // Top items
            foreach (var t in _topItems)
            {
                var item = new ListViewItem(t.Item.Trim());
                item.SubItems.Add(t.TotalQty > 0 ? t.TotalQty.ToString() : "1");
                item.SubItems.Add(t.TotalRevenue.ToString("C2", NZD));
                _lvItems.Items.Add(item);
            }
            if (_topItems.Count == 0)
                _lvItems.Items.Add(new ListViewItem("No items sold today"));

            // Voids / discounts and cash-up
            _status    = _repo.GetStatusSummary(from, to);
            _discounts = _repo.GetDiscountBreakdown(from, to);
            _cashSales = _payments.Where(p => p.PaymentMethod == "Cash").Sum(p => p.Revenue);
            LblTrustSummary.Text = BuildTrustSummaryText(_status, _discounts);
            LoadCashUpDefaults();

            // Build print text
            _reportText = BuildReportText();
        }

        // ── Cash-up panel ─────────────────────────────────────────────────────

        private Control BuildCashUpPanel()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 250, ColumnCount = 2, BackColor = ClrBg, Padding = new Padding(6) };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));

            LblTrustSummary = new Label { Dock = DockStyle.Fill, ForeColor = ClrText, Font = new Font("Segoe UI", 9.5f), Padding = new Padding(6) };
            panel.Controls.Add(WrapInGroup("Voids & Discounts Today", LblTrustSummary), 0, 0);

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, BackColor = ClrSurface };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            Func<string, Label> caption = t => new Label { Text = t, AutoSize = true, ForeColor = ClrMuted, Anchor = AnchorStyles.Left };
            TxtFloat     = new TextBox { Width = 100, MinimumSize = new Size(100, 0), AccessibleName = "Opening float" };
            LblCashSales = new Label { AutoSize = true, ForeColor = ClrText, Anchor = AnchorStyles.Left };
            LblExpected  = new Label { AutoSize = true, ForeColor = ClrAmber, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            TxtCounted   = new TextBox { Width = 100, MinimumSize = new Size(100, 0), AccessibleName = "Counted cash" };
            LblVariance  = new Label { AutoSize = true, ForeColor = ClrMuted, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            TxtNote      = new TextBox { Width = 220, MinimumSize = new Size(220, 0), MaxLength = 200, AccessibleName = "Cash-up note" };
            grid.Controls.Add(caption("Opening float"), 0, 0);      grid.Controls.Add(TxtFloat, 1, 0);
            grid.Controls.Add(caption("Cash sales today"), 0, 1);   grid.Controls.Add(LblCashSales, 1, 1);
            grid.Controls.Add(caption("Expected in drawer"), 0, 2); grid.Controls.Add(LblExpected, 1, 2);
            grid.Controls.Add(caption("Counted"), 0, 3);            grid.Controls.Add(TxtCounted, 1, 3);
            grid.Controls.Add(caption("Over / short"), 0, 4);       grid.Controls.Add(LblVariance, 1, 4);
            grid.Controls.Add(caption("Note"), 0, 5);               grid.Controls.Add(TxtNote, 1, 5);

            BtnSaveCashUp   = new Button { Text = "Save cash-up", Width = 120, Height = 30, Enabled = _cashUps != null };
            ApplyBtn(BtnSaveCashUp, ClrBrand, Color.White);
            BtnSaveCashUp.Click += (s, e) => SaveCashUp();
            LblCashUpStatus = new Label { AutoSize = true, ForeColor = ClrMuted, Padding = new Padding(6, 8, 0, 0),
                                          Text = _cashUps == null ? "Cash-up saving is not available here." : string.Empty };
            var saveRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38, BackColor = ClrSurface };
            saveRow.Controls.Add(BtnSaveCashUp);
            saveRow.Controls.Add(LblCashUpStatus);

            var right = new Panel { Dock = DockStyle.Fill };
            right.Controls.Add(grid);
            right.Controls.Add(saveRow);
            panel.Controls.Add(WrapInGroup("Cash-up", right), 1, 0);

            TxtFloat.TextChanged   += (s, e) => RecalcCash();
            TxtCounted.TextChanged += (s, e) => RecalcCash();
            return panel;
        }

        private void LoadCashUpDefaults()
        {
            var saved = _cashUps?.GetLatestForDay(_day);
            decimal floatAmount;
            if (saved != null)
                floatAmount = saved.OpeningFloat;
            else if (!TryParseMoney(_settings?.Get("CashFloat", "0.00"), out floatAmount))
                floatAmount = 0m;

            TxtFloat.Text   = floatAmount.ToString("F2", CultureInfo.InvariantCulture);
            TxtCounted.Text = saved == null ? string.Empty : saved.CountedCash.ToString("F2", CultureInfo.InvariantCulture);
            TxtNote.Text    = saved?.Note ?? string.Empty;
            if (saved != null) LblCashUpStatus.Text = $"Saved at {saved.ClosedAt:HH:mm}";
            RecalcCash();
        }

        private void RecalcCash()
        {
            if (LblCashSales == null) return;
            decimal floatAmount;
            if (!TryParseMoney(TxtFloat.Text, out floatAmount)) floatAmount = 0m;
            decimal expected = floatAmount + _cashSales;
            LblCashSales.Text = _cashSales.ToString("C2", NZD);
            LblExpected.Text  = expected.ToString("C2", NZD);

            decimal counted;
            if (!TryParseMoney(TxtCounted.Text, out counted))
            {
                LblVariance.Text      = "Enter the counted cash";
                LblVariance.ForeColor = ClrMuted;
                return;
            }
            decimal diff = counted - expected;
            LblVariance.Text      = DescribeVariance(diff, NZD);
            LblVariance.ForeColor = diff == 0m ? ClrGreen : Color.FromArgb(255, 110, 110);
        }

        /// <summary>Saves the cash-up shown on screen. Refuses (returns false) without a valid count.</summary>
        internal bool SaveCashUp()
        {
            if (_cashUps == null) { LblCashUpStatus.Text = "Cash-up saving is not available here."; return false; }
            var cashUp = CurrentCashUp();
            if (cashUp == null) { LblCashUpStatus.Text = "Enter the counted cash before saving."; return false; }

            _cashUps.Save(cashUp);
            LblCashUpStatus.Text = $"Saved at {cashUp.ClosedAt:HH:mm}";
            _reportText = BuildReportText();
            return true;
        }

        // The cash-up as currently entered, or null when the count is blank/invalid.
        private CashUp CurrentCashUp()
        {
            decimal floatAmount, counted;
            if (!TryParseMoney(TxtCounted.Text, out counted)) return null;
            if (!TryParseMoney(TxtFloat.Text, out floatAmount)) floatAmount = 0m;
            return new CashUp
            {
                Day = _day, OpeningFloat = floatAmount, CashSales = _cashSales, CountedCash = counted,
                Note = TxtNote.Text, ClosedAt = DateTime.Now,
            };
        }

        private static bool TryParseMoney(string text, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(text)) return false;
            const NumberStyles styles = NumberStyles.Number | NumberStyles.AllowCurrencySymbol;
            bool ok = decimal.TryParse(text.Trim(), styles, CultureInfo.InvariantCulture, out value)
                   || decimal.TryParse(text.Trim(), styles, NZD, out value);
            return ok && value >= 0m;
        }

        internal static string DescribeVariance(decimal diff, IFormatProvider culture)
            => diff == 0m ? "Balanced"
             : diff < 0m  ? "Short " + Math.Abs(diff).ToString("C2", culture)
             :              "Over " + diff.ToString("C2", culture);

        internal static string BuildTrustSummaryText(StatusSummary status, IReadOnlyList<DiscountLine> discounts)
        {
            var sb = new StringBuilder();
            status = status ?? new StatusSummary();
            sb.AppendLine($"Voided: {status.VoidedCount} order(s), {status.VoidedValue.ToString("C2", NZD)}");
            sb.AppendLine($"Removed: {status.RemovedCount} order(s)");
            if (discounts == null || discounts.Count == 0)
            {
                sb.AppendLine("Discounts: none");
            }
            else
            {
                sb.AppendLine($"Discounts: {discounts.Sum(d => d.Total).ToString("C2", NZD)} total");
                foreach (var d in discounts)
                    sb.AppendLine($"  {d.Code}  x{d.Orders}  -{d.Total.ToString("C2", NZD)}");
            }
            return sb.ToString();
        }

        // ── Print ─────────────────────────────────────────────────────────────

        private void PrintReport()
        {
            var pd = new PrintDocument();
            pd.DocumentName = $"Z-Report {_day:yyyy-MM-dd}";
            pd.PrintPage   += PrintPage;

            using (var preview = new PrintPreviewDialog
            {
                Document = pd,
                Width    = 700,
                Height   = 900,
                Text     = "Print Preview — End of Day Report",
            })
            {
                preview.ShowDialog(this);
            }
        }

        private void PrintPage(object sender, PrintPageEventArgs ev)
        {
            var boldFont   = new Font("Courier New", 10f, FontStyle.Bold);
            var normalFont = new Font("Courier New",  9f);
            var smallFont  = new Font("Courier New",  8f);

            float x        = ev.MarginBounds.Left;
            float y        = ev.MarginBounds.Top;
            float pageH    = ev.MarginBounds.Bottom;
            float lineH    = normalFont.GetHeight(ev.Graphics) + 2f;
            float pageW    = ev.MarginBounds.Width;

            foreach (string line in _reportText.Split('\n'))
            {
                if (y + lineH > pageH) break;   // single page; truncate if needed

                Font   f = line.StartsWith("===") || line.StartsWith("---")
                         ? boldFont : normalFont;
                ev.Graphics.DrawString(line.TrimEnd('\r'), f, Brushes.Black, x, y);
                y += f.GetHeight(ev.Graphics) + 2f;
            }

            boldFont.Dispose();
            normalFont.Dispose();
            smallFont.Dispose();
            ev.HasMorePages = false;
        }

        // ── Export ────────────────────────────────────────────────────────────

        private void ExportCsv()
        {
            using (var dlg = new SaveFileDialog
            {
                Filter   = "CSV files (*.csv)|*.csv",
                FileName = $"ZReport_{_day:yyyyMMdd}.csv",
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                System.IO.File.WriteAllText(dlg.FileName,
                    BuildZReportCsv(_day, _summary, _payments, _topItems, _status, _discounts, CurrentCashUp()));
                MessageBox.Show("Z-Report exported.", "Exported",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        internal static string BuildZReportCsv(DateTime day, OrderSummary summary, List<PaymentSplit> payments, List<TopItem> topItems,
                                               StatusSummary status = null, IReadOnlyList<DiscountLine> discounts = null, CashUp cashUp = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== PIZZA EXPRESS - Z-REPORT ===");
            sb.AppendLine($"Date: {day:yyyy-MM-dd}");
            sb.AppendLine($"Orders: {summary.TotalOrders},  Revenue: {CsvText.Money(summary.TotalRevenue)},  GST: {CsvText.Money(summary.TotalGst)},  Avg: {CsvText.Money(summary.AverageOrderValue)}");
            sb.AppendLine();
            sb.AppendLine("PAYMENT METHOD,ORDERS,REVENUE");
            foreach (var p in payments)
                sb.AppendLine($"{p.PaymentMethod ?? "Unknown"},{p.OrderCount},{CsvText.Money(p.Revenue)}");
            sb.AppendLine();
            sb.AppendLine("ITEM,QTY,REVENUE");
            foreach (var t in topItems)
                sb.AppendLine($"{CsvText.Quote(t.Item.Trim())},{(t.TotalQty > 0 ? t.TotalQty.ToString(CultureInfo.InvariantCulture) : "1")},{CsvText.Money(t.TotalRevenue)}");
            if (status != null)
            {
                sb.AppendLine();
                sb.AppendLine("STATUS,ORDERS,VALUE");
                sb.AppendLine($"Voided,{status.VoidedCount},{CsvText.Money(status.VoidedValue)}");
                sb.AppendLine($"Removed,{status.RemovedCount},");
            }
            if (discounts != null)
            {
                sb.AppendLine();
                sb.AppendLine("DISCOUNT CODE,ORDERS,TOTAL");
                foreach (var d in discounts)
                    sb.AppendLine($"{CsvText.Quote(d.Code)},{d.Orders},{CsvText.Money(d.Total)}");
            }
            sb.AppendLine();
            sb.AppendLine("CASH-UP,AMOUNT");
            if (cashUp == null)
            {
                sb.AppendLine("Cash not counted,");
            }
            else
            {
                sb.AppendLine($"Opening float,{CsvText.Money(cashUp.OpeningFloat)}");
                sb.AppendLine($"Cash sales,{CsvText.Money(cashUp.CashSales)}");
                sb.AppendLine($"Expected in drawer,{CsvText.Money(cashUp.ExpectedCash)}");
                sb.AppendLine($"Counted,{CsvText.Money(cashUp.CountedCash)}");
                sb.AppendLine($"Over/short,{CsvText.Money(cashUp.Variance)}");
            }
            return sb.ToString();
        }

        // ── Plain-text report builder (used for printing) ─────────────────────

        private string BuildReportText()
        {
            return BuildZReportText(_day, _summary, _payments, _topItems, null, _status, _discounts, CurrentCashUp());
        }

        internal static string BuildZReportText(DateTime day, OrderSummary summary, List<PaymentSplit> payments, List<TopItem> topItems,
                                                DateTime? printedAt = null, StatusSummary status = null,
                                                IReadOnlyList<DiscountLine> discounts = null, CashUp cashUp = null)
        {
            var sb = new StringBuilder();
            string sep = new string('=', 44);
            string line = new string('-', 44);

            sb.AppendLine(sep);
            sb.AppendLine(" PIZZA EXPRESS NZ - Z-REPORT");
            sb.AppendLine($" Date    : {day:dddd d MMMM yyyy}");
            sb.AppendLine($" Printed : {(printedAt ?? DateTime.Now):yyyy-MM-dd  HH:mm:ss}");
            sb.AppendLine(sep);
            sb.AppendLine();
            sb.AppendLine($" {"Orders",-22} {summary.TotalOrders,10}");
            sb.AppendLine($" {"Revenue (incl. GST)",-22} {summary.TotalRevenue,10:C2}");

            sb.AppendLine($" {"GST (15%)",-22} {summary.TotalGst,10:C2}");
            sb.AppendLine($" {"Average Order",-22} {summary.AverageOrderValue,10:C2}");
            sb.AppendLine();
            sb.AppendLine(line);
            sb.AppendLine(" PAYMENT BREAKDOWN");
            sb.AppendLine(line);
            foreach (var p in payments)
                sb.AppendLine($" {(p.PaymentMethod ?? "Unknown"),-20} x{p.OrderCount,3}   {p.Revenue,8:C2}");
            if (payments.Count == 0) sb.AppendLine(" (no sales)");

            sb.AppendLine();
            sb.AppendLine(line);
            sb.AppendLine(" TOP ITEMS");
            sb.AppendLine(line);
            foreach (var t in topItems)
                sb.AppendLine($" {t.Item.Trim(),-28} x{(t.TotalQty > 0 ? t.TotalQty : 1),2}  {t.TotalRevenue,8:C2}");
            if (topItems.Count == 0) sb.AppendLine(" (no items sold)");

            if (status != null || discounts != null)
            {
                status = status ?? new StatusSummary();
                sb.AppendLine();
                sb.AppendLine(line);
                sb.AppendLine(" VOIDS & DISCOUNTS");
                sb.AppendLine(line);
                sb.AppendLine($" {"Voided orders",-20} x{status.VoidedCount,3}   {status.VoidedValue,8:C2}");
                sb.AppendLine($" {"Removed orders",-20} x{status.RemovedCount,3}");
                foreach (var d in discounts ?? new List<DiscountLine>())
                    sb.AppendLine($" {("Discount " + d.Code),-20} x{d.Orders,3}   {("-" + d.Total.ToString("C2")),8}");
            }

            sb.AppendLine();
            sb.AppendLine(line);
            sb.AppendLine(" CASH-UP");
            sb.AppendLine(line);
            if (cashUp == null)
            {
                sb.AppendLine(" Cash not counted");
            }
            else
            {
                sb.AppendLine($" {"Opening float",-22} {cashUp.OpeningFloat,10:C2}");
                sb.AppendLine($" {"Cash sales",-22} {cashUp.CashSales,10:C2}");
                sb.AppendLine($" {"Expected in drawer",-22} {cashUp.ExpectedCash,10:C2}");
                sb.AppendLine($" {"Counted",-22} {cashUp.CountedCash,10:C2}");
                sb.AppendLine($" {"Over / short",-22} {DescribeVariance(cashUp.Variance, CultureInfo.CurrentCulture),10}");
                if (!string.IsNullOrWhiteSpace(cashUp.Note))
                    sb.AppendLine($" Note: {cashUp.Note}");
            }

            sb.AppendLine();
            sb.AppendLine(sep);
            return sb.ToString();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private Label MakeKpiBox(Panel parent, string caption, int index)
        {
            int w = 180;
            int x = 8 + index * (w + 8);
            var box = new Panel
            {
                Location  = new Point(x, 6),
                Size      = new Size(w, 64),
                BackColor = ClrSurface,
            };
            box.Controls.Add(new Label
            {
                Text      = caption,
                Font      = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = ClrMuted,
                AutoSize  = true,
                Location  = new Point(10, 8),
            });
            var value = new Label
            {
                Text      = "\u2014",
                Font      = new Font("Segoe UI", 16f, FontStyle.Bold),
                ForeColor = ClrAmber,
                AutoSize  = true,
                Location  = new Point(10, 26),
            };
            box.Controls.Add(value);
            parent.Controls.Add(box);
            return value;
        }

        private ListView MakeList(string[] headers, int[] widths)
        {
            var lv = new ListView
            {
                Dock          = DockStyle.Fill,
                View          = View.Details,
                FullRowSelect = true,
                GridLines     = true,
                MultiSelect   = false,
                BackColor     = Color.FromArgb(32, 32, 32),
                ForeColor     = ClrText,
                BorderStyle   = BorderStyle.None,
                Font          = new Font("Segoe UI", 9f),
            };
            for (int i = 0; i < headers.Length; i++)
                lv.Columns.Add(headers[i], widths[i]);
            FillWidth(lv);
            return lv;
        }

        private Panel WrapInGroup(string title, Control lv)
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = ClrBg, Padding = new Padding(4) };
            var lbl = new Label
            {
                Text      = title,
                Font      = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = ClrAmber,
                Dock      = DockStyle.Top,
                Height    = 22,
            };
            lv.Dock = DockStyle.Fill;
            p.Controls.Add(lv);
            p.Controls.Add(lbl);
            return p;
        }

        private static void ApplyBtn(Button btn, Color back, Color fore)
        {
            btn.FlatStyle                 = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor                 = back;
            btn.ForeColor                 = fore;
            btn.Font                      = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btn.Cursor                    = Cursors.Hand;
            btn.UseVisualStyleBackColor   = false;
        }
    }
}
