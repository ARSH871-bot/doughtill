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

        // What each tab must still show: the containing control, the smallest usable size, and
        // the Names. Guards against content that is hidden, left out of a new layout or collapsed.
        private static readonly (string Within, int MinWidth, int MinHeight, string[] Names)[][] RequiredContent =
        {
            new[]
            {
                ("tabPage1", 300, 60,  new[] { "grpPizzaSize" }),
                ("tabPage1", 300, 40,  new[] { "grpCrust" }),
                ("tabPage1", 300, 180, new[] { "grpToppings" }),
                ("tabPage1", 200, 180, new[] { "grpDrinks", "grpSides" }),
                ("grpPizzaSize", 40, 16, new[] { "rbSizeSmall", "rbSizeMedium", "rbSizeLarge",
                                                 "rbSizeExtraLarge", "nudPizzaQty" }),
                ("grpCrust", 40, 16, new[] { "rbCrustNormal", "rbCrustCheesy", "rbCrustSausage" }),
                ("grpToppings", 40, 16, new[] { "cbPepperoni", "cbExtraCheese", "cbMushroom", "cbHam",
                    "cbBacon", "cbGroundBeef", "cbJalapeno", "cbPineapple", "cbDriedShrimps",
                    "cbAnchovies", "cbSunDriedTomatoes", "cbSpinach", "cbRoastedGarlic",
                    "cbShreddedChicken" }),
                ("grpDrinks", 40, 16, new[] { "cbCoke", "cbDietCoke", "cbIcedTea", "cbGingerAle",
                    "cbSprite", "cbRootBeer", "cbWater", "txtQtyCoke", "txtQtyDietCoke",
                    "txtQtyIcedTea", "txtQtyGingerAle", "txtQtySprite", "txtQtyRootBeer",
                    "txtQtyWater" }),
                ("grpSides", 40, 16, new[] { "cbChickenWings", "cbPoutine", "cbOnionRings",
                    "cbCheesyGarlicBread", "cbGarlicDip", "cbBBQDip", "cbSourCreamDip" }),
                ("tabPage1", 1, 1, new[] { "label1", "label20", "label22" }),
            },
            new[]
            {
                ("tabPage2", 400, 150, new[] { "lvOrder" }),
                ("tabPage2", 80, 18, new[] { "txtSubtotal", "txtTax", "txtTotalDue" }),
                ("tabPage2", 1, 1, new[] { "label2", "label3", "label4", "label5" }),
            },
            new[]
            {
                ("tabPage3", 400, 240, new[] { "grpCustomer" }),
                ("tabPage3", 400, 180, new[] { "grpPayment" }),
                ("grpCustomer", 80, 18, new[] { "txtFirstName", "txtLastName", "txtAddress", "cboRegion",
                    "txtCity", "txtPostalCode", "txtContactNo", "txtEmail" }),
                ("grpPayment", 80, 18, new[] { "cboPaymentMethod", "txtCardOrPromo", "txtAmountDue",
                    "txtAmountPaid", "txtChange", "txtPromoCode" }),
                ("grpPayment", 60, 22, new[] { "btnApplyPromo" }),
                ("grpCustomer", 1, 1, new[] { "label6", "label7", "label8", "label9", "label10",
                    "label11", "label12", "label13", "label19" }),
                ("grpPayment", 1, 1, new[] { "label14", "lblCardOrPromo", "label16", "label17", "label18" }),
            },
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

        // ── Criterion: header, tab control and status strip keep to themselves ─

        [DataTestMethod]
        [DynamicData(nameof(TabsAndSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void FormRegions_DoNotOverlapAndTabHeadersAreClickable(int tab, int width, int height)
        {
            WithForm(new Size(width, height), tab, form =>
            {
                var problems = new List<string>();
                CheckFormRegions(form, problems);
                Report(tab, width, height, problems);
            });
        }

        // ── Criterion: the content is still there and big enough to use ───────

        [DataTestMethod]
        [DynamicData(nameof(TabsAndSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void RequiredContent_IsPresentVisibleAndUsable(int tab, int width, int height)
        {
            WithForm(new Size(width, height), tab, form =>
            {
                var problems = new List<string>();
                CheckRequiredContent(form, tab, problems);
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

        // ── Criterion: the order list uses its width, even for a long order ───

        [DataTestMethod]
        [DataRow(1024, 689)]
        [DataRow(1536, 881)]
        public void Tab2_OrderColumnsUseTheListWidth(int width, int height)
        {
            WithForm(new Size(width, height), 2, form =>
            {
                var list = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                for (int i = 0; i < 60; i++)
                    list.Items.Add(new ListViewItem(new[] { "Item " + i, "1", "1.00" }));
                WinFormsTestHelper.PumpEvents();

                int columns = list.Columns.Cast<ColumnHeader>().Sum(c => c.Width);
                Assert.IsFalse(HasScrollbar(list, WsHScroll),
                    $"Columns {columns} wide give a horizontal scrollbar in a list {list.ClientSize.Width} wide.");
                Assert.IsTrue(columns >= list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth,
                    $"Columns use only {columns} of the list's {list.ClientSize.Width} pixels.");
            });
        }

        // ── Criterion: a long promo message is shown without scrolling ────────

        [TestMethod]
        public void Tab3_LongPromoMessageStaysVisibleAt1280x641()
        {
            WithForm(new Size(1280, 641), 3, form =>
            {
                var status = WinFormsTestHelper.FindByName<Label>(form, "lblPromoStatus");
                status.Text = "MANAGER50 needs the staff PIN before it can be applied. " +
                              "Ask the shift manager to enter it, then press Apply again.";
                form.PerformLayout();
                WinFormsTestHelper.PumpEvents();

                Assert.AreEqual(RectInForm(form, status), VisibleRect(form, status),
                    "The promo message is cut off.");
                Assert.IsTrue(status.Parent.ClientRectangle.Contains(status.Bounds),
                    $"{Describe(status)} {status.Bounds} is clipped by {Describe(status.Parent)}.");
                foreach (Control c in VisibleControls(form))
                    Assert.IsFalse(HasScrollbar(c, WsVScroll), $"{Describe(c)} shows a vertical scrollbar.");
            });
        }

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
                AssertTestHostIs96Dpi();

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

        private static void AssertTestHostIs96Dpi()
        {
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                if (screen.DpiX != 96f || screen.DpiY != 96f)
                    Assert.Fail($"LayoutFitTests need a 96 DPI test host, but this one runs at " +
                                $"{screen.DpiX}x{screen.DpiY} DPI. The sizes below are 96 DPI pixels, so no " +
                                "layout result would be meaningful. Use a DPI-unaware test host or 100% scaling.");
            }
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
                Control cover = Probes(full).Select(p => TopmostAt(form, p)).FirstOrDefault(top => top != c);
                if (cover != null)
                    problems.Add($"{Describe(c)} {full} is covered by {Describe(cover)} {RectInForm(form, cover)}");
            }
        }

        /// <summary>
        /// The form's direct children (header, tab control, status strip) must not overlap, so a
        /// wrong dock z-order is caught, and every tab header must be on screen and clickable.
        /// </summary>
        private static void CheckFormRegions(Form1 form, List<string> problems)
        {
            var regions = form.Controls.Cast<Control>().Where(c => c.Visible).ToList();
            for (int i = 0; i < regions.Count; i++)
            {
                for (int j = i + 1; j < regions.Count; j++)
                {
                    Control a = regions[i];
                    Control b = regions[j];
                    if (HasArea(a.Bounds) && HasArea(b.Bounds) && a.Bounds.IntersectsWith(b.Bounds))
                        problems.Add($"{Describe(a)} {a.Bounds} overlaps {Describe(b)} {b.Bounds} on the form");
                }
            }

            var tabs = WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1");
            for (int i = 0; i < tabs.TabCount; i++)
            {
                Rectangle full = form.RectangleToClient(tabs.RectangleToScreen(tabs.GetTabRect(i)));
                string header = $"Tab header '{tabs.TabPages[i].Text}' {full}";

                if (Rectangle.Intersect(full, VisibleRect(form, tabs)) != full)
                {
                    problems.Add($"{header} is cut off (tabControl1 shows {VisibleRect(form, tabs)})");
                    continue;
                }

                Control cover = Probes(full).Select(p => TopmostAt(form, p)).FirstOrDefault(top => top != tabs);
                if (cover != null)
                    problems.Add($"{header} is covered by {Describe(cover)} {RectInForm(form, cover)}");
            }
        }

        private static void CheckRequiredContent(Form1 form, int tab, List<string> problems)
        {
            foreach (var requirement in RequiredContent[tab - 1])
            {
                foreach (string name in requirement.Names)
                {
                    Control[] matches = form.Controls.Find(name, true);
                    if (matches.Length != 1)
                    {
                        problems.Add($"{name}: expected one control in the window, found {matches.Length}");
                        continue;
                    }

                    Control control = matches[0];
                    if (!HasAncestor(control, requirement.Within))
                        problems.Add($"{name} is no longer inside {requirement.Within}");
                    else if (!control.Visible)
                        problems.Add($"{name} is not visible");
                    else if (control.Width < requirement.MinWidth || control.Height < requirement.MinHeight)
                        problems.Add($"{name} is {control.Width}x{control.Height}; it needs at least " +
                                     $"{requirement.MinWidth}x{requirement.MinHeight}");
                    else
                        CheckCanBeSeen(form, control, requirement.MinWidth, requirement.MinHeight, problems);
                }
            }
        }

        /// <summary>After scrolling to it, at least the usable size of the control is on screen.</summary>
        private static void CheckCanBeSeen(Form1 form, Control control, int minWidth, int minHeight,
                                           List<string> problems)
        {
            var scrollers = ScrollContainers(form).ToList();
            foreach (ScrollableControl s in scrollers.Where(s => s.Contains(control)).Reverse())
                s.ScrollControlIntoView(control);

            Rectangle shown = VisibleRect(form, control);
            if (shown.Width < minWidth || shown.Height < minHeight)
                problems.Add($"{control.Name} {RectInForm(form, control)} cannot be seen at {minWidth}x{minHeight}, " +
                             $"even after scrolling: visible part {shown}");

            foreach (ScrollableControl s in scrollers)
                s.AutoScrollPosition = Point.Empty;
        }

        private static bool HasAncestor(Control control, string name)
        {
            for (Control p = control.Parent; p != null; p = p.Parent)
            {
                if (p.Name == name)
                    return true;
            }

            return false;
        }

        /// <summary>The centre and the four inset corners of a rectangle.</summary>
        private static Point[] Probes(Rectangle r)
        {
            return new[]
            {
                new Point(r.Left + r.Width / 2, r.Top + r.Height / 2),
                new Point(r.Left + 2,  r.Top + 2),
                new Point(r.Right - 3, r.Top + 2),
                new Point(r.Left + 2,  r.Bottom - 3),
                new Point(r.Right - 3, r.Bottom - 3),
            };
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
