using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    /// <summary>
    /// UI Automation helpers over the app process: find by AutomationId (= WinForms control Name) or by text,
    /// wait with timeouts, read values, and click through the visible-mouse <see cref="InputDriver"/>.
    /// </summary>
    internal sealed partial class Ui
    {
        private readonly Process _app;
        private readonly Pacing _pacing;
        private readonly InputDriver _input;
        private readonly DriverLog _log;

        public Ui(Process app, Pacing pacing, InputDriver input, DriverLog log)
        {
            _app = app;
            _pacing = pacing;
            _input = input;
            _log = log;
            input.Guard.AppWindowTitles = OpenDialogTitles;
        }

        /// <summary>Declares dialogs (title prefixes) the current step expects; dispose when the step ends.</summary>
        public IDisposable Expect(params string[] titles)
        {
            return _input.Guard.Expect(titles);
        }

        /// <summary>The main window handle (excluded from the dialog list); set once the window exists.</summary>
        public IntPtr MainHandle;

        /// <summary>
        /// Titles of the app's visible, titled top-level windows other than the main window. A plain Win32 enumeration
        /// filtered by process id (menus, combo popups, tooltips and shadows have no title and are skipped).
        /// </summary>
        private List<string> OpenDialogTitles()
        {
            var titles = new List<string>();
            foreach (var w in Native.VisibleWindowsOfProcess(_app.Id))
            {
                if (w.Key == MainHandle) continue;
                if (string.IsNullOrEmpty(w.Value)) continue;
                if (w.Value.StartsWith("Pizza Express New Zealand", StringComparison.Ordinal)) continue;
                titles.Add(w.Value);
            }
            return titles;
        }

        public int Pid { get { return _app.Id; } }

        /// <summary>Folder for diagnostic dumps (the run's --out).</summary>
        public string DiagDir;

        public Pacing Pacing { get { return _pacing; } }

        public InputDriver Input { get { return _input; } }

        public DriverLog Log { get { return _log; } }

        // ------------------------------------------------------------------ windows

        /// <summary>
        /// All windows of the app process: the top-level ones plus owned dialogs. UI Automation lists an owned
        /// window (Settings, message boxes, ...) as a child of its owner, not of the desktop, so both are searched.
        /// </summary>
        public List<AutomationElement> TopWindows()
        {
            var list = new List<AutomationElement>();
            AutomationElementCollection all = AutomationElement.RootElement.FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ProcessIdProperty, _app.Id));
            foreach (AutomationElement e in all) AddWithOwned(e, list, 0);
            return list;
        }

        private static void AddWithOwned(AutomationElement w, List<AutomationElement> list, int depth)
        {
            list.Add(w);
            if (depth >= 3) return;
            AutomationElementCollection kids = w.FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window));
            foreach (AutomationElement k in kids) AddWithOwned(k, list, depth + 1);
        }

        public string TopWindowSummary()
        {
            try
            {
                return string.Join(" | ", TopWindows().Select(w => "'" + SafeName(w) + "'"));
            }
            catch (Exception ex)
            {
                return "(could not enumerate: " + ex.Message + ")";
            }
        }

        public AutomationElement MainWindow(double timeoutSeconds)
        {
            AutomationElement w = WaitFor(() => TopWindows().FirstOrDefault(x => SafeName(x).StartsWith("Pizza Express New Zealand", StringComparison.Ordinal)),
                timeoutSeconds, "main window 'Pizza Express New Zealand...'");
            return w;
        }

        /// <summary>Waits for a top-level window of the app whose title starts with the given text.</summary>
        public AutomationElement Window(string titleStart, double timeoutSeconds)
        {
            AutomationElement w = WaitFor(() => TopWindows().FirstOrDefault(x => SafeName(x).StartsWith(titleStart, StringComparison.Ordinal)),
                timeoutSeconds, "window '" + titleStart + "...'");
            _input.Gate.Mark(); // a window opening is a visible result
            return w;
        }

        public AutomationElement TryWindow(string titleStart, double timeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                AutomationElement w = TopWindows().FirstOrDefault(x => SafeName(x).StartsWith(titleStart, StringComparison.Ordinal));
                if (w != null) return w;
                Thread.Sleep(_pacing.PollMs);
            }
            while (sw.Elapsed.TotalSeconds < timeoutSeconds);
            return null;
        }

        public bool WindowGone(string titleStart, double timeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                if (!TopWindows().Any(x => SafeName(x).StartsWith(titleStart, StringComparison.Ordinal))) return true;
                Thread.Sleep(_pacing.PollMs);
            }
            while (sw.Elapsed.TotalSeconds < timeoutSeconds);
            return false;
        }

        // ------------------------------------------------------------------ finding

        private readonly Dictionary<string, AutomationElement> _idCache = new Dictionary<string, AutomationElement>();

        private static string CacheKey(AutomationElement root, string id)
        {
            return string.Join(",", root.GetRuntimeId()) + "|" + id;
        }

        public AutomationElement FindId(AutomationElement root, string id, double timeoutSeconds)
        {
            // WinForms controls live as long as their form, so a found element stays valid; re-use it while it is on screen.
            AutomationElement cached;
            string key = null;
            try
            {
                key = CacheKey(root, id);
                if (_idCache.TryGetValue(key, out cached) && !cached.Current.IsOffscreen) return cached;
            }
            catch (Exception) { _idCache.Remove(key ?? string.Empty); }

            AutomationElement found = FindIdSlow(root, id, timeoutSeconds);
            if (key != null) _idCache[key] = found;
            return found;
        }

        /// <summary>Sets many check boxes with one UI Automation query (ids not listed are left alone).</summary>
        public void SetCheckedMany(AutomationElement container, IDictionary<string, bool> wanted)
        {
            AutomationElementCollection all = container.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
            foreach (AutomationElement cb in all)
            {
                bool want;
                if (!wanted.TryGetValue(cb.Current.AutomationId, out want)) continue;
                if (IsToggledOn(cb) == want) continue;
                string id = cb.Current.AutomationId;
                Click(cb, id);
                WaitUntil(() => IsToggledOn(cb) == want, _pacing.ShortWaitSeconds, "'" + id + "' to become " + (want ? "checked" : "unchecked"));
            }
        }

        private AutomationElement FindIdSlow(AutomationElement root, string id, double timeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            return WaitFor(() =>
            {
                AutomationElementCollection c = root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, id));
                foreach (AutomationElement e in c)
                    if (!IsOffscreen(e)) return e;

                // Some WinForms controls (the NumericUpDown spinner) are not in the control view; look in the raw view.
                if (c.Count == 0 && sw.Elapsed.TotalSeconds > 0.4)
                {
                    AutomationElement r = RawFind(root, id, 14);
                    if (r != null && !IsOffscreen(r)) return r;
                }

                // Present but off screen for a while (scrolled out of view): hand it back so it can be scrolled into view.
                if (c.Count > 0 && sw.Elapsed.TotalSeconds > 1.5) return c[0];
                return null;
            }, timeoutSeconds, "control '" + id + "'");
        }

        /// <summary>Depth-first search of the raw UIA view by AutomationId.</summary>
        public static AutomationElement RawFind(AutomationElement root, string id, int maxDepth)
        {
            if (maxDepth < 0) return null;
            AutomationElement child = TreeWalker.RawViewWalker.GetFirstChild(root);
            while (child != null)
            {
                string cid;
                try { cid = child.Current.AutomationId; }
                catch (ElementNotAvailableException) { cid = null; }
                if (cid == id) return child;
                AutomationElement found = RawFind(child, id, maxDepth - 1);
                if (found != null) return found;
                child = TreeWalker.RawViewWalker.GetNextSibling(child);
            }
            return null;
        }

        /// <summary>Sets a NumericUpDown: click into its edit part (not the arrows), select all, type, Tab to commit.</summary>
        public void SetNumeric(AutomationElement root, string id, int value)
        {
            AutomationElement spin = FindId(root, id, DefaultTimeout);
            AutomationElement edit = spin.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))
                                     ?? RawFindType(spin, ControlType.Edit);
            AutomationElement target = edit ?? spin;
            if (string.Equals(Collapse(TextOf(target)), value.ToString(), StringComparison.Ordinal)) return;
            ClickAt(target, 0.3, 0.5, id);
            _input.PressChord("Ctrl+A");
            _input.TypeText(value.ToString(), id);
            _input.PressChord("Tab");
            AutomationElement readBack = edit ?? spin;
            _input.Gate.Mark();
            WaitUntil(() => string.Equals(Collapse(TextOf(readBack)), value.ToString(), StringComparison.Ordinal), _pacing.ShortWaitSeconds, id + " to read " + value);
        }

        private static AutomationElement RawFindType(AutomationElement root, ControlType type)
        {
            AutomationElement child = TreeWalker.RawViewWalker.GetFirstChild(root);
            while (child != null)
            {
                if (child.Current.ControlType == type) return child;
                AutomationElement f = RawFindType(child, type);
                if (f != null) return f;
                child = TreeWalker.RawViewWalker.GetNextSibling(child);
            }
            return null;
        }

        public AutomationElement TryFindId(AutomationElement root, string id)
        {
            AutomationElementCollection c = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, id));
            foreach (AutomationElement e in c) if (!IsOffscreen(e)) return e;
            return c.Count > 0 ? c[0] : null;
        }

        /// <summary>Finds a descendant by exact Name; optional control type.</summary>
        public AutomationElement FindName(AutomationElement root, string name, ControlType type, double timeoutSeconds)
        {
            return WaitFor(() => TryFindName(root, name, type), timeoutSeconds,
                (type == null ? "element" : type.ProgrammaticName) + " '" + name + "'");
        }

        public AutomationElement TryFindName(AutomationElement root, string name, ControlType type)
        {
            Condition cond = new PropertyCondition(AutomationElement.NameProperty, name);
            if (type != null) cond = new AndCondition(cond, new PropertyCondition(AutomationElement.ControlTypeProperty, type));
            AutomationElementCollection c = root.FindAll(TreeScope.Descendants, cond);
            foreach (AutomationElement e in c) if (!IsOffscreen(e)) return e;
            return c.Count > 0 ? c[0] : null;
        }

        /// <summary>Finds a button by its exact text, or by text that ends with the given suffix (gear glyph buttons).</summary>
        public AutomationElement FindButton(AutomationElement root, string text, bool endsWith, double timeoutSeconds)
        {
            return WaitFor(() => TryFindButton(root, text, endsWith), timeoutSeconds, "button '" + text + "'");
        }

        public AutomationElement TryFindButton(AutomationElement root, string text, bool endsWith)
        {
            AutomationElementCollection c = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            AutomationElement fallback = null;
            foreach (AutomationElement e in c)
            {
                string n = SafeName(e);
                bool match = endsWith ? n.EndsWith(text, StringComparison.Ordinal) : (n == text || StripMnemonic(n) == text);
                if (!match) continue;
                if (!IsOffscreen(e)) return e;
                if (fallback == null) fallback = e;
            }
            return fallback;
        }

        private static string StripMnemonic(string s)
        {
            return s.Replace("&", string.Empty);
        }

        // ------------------------------------------------------------------ waiting

        public T WaitFor<T>(Func<T> probe, double timeoutSeconds, string what) where T : class
        {
            var sw = Stopwatch.StartNew();
            Exception last = null;
            do
            {
                try
                {
                    T r = probe();
                    if (r != null) return r;
                }
                catch (ElementNotAvailableException ex) { last = ex; }
                catch (InvalidOperationException ex) { last = ex; }
                catch (System.Runtime.InteropServices.COMException ex) { last = ex; }
                Thread.Sleep(_pacing.PollMs);
            }
            while (sw.Elapsed.TotalSeconds < timeoutSeconds);

            throw new DriverFailure("Timed out after " + timeoutSeconds.ToString("0.#") + " s waiting for " + what +
                                    ". App windows: " + TopWindowSummary() + (last != null ? " (last error: " + last.Message + ")" : string.Empty));
        }

        public void WaitUntil(Func<bool> condition, double timeoutSeconds, string what)
        {
            WaitFor(() => condition() ? (object)"ok" : null, timeoutSeconds, what);
        }

        public double DefaultTimeout { get { return _pacing.WaitTimeoutSeconds; } }

        // ------------------------------------------------------------------ reading

        public static string SafeName(AutomationElement e)
        {
            try { return e.Current.Name ?? string.Empty; }
            catch (ElementNotAvailableException) { return string.Empty; }
        }

        public static bool IsOffscreen(AutomationElement e)
        {
            try { return e.Current.IsOffscreen; }
            catch (ElementNotAvailableException) { return true; }
        }

        /// <summary>The element's text: ValuePattern value when it has one, else its Name.</summary>
        public static string TextOf(AutomationElement e)
        {
            object p;
            if (e.TryGetCurrentPattern(ValuePattern.Pattern, out p))
                return ((ValuePattern)p).Current.Value ?? string.Empty;
            return SafeName(e);
        }

        /// <summary>Text with whitespace collapsed and trimmed (the storyboard comparison rule).</summary>
        public static string Collapse(string s)
        {
            return System.Text.RegularExpressions.Regex.Replace((s ?? string.Empty).Trim(), @"\s+", " ");
        }

        public static bool IsToggledOn(AutomationElement e)
        {
            object p;
            if (e.TryGetCurrentPattern(TogglePattern.Pattern, out p))
                return ((TogglePattern)p).Current.ToggleState == ToggleState.On;
            if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p))
                return ((SelectionItemPattern)p).Current.IsSelected;
            throw new DriverFailure("Element '" + SafeName(e) + "' has no toggle or selection state.");
        }

        public static Rectangle Bounds(AutomationElement e)
        {
            System.Windows.Rect r = e.Current.BoundingRectangle;
            return new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
        }

        public static Point Center(AutomationElement e)
        {
            Rectangle r = Bounds(e);
            return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        }

        // ------------------------------------------------------------------ acting (mouse driven)

        private void EnsureVisible(AutomationElement e, string what)
        {
            if (!IsOffscreen(e)) return;
            object p;
            if (e.TryGetCurrentPattern(ScrollItemPattern.Pattern, out p))
            {
                ((ScrollItemPattern)p).ScrollIntoView();
                Thread.Sleep((int)_pacing.ScrollSettleMs);
                if (!IsOffscreen(e)) return;
            }
            throw new DriverFailure("'" + what + "' is off screen and cannot be scrolled into view.");
        }

        public void Click(AutomationElement e, string what)
        {
            EnsureVisible(e, what);
            Rectangle r = Bounds(e);
            if (r.Width <= 0 || r.Height <= 0) throw new DriverFailure("'" + what + "' has an empty bounding rectangle.");
            _input.Click(new Point(r.X + r.Width / 2, r.Y + r.Height / 2), what);
        }

        /// <summary>
        /// Scrolls a container with the mouse wheel until the element lies completely inside it
        /// (below <paramref name="topInset"/> pixels of header), so a click cannot land outside the visible part.
        /// </summary>
        public void ScrollWithin(AutomationElement el, AutomationElement container, int topInset, string what)
        {
            for (int i = 0; i < 12; i++)
            {
                Rectangle c = Bounds(container);
                Rectangle r = Bounds(el);
                bool below = r.Bottom > c.Bottom - 2;
                bool above = r.Top < c.Top + topInset - 2;
                if (!below && !above && !IsOffscreen(el)) return;
                int notches = below ? -1 : 1;
                _log.Action("scroll " + (below ? "down" : "up") + " to reach " + what);
                _input.Wheel(new Point(c.X + c.Width / 3, c.Y + topInset + (c.Height - topInset) / 2), notches, "scroll area of " + what);
                Thread.Sleep((int)_pacing.ScrollSettleMs);
            }
            throw new DriverFailure("Could not scroll '" + what + "' into view.");
        }

        public void ClickAt(AutomationElement e, double fx, double fy, string what)
        {
            EnsureVisible(e, what);
            Rectangle r = Bounds(e);
            _input.Click(new Point(r.X + (int)(r.Width * fx), r.Y + (int)(r.Height * fy)), what);
        }

        public void DoubleClick(AutomationElement e, string what)
        {
            EnsureVisible(e, what);
            _input.DoubleClick(Center(e), what);
        }

        public void RightClick(AutomationElement e, string what)
        {
            EnsureVisible(e, what);
            _input.RightClick(Center(e), what);
        }

        public void ClickId(AutomationElement root, string id)
        {
            AutomationElement e = FindId(root, id, DefaultTimeout);
            Click(e, id);
        }

        public void ClickButton(AutomationElement root, string text, bool endsWith = false)
        {
            AutomationElement e = FindButton(root, text, endsWith, DefaultTimeout);
            Click(e, "button '" + text + "'");
        }

        /// <summary>Focuses a text-like control with a click, selects its content and types the new text.</summary>
        public void SetText(AutomationElement root, string id, string text, bool commitWithTab = false)
        {
            AutomationElement e = FindId(root, id, DefaultTimeout);
            Click(e, id);
            _input.SelectLine(); // not Ctrl+A: a WinForms TextBox ignores it and the new text would be appended
            if (text.Length == 0) _input.PressChord("Delete");
            else _input.TypeText(text, id);
            if (commitWithTab) _input.PressChord("Tab");
        }

        /// <summary>Sets a check box to the wanted state (clicks only when it differs).</summary>
        public void SetChecked(AutomationElement root, string id, bool wanted)
        {
            AutomationElement e = FindId(root, id, DefaultTimeout);
            if (IsToggledOn(e) == wanted) return;
            Click(e, id);
            WaitUntil(() => IsToggledOn(e) == wanted, _pacing.ShortWaitSeconds, "'" + id + "' to become " + (wanted ? "checked" : "unchecked"));
            _input.Gate.Mark(); // the live total changes
        }

        /// <summary>Selects a radio button (clicks only when it is not selected yet).</summary>
        public void SelectRadio(AutomationElement root, string id)
        {
            AutomationElement e = FindId(root, id, DefaultTimeout);
            if (IsToggledOn(e)) return;
            Click(e, id);
            WaitUntil(() => IsToggledOn(e), _pacing.ShortWaitSeconds, "'" + id + "' to become selected");
            _input.Gate.Mark();
        }

        /// <summary>Drop-down list: open it with the mouse and click the item by name.</summary>
        public void SelectCombo(AutomationElement root, string id, string item)
        {
            AutomationElement combo = FindId(root, id, DefaultTimeout);
            if (string.Equals(TextOf(combo), item, StringComparison.Ordinal)) return;
            Click(combo, id);
            AutomationElement li = null;
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 3 && li == null)
            {
                // The drop-down list is its own top-level window (class ComboLBox) owned by the form.
                AutomationElement popup = TopWindows().FirstOrDefault(w => w.Current.ClassName == "ComboLBox");
                AutomationElement cand = popup == null ? null : TryFindName(popup, item, ControlType.ListItem);
                if (cand != null && !IsOffscreen(cand)) li = cand;
                else Thread.Sleep(_pacing.PollMs);
            }

            if (li != null)
            {
                Click(li, "'" + item + "' in " + id);
            }
            else
            {
                // The item is below the visible part of the drop-down: incremental search by typing, then Enter.
                if (DiagDir != null)
                {
                    var sbd = new StringBuilder();
                    sbd.AppendLine("combo raw:");
                    sbd.Append(DumpTree(combo, 8, 300, true));
                    sbd.AppendLine("windows of the app:");
                    foreach (AutomationElement w in TopWindows()) sbd.AppendLine("  '" + SafeName(w) + "' " + w.Current.ControlType.ProgrammaticName + " " + w.Current.ClassName);
                    AutomationElement popup = AutomationElement.RootElement.FindFirst(TreeScope.Children,
                        new PropertyCondition(AutomationElement.ClassNameProperty, "ComboLBox"));
                    sbd.AppendLine("ComboLBox on desktop: " + (popup != null));
                    if (popup != null) sbd.Append(DumpTree(popup, 4, 100, true));
                    System.IO.File.WriteAllText(System.IO.Path.Combine(DiagDir, "dump-combo.txt"), sbd.ToString());
                }
                _log.Action("item '" + item + "' not visible in " + id + "; selecting by typing");
                _input.TypeText(item, id);
                _input.PressChord("Enter");
            }
            WaitUntil(() => string.Equals(TextOf(combo), item, StringComparison.Ordinal), _pacing.ShortWaitSeconds, id + " to show '" + item + "'");
        }

        /// <summary>
        /// Waits for a message box (any top-level window with the exact title) and clicks one of its buttons;
        /// <paramref name="beforeClick"/> runs once the box is up, just before the click.
        /// </summary>
        public void DismissMessageBox(string title, string buttonText, double timeoutSeconds = -1, Action beforeClick = null)
        {
            using (Expect(title))
            {
                AutomationElement w = Window(title, timeoutSeconds < 0 ? DefaultTimeout : timeoutSeconds);
                Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
                if (beforeClick != null) beforeClick();
                AutomationElement b = FindButton(w, buttonText, false, _pacing.DialogWaitSeconds);
                Click(b, "'" + buttonText + "' of '" + title + "'");
            }
            if (!WindowGone(title, _pacing.DialogWaitSeconds)) throw new DriverFailure("Message box '" + title + "' did not close after clicking '" + buttonText + "'.");
            _input.Gate.Mark();
        }

        // ------------------------------------------------------------------ dumping

        public static string DumpTree(AutomationElement root, int maxDepth, int maxLines, bool raw = false)
        {
            var sb = new StringBuilder();
            int lines = 0;
            Walk(root, 0, maxDepth, maxLines, sb, ref lines, raw ? TreeWalker.RawViewWalker : TreeWalker.ControlViewWalker);
            if (lines >= maxLines) sb.AppendLine("... (truncated)");
            return sb.ToString();
        }

        private static void Walk(AutomationElement e, int depth, int maxDepth, int maxLines, StringBuilder sb, ref int lines, TreeWalker walker)
        {
            if (lines >= maxLines) return;
            string line;
            try
            {
                AutomationElement.AutomationElementInformation c = e.Current;
                string type = c.ControlType.ProgrammaticName.Replace("ControlType.", string.Empty);
                System.Windows.Rect r = c.BoundingRectangle;
                string rect = (double.IsInfinity(r.X) || r.IsEmpty) ? "-" : string.Format("{0},{1} {2}x{3}", (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                line = new string(' ', depth * 2) + type + " name='" + c.Name + "' id='" + c.AutomationId + "' " + rect + (c.IsOffscreen ? " OFFSCREEN" : string.Empty) + (c.IsEnabled ? string.Empty : " DISABLED");
            }
            catch (Exception ex)
            {
                line = new string(' ', depth * 2) + "(unavailable: " + ex.Message + ")";
            }
            sb.AppendLine(line);
            lines++;
            if (depth >= maxDepth) return;

            try
            {
                AutomationElement child = walker.GetFirstChild(e);
                while (child != null)
                {
                    Walk(child, depth + 1, maxDepth, maxLines, sb, ref lines, walker);
                    if (lines >= maxLines) return;
                    child = walker.GetNextSibling(child);
                }
            }
            catch (Exception) { /* element vanished mid-walk */ }
        }
    }
}
