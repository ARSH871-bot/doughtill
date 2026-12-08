using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    internal sealed partial class RecordPass
    {
        private const string HistoryTitle = "Pizza Express - Order History";
        private const string SalesTitle = "Pizza Express*Sales Report";
        private const string EndOfDayTitle = "Pizza Express*End of Day Report*";
        private const string SettingsTitle = "Pizza Express - Settings";

        private AutomationElement _hist;

        // ------------------------------------------------------------------ scene 5: order history

        private static readonly Regex CountText = new Regex(@"^\d+ orders?$|^\d+ results?$", RegexOptions.Compiled);

        private string HistText(Func<string, bool> pick)
        {
            foreach (AutomationElement t in _hist.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
            {
                string n = Ui.Collapse(Ui.SafeName(t));
                if (pick(n)) return n;
            }
            return string.Empty;
        }

        private string HistStats() { return HistText(n => n.StartsWith("All time:", StringComparison.Ordinal)); }

        private string HistCount() { return HistText(n => CountText.IsMatch(n)); }

        private List<AutomationElement> HistRows()
        {
            return Ui.ListItemsOf(_ui.FindFirstList(_hist));
        }

        private static string RowText(AutomationElement row, int skipCells)
        {
            string[] cells = Ui.RowCells(row);
            return string.Join(" | ", cells.Skip(skipCells));
        }

        private AutomationElement HistRowOf(string customer)
        {
            return _ui.WaitFor(() => HistRows().FirstOrDefault(r => RowText(r, 0).IndexOf(customer, StringComparison.Ordinal) >= 0),
                _ui.DefaultTimeout, "the history row of '" + customer + "'");
        }

        private string HistStatusOf(string customer)
        {
            AutomationElement row = HistRows().FirstOrDefault(r => RowText(r, 0).IndexOf(customer, StringComparison.Ordinal) >= 0);
            if (row == null) return string.Empty;
            string[] cells = Ui.RowCells(row);
            return cells.Length == 0 ? string.Empty : cells[cells.Length - 1];
        }

        private void ClickHist(string button)
        {
            _ui.ClickButton(_hist, button);
        }

        /// <summary>The reason dialog of Void Order / Remove Order: pick the list item, then press the dialog's button.</summary>
        private void ChooseReason(string dialogTitle, string reason)
        {
            using (_ui.Expect(dialogTitle))
            {
                AutomationElement dlg = _ui.Window(dialogTitle, _ui.DefaultTimeout);
                DumpIfAsked(dlg, "reason-" + dialogTitle.Replace(' ', '_'));
                AutomationElement item = _ui.FindName(dlg, reason, ControlType.ListItem, _ui.DefaultTimeout);
                _ui.Click(item, "reason '" + reason + "'");
                Hold();
                _ui.ClickButton(dlg, dialogTitle);
                if (!_ui.WindowGone(dialogTitle, _pacing.WindowWaitSeconds)) throw new DriverFailure("The '" + dialogTitle + "' dialog did not close.");
            }
        }

        private void SetHistCheck(string name, bool wanted)
        {
            AutomationElement cb = _ui.FindName(_hist, name, ControlType.CheckBox, _ui.DefaultTimeout);
            if (Ui.IsToggledOn(cb) == wanted) return;
            _ui.Click(cb, "check box '" + name + "'");
            _ui.WaitUntil(() => Ui.IsToggledOn(cb) == wanted, _pacing.ShortWaitSeconds, "'" + name + "' to be " + (wanted ? "ticked" : "cleared"));
        }

        /// <summary>
        /// Keeps a print preview on screen for PreviewHoldSeconds with the cursor drifting slowly across the page, so the hold is
        /// motion (not dead air) and the cursor never rests on anything with a tooltip.
        /// </summary>
        private void HoldOnPreview()
        {
            AutomationElement preview = _ui.Window("Print Preview", _ui.DefaultTimeout);
            System.Drawing.Rectangle b = Ui.Bounds(preview);
            int cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int step = 0;
            while (sw.Elapsed.TotalSeconds < _pacing.PreviewHoldSeconds)
            {
                _ui.HoverAt(new System.Drawing.Point(cx + (step++ % 2 == 0 ? -150 : 150), cy), "print preview page");
            }
        }

        private void Scene5()
        {
            IDisposable histScope = _ui.Expect(HistoryTitle);
            try
            {
                _n.Line("s5-01", () =>
                {
                    _ui.Click(_ui.FindButton(_main, "Order History", false, _ui.DefaultTimeout), "toolbar Order History");
                    _hist = _ui.Window(HistoryTitle, _ui.DefaultTimeout);
                    DumpIfAsked(_hist, "history");
                    Eq("scene5.statsBefore", HistStats);
                    AutomationElement search = _ui.EditRightOf(_hist, "Search:");
                    _ui.Click(search, "history search box");
                    _input.TypeText(V("5.3"), "history search box");
                    Eq("scene5.resultCountSearch", HistCount);
                    Eq("history.mainRow", () => HistRows().Count == 0 ? string.Empty : RowText(HistRows()[0], 1));
                });

                _n.Line("s5-02", () =>
                {
                    _ui.Click(HistRows()[0], "history row of Arsh");
                    ClickHist("View Details");
                    ReadAndDismiss("Order Details", "OK", TextMatch.Contains, "history.detailDiscount", "history.detailNet", "history.detailGst", "history.detailTotal");
                });

                _n.Line("s5-03", () =>
                {
                    _dialogScope = _ui.Expect("Reprint Receipt", "Print Preview");
                    ClickHist("Reprint Receipt");
                    AutomationElement dlg = _ui.Window("Reprint Receipt", _ui.DefaultTimeout);
                    DumpIfAsked(dlg, "reprint");
                    Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
                    _ui.ClickButton(dlg, "Print");
                    _ui.Window("Print Preview", _ui.DefaultTimeout);
                    HoldOnPreview();
                });

                _n.Line("s5-04", () =>
                {
                    ClosePreview();
                    _ui.WaitUntil(() => _ui.TryWindow("Reprint Receipt", _pacing.PollMs / 1000.0) == null, _pacing.WindowWaitSeconds, "the reprint dialog to close");
                    _dialogScope.Dispose();
                    _dialogScope = null;
                    AutomationElement search = _ui.EditRightOf(_hist, "Search:");
                    _ui.Click(search, "history search box");
                    _input.SelectLine();
                    _input.PressChord("Delete");
                    Eq("scene5.resultCountAll", HistCount);
                    _ui.Click(HistRowOf("Olivia Test"), "history row of Olivia Test");
                });

                _n.Line("s5-05", () =>
                {
                    using (_ui.Expect(LoginTitle, "Void Order"))
                    {
                        ClickHist("Void Order");
                        OptionalPin();
                        ChooseReason("Void Order", "Customer cancelled");
                    }
                    Eq("scene5.voidedStatus", () => HistStatusOf("Olivia Test"));
                    _ui.Click(HistRowOf("Olivia Test"), "history row of Olivia Test");
                    ClickHist("View Details");
                    ReadAndDismiss("Order Details", "OK", TextMatch.Contains, "scene5.voidDetailStatus", "scene5.voidDetailReason");
                });

                _n.Line("s5-06", () =>
                {
                    _ui.Click(HistRowOf("Zed Test"), "history row of Zed Test");
                    using (_ui.Expect(LoginTitle, "Remove Order"))
                    {
                        ClickHist("Remove Order");
                        RequiredPin();
                        ChooseReason("Remove Order", "Test order");
                    }
                });

                _n.Line("s5-07", () =>
                {
                    Eq("scene5.countAfterRemove", HistCount);
                    SetHistCheck("Show removed", true);
                    Eq("scene5.removedStatus", () => HistStatusOf("Zed Test"));
                    Eq("scene5.countShowRemoved", HistCount);
                });

                _n.Line("s5-08", () =>
                {
                    SetHistCheck("Show removed", false);
                    Eq("scene5.statsAfter", HistStats);
                    foreach (AutomationElement t in _hist.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
                        if (Ui.Collapse(Ui.SafeName(t)).StartsWith("All time:", StringComparison.Ordinal)) _ui.HoverOver(t, "history totals");
                    ClickHist("Close");
                    if (!_ui.WindowGone(HistoryTitle, _pacing.WindowWaitSeconds)) throw new DriverFailure("The Order History window did not close.");
                });
            }
            finally
            {
                histScope.Dispose();
            }
        }

        // ------------------------------------------------------------------ scene 6: reports

        private AutomationElement _report;

        private void EqKpi(string key, string caption)
        {
            Eq(key, () => Ui.TextOf(_ui.TextBelow(_report, caption)));
        }

        /// <summary>The cells of the first row of the list inside a named group box, after skipping leading cells.</summary>
        private string GroupRow(string group, int skip, Func<string[], bool> pick)
        {
            AutomationElement grid = _ui.GridBelow(_report, group);
            foreach (AutomationElement row in Ui.ListItemsOf(grid))
            {
                string[] cells = Ui.RowCells(row);
                if (pick(cells)) return string.Join(" | ", cells.Skip(skip));
            }
            return string.Empty;
        }

        private void Scene6()
        {
            _n.Line("s6-01", () =>
            {
                using (_ui.Expect(SalesTitle))
                {
                    _input.PressChord(V("6.1").Split(' ')[0]);
                    _report = _ui.WindowLike(SalesTitle, _ui.DefaultTimeout);
                    DumpIfAsked(_report, "sales-report");
                    Hold();
                }
            });

            _n.Line("s6-02", () =>
            {
                using (_ui.Expect(SalesTitle))
                {
                    EqKpi("report.orders", "ORDERS");
                    EqKpi("report.total", "REVENUE");
                    EqKpi("report.gst", "GST");
                    EqKpi("report.avg", "AVG ORDER");
                    _ui.HoverOver(_ui.TextBelow(_report, "REVENUE"), "report revenue");
                }
            });

            _n.Line("s6-03", () =>
            {
                using (_ui.Expect(SalesTitle))
                {
                    Eq("report.dailyRow", () => GroupRow("Daily Breakdown", 1, c => true));
                    Eq("report.payCash", () => GroupRow("Payment Methods", 0, c => c.Length > 0 && c[0] == "Cash"));
                    Eq("report.payCredit", () => GroupRow("Payment Methods", 0, c => c.Length > 0 && c[0] == "Credit Card"));
                    Eq("report.payDebit", () => GroupRow("Payment Methods", 0, c => c.Length > 0 && c[0] == "Debit Card"));
                    Hold();
                    _ui.ClickButton(_report, "Close");
                    if (!_ui.WindowLikeGone(SalesTitle, _pacing.WindowWaitSeconds)) throw new DriverFailure("The Sales Report did not close.");
                }
            });

            _n.Line("s6-04", () =>
            {
                _dialogScope = _ui.Expect(EndOfDayTitle);
                _ui.Click(_ui.FindButton(_main, "End of Day", false, _ui.DefaultTimeout), "toolbar End of Day");
                _report = _ui.WindowLike(EndOfDayTitle, _ui.DefaultTimeout);
                DumpIfAsked(_report, "end-of-day");
                EqKpi("eod.orders", "ORDERS");
                EqKpi("eod.revenue", "REVENUE");
                EqKpi("eod.gst", "GST");
                EqKpi("eod.avg", "AVG ORDER");
                Eq("eod.trustSummary", TrustSummaryText);
            });

            _n.Line("s6-05", () =>
            {
                Eq("eod.float", () => Ui.TextOf(_ui.FindName(_report, "Opening float", ControlType.Edit, _ui.DefaultTimeout)));
                Eq("eod.cashSales", () => Ui.TextOf(_ui.TextRightOf(_report, "Cash sales today")));
                Eq("eod.cashExpected", () => Ui.TextOf(_ui.TextRightOf(_report, "Expected in drawer")));
                _ui.HoverOver(_ui.TextRightOf(_report, "Expected in drawer"), "expected in drawer");
            });

            _n.Line("s6-06", () =>
            {
                AutomationElement counted = _ui.FindName(_report, "Counted cash", ControlType.Edit, _ui.DefaultTimeout);
                _ui.Click(counted, "counted cash");
                _input.SelectLine();
                _input.TypeText(V("6.15"), "counted cash");
                Eq("eod.counted", () => Ui.TextOf(counted));
                Eq("eod.overShort", () => Ui.TextOf(_ui.TextRightOf(_report, "Over / short")));
            });

            _n.Line("s6-07", () =>
            {
                AutomationElement note = _ui.FindName(_report, "Cash-up note", ControlType.Edit, _ui.DefaultTimeout);
                _ui.Click(note, "cash-up note");
                _input.TypeText(V("6.17"), "cash-up note");
                _ui.ClickButton(_report, "Save cash-up");
                Eq("eod.savedStatus", () => SavedStatusText(), TextMatch.StartsWith);
                _dialogScope.Dispose();
                _dialogScope = _ui.Expect(EndOfDayTitle, "Print Preview");
                _ui.ClickButton(_report, "Print Report");
                _ui.Window("Print Preview", _ui.DefaultTimeout);
                HoldOnPreview();
                ClosePreview();
                _ui.ClickButton(_report, "Close");
                if (!_ui.WindowLikeGone(EndOfDayTitle, _pacing.WindowWaitSeconds)) throw new DriverFailure("The End of Day window did not close.");
                _dialogScope.Dispose();
                _dialogScope = null;
            });
        }

        private string SavedStatusText()
        {
            foreach (AutomationElement t in _report.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
            {
                string n = Ui.Collapse(Ui.SafeName(t));
                if (n.StartsWith("Saved at", StringComparison.Ordinal)) return n;
            }
            return string.Empty;
        }

        /// <summary>The Voids and Discounts label: one entry per line, joined with " / " as in the storyboard.</summary>
        private string TrustSummaryText()
        {
            // The group title loses its ampersand in UI Automation ("Voids  Discounts Today"); the summary label starts "Voided:".
            string raw = string.Empty;
            foreach (AutomationElement t in _report.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
                if (Ui.SafeName(t).TrimStart().StartsWith("Voided:", StringComparison.Ordinal)) { raw = Ui.TextOf(t); break; }
            return string.Join(" / ", raw.Replace("\r", string.Empty).Split('\n').Select(l => Ui.Collapse(l)).Where(l => l.Length > 0));
        }
    }
}
