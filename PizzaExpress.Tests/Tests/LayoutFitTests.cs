using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using WindowsFormsApplication3;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    /// <summary>
    /// v2.82 screen fit: the main window must be usable at real shop screen sizes.
    /// The form is hosted as a borderless child window so that the requested client size is
    /// exact on any screen (Windows clamps top-level windows to the desktop).
    /// Each data row is one tab at one client size; failure messages name the controls.
    /// </summary>
    [DoNotParallelize]
    [TestClass]
    public class LayoutFitTests
    {
        private static readonly Size[] TargetSizes =
        {
            new Size(1536, 881),
            new Size(1536, 785),
            new Size(1280, 641),
            new Size(1366, 689),
            new Size(1024, 689),
        };

        // The client size of Form1 as designed; the host starts at this size so that any
        // anchoring done during Load behaves as it does in the real application.
        private static readonly Size DesignClientSize = new Size(768, 694);

        // Index 0 = tab 1.
        private static readonly string[][] ActionButtons =
        {
            new[] { "btnExit", "btnAddPizzaToCart", "btnConfirmOrder" },
            new[] { "btnOrderAgain", "btnClearOrder", "btnCheckOut" },
            new[] { "btnGoBack", "btnPay", "btnSubmitOrder" },
        };

        // Code-built buttons have no Name, so they are found by their text.
        private static readonly string[] OwnerToolbarTexts =
        {
            "Order History",
            "Sales Report",
            "End of Day",
            "⚙ Settings",
            "About",
        };

        private const int GwlStyle  = -16;
        private const int WsHScroll = 0x00100000;
        private const int WsVScroll = 0x00200000;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int index);

        // ── Data sources ──────────────────────────────────────────────────────

        public static IEnumerable<object[]> TabsAndSizes
        {
            get
            {
                for (int tab = 1; tab <= 3; tab++)
                    foreach (Size size in TargetSizes)
                        yield return new object[] { tab, size.Width, size.Height };
            }
        }

        public static IEnumerable<object[]> Tab1NoScrollSizes
        {
            get
            {
                foreach (Size size in TargetSizes.Where(s => s.Width >= 1280 && s.Height >= 641))
                    yield return new object[] { 1, size.Width, size.Height };
            }
        }

        public static string CaseName(MethodInfo method, object[] data)
        {
            return $"{method.Name} (tab{data[0]} {data[1]}x{data[2]})";
        }

        // ── Criterion: action buttons ─────────────────────────────────────────

        [DataTestMethod]
        [DynamicData(nameof(TabsAndSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void ActionButtons_AreFullyVisibleAboveStatusStrip(int tab, int width, int height)
        {
            WithForm(new Size(width, height), tab, form =>
            {
                var problems = new List<string>();
                Rectangle strip = CheckStatusStripPinned(form, problems);

                foreach (string name in ActionButtons[tab - 1])
                {
                    var button = WinFormsTestHelper.FindByName<Button>(form, name);
                    CheckFullyVisibleAbove(form, button, strip, problems);
                }

                Report(tab, width, height, problems);
            });
        }

        // ── Criterion: owner toolbar ──────────────────────────────────────────

        [DataTestMethod]
        [DynamicData(nameof(TabsAndSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void OwnerToolbar_IsFullyVisibleOnEveryTab(int tab, int width, int height)
        {
            WithForm(new Size(width, height), tab, form =>
            {
                var problems = new List<string>();
                Rectangle strip = CheckStatusStripPinned(form, problems);

                foreach (Button button in FindOwnerButtons(form))
                    CheckFullyVisibleAbove(form, button, strip, problems);

                Report(tab, width, height, problems);
            });
        }

        // ── Criterion: no overlapping interactive controls ────────────────────

        [DataTestMethod]
        [DynamicData(nameof(TabsAndSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void InteractiveControls_DoNotOverlap(int tab, int width, int height)
        {
            WithForm(new Size(width, height), tab, form =>
            {
                var controls = VisibleControls(form).Where(IsInteractive).ToList();
                Assert.IsTrue(controls.Count > 0, "No visible interactive controls were found.");

                var problems = new List<string>();
                for (int i = 0; i < controls.Count; i++)
                {
                    for (int j = i + 1; j < controls.Count; j++)
                    {
                        Control a = controls[i];
                        Control b = controls[j];

                        // Siblings are compared by their bounds, even if scrolled out of view.
                        // Others are compared by what is actually on screen, so that content
                        // scrolled behind a pinned bar is not reported.
                        bool siblings = a.Parent == b.Parent;
                        Rectangle ra = siblings ? a.Bounds : VisibleRect(form, a);
                        Rectangle rb = siblings ? b.Bounds : VisibleRect(form, b);

                        if (HasArea(ra) && HasArea(rb) && ra.IntersectsWith(rb))
                            problems.Add($"{Describe(a)} {ra} overlaps {Describe(b)} {rb}" +
                                         (siblings ? $" (inside {Describe(a.Parent)})" : " (form coordinates)"));
                    }
                }

                Report(tab, width, height, problems);
            });
        }

        // ── Criterion: nothing clipped by a parent that cannot scroll to it ───

        [DataTestMethod]
        [DynamicData(nameof(TabsAndSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void Controls_AreNotClippedByNonScrollingParent(int tab, int width, int height)
        {
            WithForm(new Size(width, height), tab, form =>
            {
                var problems = new List<string>();
                foreach (Control control in VisibleControls(form))
                {
                    Control parent = control.Parent;
                    bool scrolls = parent is ScrollableControl scrollable && scrollable.AutoScroll;
                    Rectangle area = scrolls ? parent.DisplayRectangle : parent.ClientRectangle;

                    if (!area.Contains(control.Bounds))
                        problems.Add($"{Describe(control)} {control.Bounds} is clipped by " +
                                     $"{Describe(parent)} {area}");
                }

                Report(tab, width, height, problems);
            });
        }

        // ── Criterion: no horizontal scrollbar at 1024 wide and above ─────────

        [DataTestMethod]
        [DynamicData(nameof(TabsAndSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void NoHorizontalScrollbar(int tab, int width, int height)
        {
            WithForm(new Size(width, height), tab, form =>
            {
                var problems = new[] { (Control)form }
                    .Concat(VisibleControls(form))
                    .Where(c => HasScrollbar(c, WsHScroll))
                    .Select(c => $"{Describe(c)} {c.Bounds} shows a horizontal scrollbar")
                    .ToList();

                Report(tab, width, height, problems);
            });
        }

        // ── Criterion: Place Your Order needs no scrolling at >= 1280x641 ─────

        [DataTestMethod]
        [DynamicData(nameof(Tab1NoScrollSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void Tab1Content_NeedsNoScrolling(int tab, int width, int height)
        {
            WithForm(new Size(width, height), tab, form =>
            {
                var problems = new List<string>();
                Rectangle strip = CheckStatusStripPinned(form, problems);

                foreach (Control c in new[] { (Control)form }.Concat(VisibleControls(form)))
                {
                    if (HasScrollbar(c, WsVScroll))
                        problems.Add($"{Describe(c)} {c.Bounds} shows a vertical scrollbar");
                }

                var page = WinFormsTestHelper.FindByName<TabPage>(form, "tabPage1");
                foreach (Control c in new[] { (Control)page }.Concat(VisibleControls(page)))
                {
                    Rectangle full  = RectInForm(form, c);
                    Rectangle shown = VisibleRect(form, c);
                    if (shown != full)
                        problems.Add($"{Describe(c)} {full} is only visible as {shown}");
                    else if (full.Bottom > strip.Top)
                        problems.Add($"{Describe(c)} {full} reaches below the status strip top {strip.Top}");
                }

                Report(tab, width, height, problems);
            });
        }

        // ── Criterion: at 1024x689 content may scroll, the action bar stays ───

        [TestMethod]
        public void Tab1_At1024x689_ActionBarStaysPinnedWhenContentScrolls()
        {
            WithForm(new Size(1024, 689), 1, form =>
            {
                var problems = new List<string>();
                Rectangle strip = CheckStatusStripPinned(form, problems);

                var buttons = ActionButtons[0]
                    .Select(n => WinFormsTestHelper.FindByName<Button>(form, n))
                    .ToList();
                var before = buttons.Select(b => RectInForm(form, b)).ToList();

                foreach (Button button in buttons)
                {
                    for (Control p = button.Parent; p != null; p = p == form ? null : p.Parent)
                    {
                        if (p is ScrollableControl s && s.AutoScroll)
                            problems.Add($"{Describe(button)} sits inside scrolling container {Describe(p)}");
                    }
                }

                // Scroll every scrolling container to its bottom.
                foreach (ScrollableControl s in ScrollContainers(form))
                    s.AutoScrollPosition = new Point(0, 100000);
                WinFormsTestHelper.PumpEvents();

                for (int i = 0; i < buttons.Count; i++)
                {
                    Rectangle after = RectInForm(form, buttons[i]);
                    if (after != before[i])
                        problems.Add($"{Describe(buttons[i])} moved from {before[i]} to {after} when scrolled");
                    CheckFullyVisibleAbove(form, buttons[i], strip, problems);
                }

                Report(1, 1024, 689, problems);
            });
        }

        // ── Criterion: minimum window size ────────────────────────────────────

        [TestMethod]
        public void MinimumSize_IsAtMost1000x640()
        {
            WithHostedForm(form =>
            {
                Size min = form.MinimumSize;
                Assert.IsTrue(min.Width <= 1000 && min.Height <= 640,
                    $"Form1.MinimumSize is {min.Width}x{min.Height}; it must be at most 1000x640.");
            });
        }

        // ── Screenshots for manual review (opt-in) ────────────────────────────

        [TestMethod]
        public void Screenshots_AreWrittenWhenDirectoryIsSet()
        {
            string directory = Environment.GetEnvironmentVariable("PE_SCREENSHOT_DIR");
            if (string.IsNullOrWhiteSpace(directory))
                return;

            Directory.CreateDirectory(directory);
            SaveScreenshot(directory, 1, new Size(1280, 641));
            SaveScreenshot(directory, 1, new Size(1536, 881));
            SaveScreenshot(directory, 3, new Size(1280, 641));
        }

        private static void SaveScreenshot(string directory, int tab, Size size)
        {
            string path = Path.Combine(directory, $"tab{tab}-{size.Width}x{size.Height}.png");

            WithForm(size, tab, form =>
            {
                using (var bitmap = new Bitmap(size.Width, size.Height))
                {
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, size));
                    bitmap.Save(path, ImageFormat.Png);
                }
            });

            Assert.IsTrue(new FileInfo(path).Length > 0, "Screenshot was not written: " + path);
        }

        // ── Hosting ───────────────────────────────────────────────────────────

        /// <summary>Shows a fresh Form1 as a borderless child of a host window.</summary>
        private static void WithHostedForm(Action<Form1> action)
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var host = new Form
                {
                    ClientSize    = DesignClientSize,
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    Location      = Point.Empty,
                })
                using (var form = new Form1(Substitute.For<IOrderRepository>(), new CartService(), null,
                                            showReceiptDialogs: false))
                {
                    form.TopLevel        = false;
                    form.FormBorderStyle = FormBorderStyle.None;
                    host.Controls.Add(form);
                    host.Show();
                    form.Show();
                    WinFormsTestHelper.PumpEvents();

                    action(form);
                }
            });
        }

        /// <summary>Hosts Form1 at an exact client size with the given tab (1-3) selected.</summary>
        private static void WithForm(Size client, int tab, Action<Form1> action)
        {
            WithHostedForm(form =>
            {
                form.WindowState = FormWindowState.Normal;
                form.MinimumSize = Size.Empty;   // asserted separately; must not distort the sizes here
                form.Location    = Point.Empty;
                form.Size        = client;

                WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1").SelectedIndex = tab - 1;
                form.PerformLayout();
                WinFormsTestHelper.PumpEvents();

                // Focus changes can auto-scroll; every criterion is measured unscrolled.
                foreach (ScrollableControl s in ScrollContainers(form))
                    s.AutoScrollPosition = Point.Empty;
                WinFormsTestHelper.PumpEvents();

                // A borderless window's size is its client size, less any scrollbars.
                var actual = new Size(
                    form.ClientSize.Width  + (HasScrollbar(form, WsVScroll) ? SystemInformation.VerticalScrollBarWidth : 0),
                    form.ClientSize.Height + (HasScrollbar(form, WsHScroll) ? SystemInformation.HorizontalScrollBarHeight : 0));
                Assert.AreEqual(client, actual, "The form did not take the requested client size.");

                action(form);
            });
        }

        // ── Geometry helpers ──────────────────────────────────────────────────

        /// <summary>Visible descendants. The internal parts of composite controls are skipped.</summary>
        private static IEnumerable<Control> VisibleControls(Control root)
        {
            foreach (Control child in root.Controls)
            {
                if (!child.Visible)
                    continue;

                yield return child;

                if (child is UpDownBase || child is ComboBox || child is ListView ||
                    child is DataGridView || child is ToolStrip)
                    continue;

                foreach (Control descendant in VisibleControls(child))
                    yield return descendant;
            }
        }

        private static IEnumerable<ScrollableControl> ScrollContainers(Form1 form)
        {
            return new[] { (Control)form }
                .Concat(VisibleControls(form))
                .OfType<ScrollableControl>()
                .Where(s => s.AutoScroll)
                .ToList();
        }

        private static bool IsInteractive(Control c)
        {
            return c is ButtonBase || c is TextBoxBase || c is ComboBox || c is UpDownBase ||
                   c is ListView || c is ListBox || c is DataGridView || c is DateTimePicker ||
                   c is LinkLabel || c is TrackBar;
        }

        private static bool HasScrollbar(Control c, int style)
        {
            return (GetWindowLong(c.Handle, GwlStyle) & style) != 0;
        }

        private static bool HasArea(Rectangle r)
        {
            return r.Width > 0 && r.Height > 0;
        }

        /// <summary>The control's whole rectangle in the form's client coordinates.</summary>
        private static Rectangle RectInForm(Form1 form, Control c)
        {
            if (c == form)
                return form.ClientRectangle;

            return form.RectangleToClient(c.Parent.RectangleToScreen(c.Bounds));
        }

        /// <summary>The part of the control not cut off by any of its ancestors.</summary>
        private static Rectangle VisibleRect(Form1 form, Control c)
        {
            Rectangle rect = RectInForm(form, c);
            for (Control p = c.Parent; p != null && p != form; p = p.Parent)
                rect = Rectangle.Intersect(rect, form.RectangleToClient(p.RectangleToScreen(p.ClientRectangle)));

            return Rectangle.Intersect(rect, form.ClientRectangle);
        }

        /// <summary>The deepest visible control at a point given in form client coordinates.</summary>
        private static Control TopmostAt(Form1 form, Point point)
        {
            Control current = form;
            while (true)
            {
                Point local = current.PointToClient(form.PointToScreen(point));
                Control child = current.GetChildAtPoint(local, GetChildAtPointSkip.Invisible);
                if (child == null)
                    return current;
                current = child;
            }
        }

        // ── Assertions ────────────────────────────────────────────────────────

        /// <summary>The status strip must be wholly on screen at the bottom of the window.</summary>
        private static Rectangle CheckStatusStripPinned(Form1 form, List<string> problems)
        {
            StatusStrip strip = WinFormsTestHelper.EnumerateControls<StatusStrip>(form).Single();
            Rectangle full  = RectInForm(form, strip);
            Rectangle shown = VisibleRect(form, strip);

            if (shown != full || full.Bottom != form.ClientRectangle.Bottom)
                problems.Add($"StatusStrip {full} is not pinned to the bottom of the client area " +
                             $"{form.ClientRectangle} (visible part {shown})");

            return full;
        }

        private static void CheckFullyVisibleAbove(Form1 form, Control c, Rectangle strip, List<string> problems)
        {
            if (!c.Visible)
            {
                problems.Add($"{Describe(c)} is not visible on this tab (it lives in {Describe(c.Parent)})");
                return;
            }

            Rectangle full  = RectInForm(form, c);
            Rectangle shown = VisibleRect(form, c);

            if (shown != full)
            {
                problems.Add($"{Describe(c)} {full} is cut off: visible part {shown}, " +
                             $"window client {form.ClientRectangle}");
            }
            else if (full.Bottom > strip.Top)
            {
                problems.Add($"{Describe(c)} {full} is not above the status strip {strip}");
            }
            else
            {
                var probes = new[]
                {
                    new Point(full.Left + full.Width / 2, full.Top + full.Height / 2),
                    new Point(full.Left + 2,  full.Top + 2),
                    new Point(full.Right - 3, full.Top + 2),
                    new Point(full.Left + 2,  full.Bottom - 3),
                    new Point(full.Right - 3, full.Bottom - 3),
                };

                Control cover = probes.Select(p => TopmostAt(form, p)).FirstOrDefault(top => top != c);
                if (cover != null)
                    problems.Add($"{Describe(c)} {full} is covered by {Describe(cover)} {RectInForm(form, cover)}");
            }
        }

        private static List<Button> FindOwnerButtons(Form1 form)
        {
            var buttons = WinFormsTestHelper.EnumerateControls<Button>(form).ToList();
            var found = new List<Button>();

            foreach (string text in OwnerToolbarTexts)
            {
                var matches = buttons.Where(b => b.Text.Replace("&", string.Empty) == text).ToList();
                Assert.AreEqual(1, matches.Count, $"Expected one owner toolbar button with text '{text}'.");
                found.Add(matches[0]);
            }

            return found;
        }

        private static string Describe(Control c)
        {
            if (!string.IsNullOrEmpty(c.Name))
                return c.Name;

            return string.IsNullOrEmpty(c.Text) ? c.GetType().Name : $"{c.GetType().Name} '{c.Text}'";
        }

        private static void Report(int tab, int width, int height, ICollection<string> problems)
        {
            if (problems.Count == 0)
                return;

            Assert.Fail($"tab{tab} at {width}x{height}: {problems.Count} problem(s)" + Environment.NewLine +
                        string.Join(Environment.NewLine, problems));
        }
    }
}
