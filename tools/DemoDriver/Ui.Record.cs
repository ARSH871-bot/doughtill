using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    /// <summary>Readers and mouse helpers used by the recorded pass (status bar, labels next to captions, menus, lists).</summary>
    internal sealed partial class Ui
    {
        // ------------------------------------------------------------------ reading text

        /// <summary>Reads text by polling until the predicate accepts it (or the timeout passes); returns the last text read.</summary>
        public string ReadUntil(Func<string> read, Func<string, bool> accept, double timeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            string last = string.Empty;
            do
            {
                try { last = Collapse(read() ?? string.Empty); }
                catch (ElementNotAvailableException) { last = string.Empty; }
                catch (DriverFailure) { last = string.Empty; }
                catch (InvalidOperationException) { last = string.Empty; }
                if (accept(last)) return last;
                Thread.Sleep(_pacing.PollMs);
            }
            while (sw.Elapsed.TotalSeconds < timeoutSeconds);
            return last;
        }

        /// <summary>The first list view inside a container.</summary>
        public AutomationElement FindFirstList(AutomationElement root)
        {
            return WaitFor(() => root.FindFirst(TreeScope.Descendants, ListCondition), DefaultTimeout, "a list");
        }

        /// <summary>The edit box on the same row as a caption label, to the right of it (unnamed text boxes such as History search).</summary>
        public AutomationElement EditRightOf(AutomationElement root, string caption)
        {
            AutomationElement cap = FindName(root, caption, ControlType.Text, DefaultTimeout);
            Rectangle cr = Bounds(cap);
            AutomationElement best = null;
            int bestLeft = int.MaxValue;
            foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)))
            {
                if (IsOffscreen(e)) continue;
                Rectangle r = Bounds(e);
                int dy = Math.Abs((r.Y + r.Height / 2) - (cr.Y + cr.Height / 2));
                if (dy > Math.Max(cr.Height, r.Height) || r.Left < cr.Right - 2) continue;
                if (r.Left < bestLeft) { best = e; bestLeft = r.Left; }
            }
            if (best == null) throw new DriverFailure("No edit box found to the right of '" + caption + "'.");
            return best;
        }

        public string ReadId(AutomationElement root, string id)
        {
            return Collapse(TextOf(FindId(root, id, DefaultTimeout)));
        }

        public AutomationElement StatusBarElement(AutomationElement main)
        {
            return WaitFor(() => main.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.StatusBar)),
                DefaultTimeout, "the status bar");
        }

        private static IEnumerable<AutomationElement> TextsIn(AutomationElement root)
        {
            AutomationElementCollection c = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
            foreach (AutomationElement e in c) yield return e;
        }

        /// <summary>Left status bar text ("Cart is empty - ..." or "N items in cart | Total ..."); the label has no Name.</summary>
        public string StatusLeftText(AutomationElement main)
        {
            AutomationElement bar = StatusBarElement(main);
            foreach (AutomationElement t in TextsIn(bar))
            {
                string n = Collapse(SafeName(t));
                if (n.StartsWith("Cart is empty", StringComparison.Ordinal) || n.IndexOf(" in cart", StringComparison.Ordinal) >= 0) return n;
            }
            return string.Empty;
        }

        /// <summary>The live total label in the status bar ("Live total (incl. GST):  $X").</summary>
        public string LiveTotalText(AutomationElement main)
        {
            AutomationElement bar = StatusBarElement(main);
            foreach (AutomationElement t in TextsIn(bar))
            {
                string n = Collapse(SafeName(t));
                if (n.StartsWith("Live total (incl. GST):", StringComparison.Ordinal)) return n;
            }
            return string.Empty;
        }

        /// <summary>The text of a message box: its static text elements joined by a space.</summary>
        public string MessageText(AutomationElement dialog)
        {
            return Collapse(string.Join(" ", TextsIn(dialog).Select(t => SafeName(t))));
        }

        /// <summary>The nearest text (or edit) element on the same row, to the right of the caption.</summary>
        public AutomationElement TextRightOf(AutomationElement root, string caption)
        {
            AutomationElement cap = FindName(root, caption, ControlType.Text, DefaultTimeout);
            Rectangle cr = Bounds(cap);
            AutomationElement best = null;
            int bestLeft = int.MaxValue;
            foreach (AutomationElement t in TextsIn(root))
            {
                if (t.Equals(cap) || IsOffscreen(t)) continue;
                Rectangle r = Bounds(t);
                int dy = Math.Abs((r.Y + r.Height / 2) - (cr.Y + cr.Height / 2));
                if (dy > Math.Max(8, cr.Height) / 2 + 4 || r.Left < cr.Right - 2) continue;
                if (r.Left < bestLeft) { best = t; bestLeft = r.Left; }
            }
            if (best == null) throw new DriverFailure("No text found to the right of '" + caption + "'.");
            return best;
        }

        /// <summary>The nearest text element below a caption (KPI cards: caption on top, value underneath).</summary>
        public AutomationElement TextBelow(AutomationElement root, string caption)
        {
            AutomationElement cap = FindName(root, caption, ControlType.Text, DefaultTimeout);
            Rectangle cr = Bounds(cap);
            AutomationElement best = null;
            int bestTop = int.MaxValue;
            foreach (AutomationElement t in TextsIn(root))
            {
                if (t.Equals(cap) || IsOffscreen(t)) continue;
                Rectangle r = Bounds(t);
                int cx = r.X + r.Width / 2;
                bool sameColumn = cx >= cr.Left - 10 && cx <= cr.Right + 10 || (r.Left <= cr.Right && r.Right >= cr.Left);
                if (!sameColumn || r.Top < cr.Bottom - 2 || r.Top > cr.Bottom + 60) continue;
                if (r.Top < bestTop) { best = t; bestTop = r.Top; }
            }
            if (best == null) throw new DriverFailure("No text found below '" + caption + "'.");
            return best;
        }

        /// <summary>
        /// The list view under a title label (the group titles are plain labels and UI Automation names the grids after the
        /// wrong neighbour, so the grid is found by position: same left edge, nearest below the title).
        /// </summary>
        public AutomationElement GridBelow(AutomationElement root, string title)
        {
            AutomationElement cap = FindName(root, title, ControlType.Text, DefaultTimeout);
            Rectangle cr = Bounds(cap);
            AutomationElement best = null;
            int bestTop = int.MaxValue;
            foreach (AutomationElement g in root.FindAll(TreeScope.Descendants, ListCondition))
            {
                if (IsOffscreen(g)) continue;
                Rectangle r = Bounds(g);
                if (Math.Abs(r.Left - cr.Left) > 12 || r.Top < cr.Bottom - 4) continue;
                if (r.Top < bestTop) { best = g; bestTop = r.Top; }
            }
            if (best == null) throw new DriverFailure("No list found under the title '" + title + "'.");
            return best;
        }

        // ------------------------------------------------------------------ mouse helpers

        /// <summary>Moves the cursor onto an element and rests there (pointing at something the narration talks about).</summary>
        public void HoverOver(AutomationElement e, string what)
        {
            EnsureVisible(e, what);
            _input.MoveTo(Center(e), what);
            Thread.Sleep(TimeSpan.FromSeconds(_pacing.HoverOverSeconds));
        }

        public void HoverAt(Point p, string what)
        {
            _input.MoveTo(p, what);
            Thread.Sleep(TimeSpan.FromSeconds(_pacing.HoverOverSeconds));
        }

        /// <summary>
        /// Right-clicks a list row (on its first cell: the app selects the row under the cursor through the item's label hit
        /// test) and chooses a context menu item by its text.
        /// </summary>
        public void RightClickMenu(AutomationElement row, string what, string menuText)
        {
            EnsureVisible(row, what);
            AutomationElement first = row.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
            Point at = first != null && !IsOffscreen(first) ? Center(first) : Center(row);
            _input.RightClick(at, what);
            AutomationElement item = WaitFor(() => FindMenuItem(menuText), _pacing.DialogWaitSeconds, "context menu item '" + menuText + "'");
            WaitUntil(() => item.Current.IsEnabled, _pacing.ShortWaitSeconds, "context menu item '" + menuText + "' to be enabled");
            Click(item, "menu item " + menuText);
        }

        private AutomationElement FindMenuItem(string text)
        {
            AutomationElementCollection kids = AutomationElement.RootElement.FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ProcessIdProperty, _app.Id));
            foreach (AutomationElement k in kids)
            {
                AutomationElement e = k.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.NameProperty, text),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
                    new PropertyCondition(AutomationElement.IsOffscreenProperty, false)));
                if (e != null) return e;
            }
            return null;
        }

        // ------------------------------------------------------------------ settings grid

        /// <summary>The Settings grid's Value cell ("Value Row N") of the row whose Setting cell ("Setting Row N") reads the label.</summary>
        public AutomationElement SettingsValueCell(AutomationElement table, string label)
        {
            return WaitFor(() =>
            {
                foreach (AutomationElement cell in table.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)))
                {
                    string name = SafeName(cell);
                    if (!name.StartsWith("Setting Row ", StringComparison.Ordinal)) continue;
                    if (!string.Equals(TextOf(cell), label, StringComparison.Ordinal)) continue;
                    return TryFindName(table, "Value Row " + name.Substring("Setting Row ".Length), ControlType.Edit);
                }
                return null;
            }, DefaultTimeout, "Value cell of setting '" + label + "'");
        }

        // ------------------------------------------------------------------ lists

        private static readonly Condition RowCondition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));

        private static readonly Condition ListCondition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataGrid),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List));

        /// <summary>The rows of a WinForms list view (UI Automation shows it as a data grid of data items, or as a list of list items).</summary>
        public static List<AutomationElement> ListItemsOf(AutomationElement list)
        {
            var items = new List<AutomationElement>();
            foreach (AutomationElement e in list.FindAll(TreeScope.Children, RowCondition)) items.Add(e);
            if (items.Count == 0)
                foreach (AutomationElement e in list.FindAll(TreeScope.Descendants, RowCondition)) items.Add(e);
            return items;
        }

        /// <summary>
        /// The cell texts of a list row. A row exposes its sub-items as child elements; when it exposes none, its own name
        /// is used as a single cell. Empty cells are kept so column positions stay stable.
        /// </summary>
        public static string[] RowCells(AutomationElement row)
        {
            var cells = new List<string>();
            foreach (AutomationElement c in row.FindAll(TreeScope.Children, Condition.TrueCondition))
                cells.Add(Collapse(TextOf(c)));
            if (cells.Count == 0) cells.Add(Collapse(SafeName(row)));
            return cells.ToArray();
        }

        // ------------------------------------------------------------------ windows

        /// <summary>Waits for a window of the app whose title matches the pattern (prefix, or * wildcards).</summary>
        public AutomationElement WindowLike(string pattern, double timeoutSeconds)
        {
            AutomationElement w = WaitFor(() => TopWindows().FirstOrDefault(x => InputGuard.TitleMatches(SafeName(x), pattern)), timeoutSeconds, "window '" + pattern + "'");
            _input.Gate.Mark(); // a window opening is a visible result
            return w;
        }

        public AutomationElement TryWindowLike(string pattern, double timeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                AutomationElement w = TopWindows().FirstOrDefault(x => InputGuard.TitleMatches(SafeName(x), pattern));
                if (w != null) return w;
                Thread.Sleep(_pacing.PollMs);
            }
            while (sw.Elapsed.TotalSeconds < timeoutSeconds);
            return null;
        }

        public bool WindowLikeGone(string pattern, double timeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                if (!TopWindows().Any(x => InputGuard.TitleMatches(SafeName(x), pattern))) return true;
                Thread.Sleep(_pacing.PollMs);
            }
            while (sw.Elapsed.TotalSeconds < timeoutSeconds);
            return false;
        }

        /// <summary>Clicks a title-bar button (Minimize, Maximize, Restore, Close) of a window with the mouse.</summary>
        public void ClickTitleButton(AutomationElement window, string buttonName)
        {
            AutomationElement bar = WaitFor(() => window.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TitleBar)),
                _pacing.DialogWaitSeconds, "the title bar of '" + SafeName(window) + "'");
            AutomationElement b = FindName(bar, buttonName, ControlType.Button, _pacing.DialogWaitSeconds);
            Click(b, "title bar button " + buttonName);
        }

        /// <summary>Handle of a window of the app (the UIA native window handle), or zero.</summary>
        public static IntPtr HandleOf(AutomationElement w)
        {
            try { return new IntPtr(w.Current.NativeWindowHandle); }
            catch (Exception) { return IntPtr.Zero; }
        }
    }
}
