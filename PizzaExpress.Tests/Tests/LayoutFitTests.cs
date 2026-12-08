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
    /// Each data row is one tab at one client size (in 96-DPI pixels) and one display scaling
    /// (100/125/150%, simulated on the 96-DPI host; see SimulateStartupScaling). All criteria for
    /// a row are checked on one form; failure messages name the criterion and the controls.
    /// </summary>
    [DoNotParallelize]
    [TestClass]
    public class LayoutFitTests
    {
        internal static readonly Size[] TargetSizes =
        {
            new Size(1536, 881),
            new Size(1536, 785),
            new Size(1280, 641),
            new Size(1366, 689),
            new Size(1024, 689),
        };

        // Windows display scaling: 100% plus the owner's 125% and a larger 150%.
        internal static readonly int[] ScalePercents = { 100, 125, 150 };

        // The client size of Form1 as designed; the host starts at this size so that any
        // anchoring done during Load behaves as it does in the real application.
        internal static readonly Size DesignClientSize = new Size(768, 694);

        // Index 0 = tab 1.
        internal static readonly string[][] ActionButtons =
        {
            new[] { "btnExit", "btnAddPizzaToCart", "btnConfirmOrder" },
            new[] { "btnOrderAgain", "btnClearOrder", "btnCheckOut" },
            new[] { "btnGoBack", "btnPay", "btnSubmitOrder" },
        };

        // Code-built buttons have no Name, so they are found by their text.
        internal static readonly string[] OwnerToolbarTexts =
        {
            "Order History",
            "Sales Report",
            "End of Day",
            "⚙ Settings",
            "About",
        };

        // What each tab must still show: the containing control, the smallest usable size, and
        // the Names. Guards against content that is hidden, left out of a new layout or collapsed.
        internal static readonly (string Within, int MinWidth, int MinHeight, string[] Names)[][] RequiredContent =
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
                foreach (int percent in ScalePercents)
                    for (int tab = 1; tab <= 3; tab++)
                        foreach (Size size in TargetSizes)
                            yield return new object[] { tab, size.Width, size.Height, percent };
            }
        }

        public static string CaseName(MethodInfo method, object[] data)
        {
            return $"{method.Name} (tab{data[0]} {data[1]}x{data[2]} at {data[3]}%)";
        }

        // ── All criteria for one tab, size and scaling ────────────────────────

        [DataTestMethod]
        [DynamicData(nameof(TabsAndSizes), DynamicDataDisplayName = nameof(CaseName))]
        public void Layout_MeetsAllCriteria(int tab, int width, int height, int percent)
        {
            WithForm(new Size(width, height), tab, percent, form =>
            {
                var failures = new List<string>();
                void Check(string criterion, Action<List<string>> run)
                {
                    var problems = new List<string>();
                    try
                    {
                        ResetScrolling(form);
                        run(problems);
                    }
                    catch (Exception ex)   // one broken criterion must not hide the others
                    {
                        problems.Add(ex.Message);
                    }

                    if (problems.Count > 0)
                        failures.Add($"[{criterion}] {problems.Count} problem(s)" + Environment.NewLine + "  " +
                                     string.Join(Environment.NewLine + "  ", problems));
                }

                // These only look at the form.
                Check("action buttons visible above the status strip", p => CheckActionButtons(form, tab, p));
                Check("owner toolbar visible", p => CheckOwnerToolbar(form, p));
                Check("interactive controls do not overlap", p => CheckNoOverlaps(form, p));
                Check("nothing clipped by a non-scrolling parent", p => CheckNotClipped(form, p));
                Check("form regions and tab headers", p => CheckFormRegions(form, p));
                Check("text fits its control", p => CheckAllTextFits(form, p));
                Check("no horizontal scrollbar", p => CheckNoHorizontalScrollbar(form, p));
                if (tab == 1 && width >= 1280 && height >= 641)
                    Check("tab 1 needs no scrolling", p => CheckNoScrollingNeeded(form, p));

                // These scroll or change the form, so they run last.
                Check("required content present and usable",
                      p => CheckRequiredContent(form, tab, percent / 100f, p));
                if (tab == 1 && width == 1024 && height == 689)
                    Check("action bar stays pinned when content scrolls", p => CheckActionBarStaysPinned(form, p));
                if (tab == 3 && width == 1280 && height == 641)
                    Check("long promo message stays visible", p => CheckLongPromoMessage(form, p));
                if (tab == 2 && height != 785 && (width == 1024 || width == 1536))
                    Check("order columns use the list width", p => CheckOrderColumns(form, p));

                Report(tab, width, height, percent, failures);
            });
        }

        internal static void CheckActionButtons(Form form, int tab, List<string> problems)
        {
            Rectangle strip = CheckStatusStripPinned(form, problems);

            foreach (string name in ActionButtons[tab - 1])
            {
                var button = WinFormsTestHelper.FindByName<Button>(form, name);
                CheckFullyVisibleAbove(form, button, strip, problems);
            }
        }

        internal static void CheckOwnerToolbar(Form form, List<string> problems)
        {
            Rectangle strip = CheckStatusStripPinned(form, problems);

            foreach (Button button in FindOwnerButtons(form))
                CheckFullyVisibleAbove(form, button, strip, problems);
        }

        internal static void CheckNoOverlaps(Form form, List<string> problems)
        {
            var controls = VisibleControls(form).Where(IsInteractive).ToList();
            Assert.IsTrue(controls.Count > 0, "No visible interactive controls were found.");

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
        }

        internal static void CheckNotClipped(Form form, List<string> problems)
        {
            foreach (Control control in VisibleControls(form))
            {
                Control parent = control.Parent;
                bool scrolls = parent is ScrollableControl scrollable && scrollable.AutoScroll;
                Rectangle area = scrolls ? parent.DisplayRectangle : parent.ClientRectangle;

                if (!area.Contains(control.Bounds))
                    problems.Add($"{Describe(control)} {control.Bounds} is clipped by " +
                                 $"{Describe(parent)} {area}");
            }
        }

        internal static void CheckAllTextFits(Form form, List<string> problems)
        {
            foreach (Control c in VisibleControls(form))
            {
                if ((c is Label || c is ButtonBase) && !string.IsNullOrEmpty(c.Text))
                    CheckTextFits(c, problems);
            }
        }

        internal static void CheckNoHorizontalScrollbar(Form form, List<string> problems)
        {
            problems.AddRange(new[] { (Control)form }
                .Concat(VisibleControls(form))
                .Where(c => HasScrollbar(c, WsHScroll))
                .Select(c => $"{Describe(c)} {c.Bounds} shows a horizontal scrollbar"));
        }

        /// <summary>Place Your Order needs no scrolling at 1280x641 and above.</summary>
        internal static void CheckNoScrollingNeeded(Form form, List<string> problems)
        {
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
        }

        /// <summary>At 1024x689 the content may scroll, but the action bar stays where it is.</summary>
        internal static void CheckActionBarStaysPinned(Form form, List<string> problems)
        {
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
        }

        /// <summary>The order list uses its width, even for a long order.</summary>
        internal static void CheckOrderColumns(Form form, List<string> problems)
        {
            var list = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
            for (int i = 0; i < 60; i++)
                list.Items.Add(new ListViewItem(new[] { "Item " + i, "1", "1.00" }));
            WinFormsTestHelper.PumpEvents();

            int columns = list.Columns.Cast<ColumnHeader>().Sum(c => c.Width);
            if (HasScrollbar(list, WsHScroll))
                problems.Add($"Columns {columns} wide give a horizontal scrollbar in a list " +
                             $"{list.ClientSize.Width} wide.");
            if (columns < list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth)
                problems.Add($"Columns use only {columns} of the list's {list.ClientSize.Width} pixels.");
        }

        /// <summary>A long promo message is shown without scrolling.</summary>
        internal static void CheckLongPromoMessage(Form form, List<string> problems)
        {
            var status = WinFormsTestHelper.FindByName<Label>(form, "lblPromoStatus");
            status.Text = "MANAGER50 needs the staff PIN before it can be applied. " +
                          "Ask the shift manager to enter it, then press Apply again.";
            form.PerformLayout();
            WinFormsTestHelper.PumpEvents();

            if (RectInForm(form, status) != VisibleRect(form, status))
                problems.Add($"The promo message is cut off: {RectInForm(form, status)}, " +
                             $"visible part {VisibleRect(form, status)}");
            if (!status.Parent.ClientRectangle.Contains(status.Bounds))
                problems.Add($"{Describe(status)} {status.Bounds} is clipped by {Describe(status.Parent)}.");
            foreach (Control c in VisibleControls(form))
            {
                if (HasScrollbar(c, WsVScroll))
                    problems.Add($"{Describe(c)} shows a vertical scrollbar.");
            }
        }

        // ── Criterion: minimum window size ────────────────────────────────────

        [TestMethod]
        public void MinimumSize_IsCappedToASmallWorkingArea_AndKeptWhereItFits()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var form = new Form1(showReceiptDialogs: false))
                {
                    Size normal = form.MinimumSize;

                    // 1366x768 at 125%: about 1093x574 logical pixels of working area.
                    form.CapMinimumSizeToWorkingArea(new Rectangle(0, 0, 1093, 574));
                    Assert.AreEqual(Math.Min(normal.Width, 1093), form.MinimumSize.Width);
                    Assert.AreEqual(Math.Min(normal.Height, 574), form.MinimumSize.Height);
                    Assert.IsTrue(form.MinimumSize.Height <= 574, "The minimum height must fit the working area.");

                    // A roomy screen leaves the minimum alone.
                    form.MinimumSize = normal;
                    form.CapMinimumSizeToWorkingArea(new Rectangle(0, 0, 4000, 3000));
                    Assert.AreEqual(normal, form.MinimumSize);
                }
            });
        }

        [DataTestMethod]
        [DataRow(100)]
        [DataRow(125)]
        [DataRow(150)]
        public void MinimumSize_IsAtMost1000x640(int percent)
        {
            WithHostedForm(percent, form =>
            {
                Size min = form.MinimumSize;
                Size max = Physical(new Size(1000, 640), percent);
                Assert.IsTrue(min.Width <= max.Width && min.Height <= max.Height,
                    $"Form1.MinimumSize at {percent}% is {min.Width}x{min.Height}; it must be at most " +
                    $"{max.Width}x{max.Height} (1000x640 at 100%).");
            });
        }

        // ── Criterion: sizes built in code follow the display scaling ─────────

        /// <summary>
        /// Code-built controls are not auto-scaled, so a pixel literal that misses ScaleToDpi stays
        /// at its 96-DPI value on a scaled display. Form1 is built at 100% and at 200% (a whole
        /// factor, so spacing must double exactly) and every pixel size is compared.
        /// </summary>
        [TestMethod]
        public void CodeBuiltSizes_FollowTheDisplayScaling()
        {
            var problems = new List<string>();
            for (int tab = 1; tab <= 3; tab++)
            {
                Dictionary<string, Metric> at100 = MeasureTab(tab, 100);
                Dictionary<string, Metric> at200 = MeasureTab(tab, 200);
                CollectionAssert.AreEquivalent(at100.Keys.ToList(), at200.Keys.ToList(),
                    "The two forms must have the same controls.");

                foreach (var pair in at100)
                {
                    Metric small = pair.Value;
                    int large = at200[pair.Key].Value;
                    bool scaled =
                        small.Value == 0 ||
                        (small.IsDefault && at200[pair.Key].IsDefault) ||   // WinForms defaults are not ours
                        (small.Exact ? large == 2 * small.Value : large >= 1.5 * small.Value);
                    if (!scaled)
                        problems.Add($"{pair.Key} is {small.Value} at 100% and {large} at 200%");
                }
            }

            Assert.AreEqual(0, problems.Count,
                "Sizes that do not follow the display scaling (missing ScaleToDpi?):" + Environment.NewLine +
                string.Join(Environment.NewLine, problems.Distinct()));
        }

        internal struct Metric
        {
            public int  Value;
            public bool Exact;       // spacing and size limits: nothing but the scale decides them
            public bool IsDefault;
        }

        /// <summary>
        /// Margin, padding, minimum and maximum size, width, height and list column widths of every
        /// visible control on the tab, keyed by control path and property.
        /// </summary>
        internal static Dictionary<string, Metric> MeasureTab(int tab, int percent)
        {
            var metrics = new Dictionary<string, Metric>();
            WithForm(new Size(1536, 881), tab, percent, form => Measure(form, "Form1", metrics));
            return metrics;
        }

        internal static void Measure(Control c, string path, Dictionary<string, Metric> metrics)
        {
            void Add(string property, int value, bool exact, bool isDefault = false)
            {
                metrics[path + " " + property] = new Metric { Value = value, Exact = exact, IsDefault = isDefault };
            }

            void AddSides(string property, Padding value, string defaultProperty)
            {
                var standard = (Padding)typeof(Control)
                    .GetProperty(defaultProperty, BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(c);
                bool isDefault = value == standard;
                Add(property + ".Left", value.Left, true, isDefault);
                Add(property + ".Top", value.Top, true, isDefault);
                Add(property + ".Right", value.Right, true, isDefault);
                Add(property + ".Bottom", value.Bottom, true, isDefault);
            }

            // The form's own size and margin come from the hosting, so they are not measured.
            if (!(c is Form))
            {
                AddSides("Margin", c.Margin, "DefaultMargin");
                Add("Width", c.Width, false);
                Add("Height", c.Height, false);
            }

            AddSides("Padding", c.Padding, "DefaultPadding");
            Add("MinimumSize.Width", c.MinimumSize.Width, true);
            Add("MinimumSize.Height", c.MinimumSize.Height, true);
            // The promo message's width limit comes from field positions, which follow the font.
            bool derived = c.Name == "lblPromoStatus";
            Add("MaximumSize.Width", c.MaximumSize.Width, !derived);
            Add("MaximumSize.Height", c.MaximumSize.Height, !derived);

            if (c is ListView list)
            {
                foreach (ColumnHeader column in list.Columns)
                    Add($"column '{column.Text}'.Width", column.Width, false);
            }

            if (c is UpDownBase || c is ComboBox || c is ListView || c is DataGridView || c is ToolStrip)
                return;

            for (int i = 0; i < c.Controls.Count; i++)
            {
                Control child = c.Controls[i];
                if (child.Visible)
                    Measure(child, $"{path} > {Describe(child)}#{i}", metrics);
            }
        }

        // ── Screenshots for manual review (opt-in) ────────────────────────────

        [TestMethod]
        public void Screenshots_AreWrittenWhenDirectoryIsSet()
        {
            string directory = Environment.GetEnvironmentVariable("PE_SCREENSHOT_DIR");
            if (string.IsNullOrWhiteSpace(directory))
                return;

            Directory.CreateDirectory(directory);
            SaveScreenshot(directory, 1, new Size(1280, 641), 100);
            SaveScreenshot(directory, 1, new Size(1536, 881), 100);
            SaveScreenshot(directory, 3, new Size(1280, 641), 100);
            SaveScreenshot(directory, 1, new Size(1280, 641), 125);
        }

        internal static void SaveScreenshot(string directory, int tab, Size size, int percent)
        {
            string suffix = percent == 100 ? string.Empty : $"-{percent}pct";
            string path = Path.Combine(directory, $"tab{tab}-{size.Width}x{size.Height}{suffix}.png");
            Size physical = Physical(size, percent);

            WithForm(size, tab, percent, form =>
            {
                using (var bitmap = new Bitmap(physical.Width, physical.Height))
                {
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, physical));
                    bitmap.Save(path, ImageFormat.Png);
                }
            });

            Assert.IsTrue(new FileInfo(path).Length > 0, "Screenshot was not written: " + path);
        }

        // ── Hosting ───────────────────────────────────────────────────────────

        /// <summary>
        /// Shows a fresh Form1, as built on a display scaled to <paramref name="percent"/>, as a
        /// borderless child of a host window.
        /// </summary>
        internal static void WithHostedForm(int percent, Action<Form1> action)
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                AssertTestHostIs96Dpi();

                float scale = percent / 100f;
                var scaledFonts = new List<Font>();
                Action<Form1> startupScaling = null;
                if (percent != 100)
                    startupScaling = f => SimulateStartupScaling(f, scale, scaledFonts);

                using (var host = new Form
                {
                    ClientSize    = DesignClientSize,
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    Location      = Point.Empty,
                })
                using (var form = new Form1(Substitute.For<IOrderRepository>(), new CartService(), null,
                                            showReceiptDialogs: false,
                                            beforeResponsiveLayout: startupScaling))
                {
                    form.TopLevel        = false;
                    form.FormBorderStyle = FormBorderStyle.None;
                    host.Controls.Add(form);
                    host.Show();
                    form.Show();
                    WinFormsTestHelper.PumpEvents();

                    if (percent != 100)
                    {
                        ScaleFonts(form, scale, scaledFonts);   // fonts set in code or on Load
                        form.PerformLayout();
                        WinFormsTestHelper.PumpEvents();
                    }

                    Assert.AreEqual(scale, form.LayoutScale, 0.0001f,
                        "Form1.LayoutScale must follow the simulated scaling exactly once.");
                    action(form);
                }
            });
        }

        internal static void AssertTestHostIs96Dpi()
        {
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                if (screen.DpiX != 96f || screen.DpiY != 96f)
                    Assert.Fail($"Layout tests need a 96 DPI test host, but this one runs at " +
                                $"{screen.DpiX}x{screen.DpiY} DPI. The sizes below are 96 DPI pixels, so no " +
                                "layout result would be meaningful. Use a DPI-unaware test host or 100% scaling.");
            }
        }

        /// <summary>
        /// Hosts Form1 with the given tab (1-3) selected, at an exact client size given in 96-DPI
        /// pixels, on a display scaled to <paramref name="percent"/>.
        /// </summary>
        internal static void WithForm(Size logicalClient, int tab, int percent, Action<Form1> action)
        {
            WithHostedForm(percent, form =>
            {
                form.WindowState = FormWindowState.Normal;

                Size client = Physical(logicalClient, percent);
                form.MinimumSize = Size.Empty;   // asserted separately; must not distort the sizes here
                form.Location    = Point.Empty;
                SetExactSize(form, client);

                WinFormsTestHelper.FindByName<TabControl>(form, "tabControl1").SelectedIndex = tab - 1;
                form.PerformLayout();
                WinFormsTestHelper.PumpEvents();

                // Focus changes can auto-scroll; every criterion is measured unscrolled.
                ResetScrolling(form);

                // A borderless window's size is its client size, less any scrollbars.
                var actual = new Size(
                    form.ClientSize.Width  + (HasScrollbar(form, WsVScroll) ? SystemInformation.VerticalScrollBarWidth : 0),
                    form.ClientSize.Height + (HasScrollbar(form, WsHScroll) ? SystemInformation.HorizontalScrollBarHeight : 0));
                Assert.AreEqual(client, actual, "The form did not take the requested client size.");

                action(form);
            });
        }

        /// <summary>
        /// Does to Form1, on this 96-DPI host, what a display scaled by <paramref name="scale"/>
        /// does in the real (System DPI aware) app. It runs where the startup auto-scaling runs:
        /// after the designer controls exist and before anything is built in code. So designer
        /// controls are resized by the factor, as AutoScaleMode.Dpi does, while sizes built in
        /// code afterwards must use Form1.LayoutScale themselves, as at real DPI. Fonts grow by
        /// the factor too, because a point size renders bigger at a higher DPI.
        /// </summary>
        internal static void SimulateStartupScaling(Form form, float scale, List<Font> scaledFonts)
        {
            // Control.Scale makes two ScaleControl passes on a control whose RequiredScaling is
            // partly set (by sizes set in code), and each pass scales its padding, margin and
            // minimum size, so those would grow twice. The startup auto-scaling of the real app
            // makes one pass, so every control is reset to get exactly one.
            foreach (Control c in new[] { (Control)form }.Concat(AllControls(form)))
                RequiredScaling.SetValue(c, BoundsSpecified.None);

            form.Scale(new SizeF(scale, scale));
            ScaleFonts(form, scale, scaledFonts);
        }

        /// <summary>
        /// Scales every font that is not in <paramref name="scaledFonts"/> yet, and adds the new
        /// ones to it, so that a second call only reaches fonts set since the first.
        /// </summary>
        internal static void ScaleFonts(Form form, float scale, List<Font> scaledFonts)
        {
            bool Done(Font font) => scaledFonts.Any(f => ReferenceEquals(f, font));
            Font Grow(Font font)
            {
                Font grown = Scaled(font, scale);
                scaledFonts.Add(grown);
                return grown;
            }

            // A font set on a control is inherited by its children, so only fonts set directly
            // are scaled. The form's own font reaches its direct children; tool strips do not
            // inherit fonts, so they and their items are done separately.
            List<Control> controls = AllControls(form).ToList();
            var ownFont = controls
                .Where(c => !(c is ToolStrip) && (HasOwnFont(c) || c.Parent == form) && !Done(c.Font))
                .ToList();
            var strips = controls.OfType<ToolStrip>()
                .Select(s => (Strip: s, Items: s.Items.Cast<ToolStripItem>()
                                               .Where(i => HasOwnFont(i) && !Done(i.Font)).ToList()))
                .ToList();

            foreach (Control c in ownFont)
                c.Font = Grow(c.Font);
            foreach (var (strip, items) in strips)
            {
                if (!Done(strip.Font))
                    strip.Font = Grow(strip.Font);
                foreach (ToolStripItem item in items)
                    item.Font = Grow(item.Font);
            }
        }

        internal static Font Scaled(Font font, float scale)
        {
            return new Font(font.FontFamily, font.SizeInPoints * scale, font.Style, GraphicsUnit.Point,
                            font.GdiCharSet, font.GdiVerticalFont);
        }

        internal static readonly PropertyInfo RequiredScaling =
            typeof(Control).GetProperty("RequiredScaling", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Control.RequiredScaling was not found.");

        internal static readonly MethodInfo ControlHasOwnFont =
            typeof(Control).GetMethod("ShouldSerializeFont", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static readonly MethodInfo ItemHasOwnFont =
            typeof(ToolStripItem).GetMethod("ShouldSerializeFont", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static bool HasOwnFont(Control c)
        {
            Assert.IsNotNull(ControlHasOwnFont, "Control.ShouldSerializeFont was not found.");
            return (bool)ControlHasOwnFont.Invoke(c, null);
        }

        internal static bool HasOwnFont(ToolStripItem item)
        {
            Assert.IsNotNull(ItemHasOwnFont, "ToolStripItem.ShouldSerializeFont was not found.");
            return (bool)ItemHasOwnFont.Invoke(item, null);
        }

        /// <summary>
        /// Sizes the hosted form exactly. A Form caps any size it is given at
        /// SystemInformation.MaxWindowTrackSize (about the screen size), even as a child window,
        /// so larger sizes are set on the window directly; WinForms then takes the new bounds.
        /// </summary>
        internal static void SetExactSize(Form form, Size size)
        {
            form.Size = size;
            if (form.Size != size)
                SetWindowPos(form.Handle, IntPtr.Zero, 0, 0, size.Width, size.Height, SwpNoMove | SwpNoZOrder | SwpNoActivate);
        }

        private const uint SwpNoMove     = 0x0002;
        private const uint SwpNoZOrder   = 0x0004;
        private const uint SwpNoActivate = 0x0010;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        /// <summary>A size in 96-DPI pixels converted to device pixels at the given scaling.</summary>
        internal static Size Physical(Size logical, int percent)
        {
            return new Size((int)Math.Round(logical.Width * percent / 100.0),
                            (int)Math.Round(logical.Height * percent / 100.0));
        }

        /// <summary>Every descendant, visible or not, including the parts of composite controls.</summary>
        internal static IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control child in root.Controls)
            {
                yield return child;
                foreach (Control descendant in AllControls(child))
                    yield return descendant;
            }
        }

        // ── Geometry helpers ──────────────────────────────────────────────────

        /// <summary>Visible descendants. The internal parts of composite controls are skipped.</summary>
        internal static IEnumerable<Control> VisibleControls(Control root)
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

        internal static IEnumerable<ScrollableControl> ScrollContainers(Form form)
        {
            return new[] { (Control)form }
                .Concat(VisibleControls(form))
                .OfType<ScrollableControl>()
                .Where(s => s.AutoScroll)
                .ToList();
        }

        internal static void ResetScrolling(Form form)
        {
            foreach (ScrollableControl s in ScrollContainers(form))
                s.AutoScrollPosition = Point.Empty;
            WinFormsTestHelper.PumpEvents();
        }

        internal static bool IsInteractive(Control c)
        {
            return c is ButtonBase || c is TextBoxBase || c is ComboBox || c is UpDownBase ||
                   c is ListView || c is ListBox || c is DataGridView || c is DateTimePicker ||
                   c is LinkLabel || c is TrackBar;
        }

        internal static bool HasScrollbar(Control c, int style)
        {
            return (GetWindowLong(c.Handle, GwlStyle) & style) != 0;
        }

        internal static bool HasArea(Rectangle r)
        {
            return r.Width > 0 && r.Height > 0;
        }

        /// <summary>The control's whole rectangle in the form's client coordinates.</summary>
        internal static Rectangle RectInForm(Form form, Control c)
        {
            if (c == form)
                return form.ClientRectangle;

            return form.RectangleToClient(c.Parent.RectangleToScreen(c.Bounds));
        }

        /// <summary>The part of the control not cut off by any of its ancestors.</summary>
        internal static Rectangle VisibleRect(Form form, Control c)
        {
            Rectangle rect = RectInForm(form, c);
            for (Control p = c.Parent; p != null && p != form; p = p.Parent)
                rect = Rectangle.Intersect(rect, form.RectangleToClient(p.RectangleToScreen(p.ClientRectangle)));

            return Rectangle.Intersect(rect, form.ClientRectangle);
        }

        /// <summary>The deepest visible control at a point given in form client coordinates.</summary>
        internal static Control TopmostAt(Form form, Point point)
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
        internal static Rectangle CheckStatusStripPinned(Form form, List<string> problems)
        {
            StatusStrip strip = WinFormsTestHelper.EnumerateControls<StatusStrip>(form).Single();
            Rectangle full  = RectInForm(form, strip);
            Rectangle shown = VisibleRect(form, strip);

            if (shown != full || full.Bottom != form.ClientRectangle.Bottom)
                problems.Add($"StatusStrip {full} is not pinned to the bottom of the client area " +
                             $"{form.ClientRectangle} (visible part {shown})");

            return full;
        }

        internal static void CheckFullyVisibleAbove(Form form, Control c, Rectangle strip, List<string> problems)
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
        internal static void CheckFormRegions(Form form, List<string> problems)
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

        /// <summary>The minimum sizes are 96-DPI pixels, so they grow with the scaling.</summary>
        internal static void CheckRequiredContent(Form form, int tab, float scale, List<string> problems)
        {
            foreach (var r in RequiredContent[tab - 1])
            {
                var requirement = (r.Within, MinWidth: (int)Math.Round(r.MinWidth * scale),
                                   MinHeight: (int)Math.Round(r.MinHeight * scale), r.Names);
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

        /// <summary>
        /// The control is at least as big as its text needs. Labels that wrap (fixed size, or a
        /// maximum width) must hold the wrapped text; other labels, buttons, check boxes and radio
        /// buttons must be at least their preferred size, which includes the glyph and padding.
        /// </summary>
        internal static void CheckTextFits(Control c, List<string> problems)
        {
            if (c is Label && (!c.AutoSize || c.MaximumSize.Width > 0))
            {
                Size room = new Size(c.ClientSize.Width - c.Padding.Horizontal, c.ClientSize.Height - c.Padding.Vertical);
                Size need = TextRenderer.MeasureText(c.Text, c.Font, new Size(room.Width, int.MaxValue),
                                                     TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                if (need.Width > room.Width || need.Height > room.Height)
                    problems.Add($"{Describe(c)} has room for {room} but its wrapped text needs {need} " +
                                 $"({c.Font.Name} {c.Font.SizeInPoints}pt)");
                return;
            }

            Size preferred = c.GetPreferredSize(Size.Empty);
            if (c.Width < preferred.Width || c.Height < preferred.Height)
                problems.Add($"{Describe(c)} is {c.Size} but its text needs {preferred} " +
                             $"({c.Font.Name} {c.Font.SizeInPoints}pt)");
        }

        /// <summary>After scrolling to it, at least the usable size of the control is on screen.</summary>
        internal static void CheckCanBeSeen(Form form, Control control, int minWidth, int minHeight,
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

        internal static bool HasAncestor(Control control, string name)
        {
            for (Control p = control.Parent; p != null; p = p.Parent)
            {
                if (p.Name == name)
                    return true;
            }

            return false;
        }

        /// <summary>The centre and the four inset corners of a rectangle.</summary>
        internal static Point[] Probes(Rectangle r)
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

        internal static List<Button> FindOwnerButtons(Form form)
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

        internal static string Describe(Control c)
        {
            if (!string.IsNullOrEmpty(c.Name))
                return c.Name;

            return string.IsNullOrEmpty(c.Text) ? c.GetType().Name : $"{c.GetType().Name} '{c.Text}'";
        }

        internal static void Report(int tab, int width, int height, int percent, ICollection<string> failures)
        {
            if (failures.Count == 0)
                return;

            Assert.Fail($"tab{tab} at {width}x{height}, {percent}% scaling: {failures.Count} criterion(s) failed" +
                        Environment.NewLine +
                        string.Join(Environment.NewLine, failures));
        }
    }
}
