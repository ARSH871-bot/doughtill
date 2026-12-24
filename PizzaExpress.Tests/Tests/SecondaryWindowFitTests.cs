using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    /// <summary>
    /// v2.82 screen fit, secondary windows: every window opens within a 1280x641 client screen (plus
    /// its title bar and borders) at 100%, 125% and 150% display scaling, with nothing clipped,
    /// overlapping or collapsed, and what is built in code follows the display scaling.
    /// Windows are hosted as child windows (the test host cannot be assumed to have a large
    /// screen); the screen is chosen through ScaledForm.WorkingAreaProvider. Scaling is simulated
    /// as in LayoutFitTests.
    /// </summary>
    [DoNotParallelize]
    [TestClass]
    public class SecondaryWindowFitTests
    {
        // A 1280x720 screen less a 40 pixel taskbar: a 1280x641 client plus a 39 pixel title bar.
        private static readonly Size WorkingArea = new Size(1280, 680);

        private static readonly string[] Windows =
        {
            "EndOfDayForm", "SalesReportForm", "SettingsForm", "OrderHistoryForm", "PinLoginForm",
            "EditPizzaDialog", "LineNotesDialog", "ReasonDialog", "ReceiptOptionsDialog", "KeyboardHelpDialog",
            "ResumeDraftDialog",
        };

        private static readonly int[] ScalePercents = { 100, 125, 150 };

        public static IEnumerable<object[]> WindowsAndScalings
        {
            get
            {
                foreach (string window in Windows)
                    foreach (int percent in ScalePercents)
                        yield return new object[] { window, percent };
            }
        }

        public static IEnumerable<object[]> AllWindows => Windows.Select(w => new object[] { w });

        public static string CaseName(System.Reflection.MethodInfo method, object[] data)
        {
            return data.Length == 2 ? $"{method.Name} ({data[0]} at {data[1]}%)" : $"{method.Name} ({data[0]})";
        }

        // ── Opening size and layout at 1280x641, 100/125/150% ─────────────────

        [DataTestMethod]
        [DynamicData(nameof(WindowsAndScalings), DynamicDataDisplayName = nameof(CaseName))]
        public void Window_OpensWithinTheScreenWithNothingClipped(string window, int percent)
        {
            WithWindow(window, percent, true, (form, area, outer) =>
            {
                var failures = new List<string>();
                void Check(string criterion, Action<List<string>> run)
                {
                    var problems = new List<string>();
                    try
                    {
                        LayoutFitTests.ResetScrolling(form);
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

                Check("window within the screen", p => CheckWithinScreen(form, area, outer, p));
                Check("interactive controls do not overlap", p => LayoutFitTests.CheckNoOverlaps(form, p));
                Check("nothing clipped by a non-scrolling parent", p => LayoutFitTests.CheckNotClipped(form, p));
                Check("docked panels do not overlap or collapse", p => CheckDockedRegions(form, p));
                Check("inputs and buttons are a usable size", p => CheckUsableSizes(form, p));
                Check("text fits its control", p => CheckTextFits(form, p));
                Check("no horizontal scrollbar", p => LayoutFitTests.CheckNoHorizontalScrollbar(form, p));
                Check("lists show every column", p => CheckListColumns(form, p));

                if (failures.Count > 0)
                    Assert.Fail($"{window} at {percent}%, window {outer} (screen {area}):" + Environment.NewLine +
                                string.Join(Environment.NewLine, failures));
            });
        }

        private static void CheckWithinScreen(ScaledForm form, Rectangle area, Size outer, List<string> problems)
        {
            if (outer.Width > area.Width || outer.Height > area.Height)
                problems.Add($"the window is {outer} on a screen of {area.Size}");
            if (form.MinimumSize.Width > area.Width || form.MinimumSize.Height > area.Height)
                problems.Add($"the minimum size {form.MinimumSize} is bigger than the screen {area.Size}");
            var bounds = new Rectangle(form.Location, outer);
            if (!area.Contains(bounds))
                problems.Add($"the window {bounds} is not wholly inside the screen {area}");
        }

        /// <summary>
        /// Labels, check boxes and radio buttons: as LayoutFitTests. Push buttons are standard
        /// size (23 high) in the secondary windows, so they only need the text itself to fit, with
        /// a little room, rather than the generous preferred size of a button.
        /// </summary>
        private static void CheckTextFits(Form form, List<string> problems)
        {
            foreach (Control c in LayoutFitTests.VisibleControls(form))
            {
                if (string.IsNullOrEmpty(c.Text))
                    continue;

                if (c is Button button)
                {
                    Size text = TextRenderer.MeasureText(button.Text.Replace("&", string.Empty), button.Font);
                    if (button.Width < text.Width + 8 || button.Height < text.Height + 4)
                        problems.Add($"{LayoutFitTests.Describe(button)} is {button.Size} but its text needs " +
                                     $"{text} plus room ({button.Font.Name} {button.Font.SizeInPoints}pt)");
                }
                else if (c is Label || c is ButtonBase)
                {
                    LayoutFitTests.CheckTextFits(c, problems);
                }
            }
        }

        /// <summary>
        /// A control squeezed by a layout while the window was built (a text box in a table cell that
        /// was still narrow) keeps its squeezed size, so an input can end up a pixel wide.
        /// </summary>
        private static void CheckUsableSizes(Form form, List<string> problems)
        {
            foreach (Control c in LayoutFitTests.VisibleControls(form).Where(LayoutFitTests.IsInteractive))
            {
                if (c.Width < 20 || c.Height < 14)
                    problems.Add($"{LayoutFitTests.Describe(c)} is only {c.Size} (in {LayoutFitTests.Describe(c.Parent)})");
            }
        }

        /// <summary>A docked panel pushed over another, or squeezed to nothing, is content lost.</summary>
        private static void CheckDockedRegions(Form form, List<string> problems)
        {
            var parents = new[] { (Control)form }.Concat(LayoutFitTests.VisibleControls(form)).ToList();
            foreach (Control parent in parents)
            {
                var docked = parent.Controls.Cast<Control>()
                    .Where(c => c.Visible && c.Dock != DockStyle.None && !(c is ToolStrip))
                    .ToList();

                foreach (Control c in docked)
                {
                    if (!LayoutFitTests.HasArea(c.Bounds))
                        problems.Add($"{LayoutFitTests.Describe(c)} {c.Bounds} in {LayoutFitTests.Describe(parent)} " +
                                     "is squeezed to nothing");
                }

                for (int i = 0; i < docked.Count; i++)
                {
                    for (int j = i + 1; j < docked.Count; j++)
                    {
                        if (LayoutFitTests.HasArea(docked[i].Bounds) && LayoutFitTests.HasArea(docked[j].Bounds) &&
                            docked[i].Bounds.IntersectsWith(docked[j].Bounds))
                            problems.Add($"{LayoutFitTests.Describe(docked[i])} {docked[i].Bounds} overlaps " +
                                         $"{LayoutFitTests.Describe(docked[j])} {docked[j].Bounds} in " +
                                         LayoutFitTests.Describe(parent));
                    }
                }
            }
        }

        /// <summary>Every list column has some width, and together they do not need a horizontal scroll bar.</summary>
        private static void CheckListColumns(Form form, List<string> problems)
        {
            foreach (ListView list in LayoutFitTests.VisibleControls(form).OfType<ListView>())
            {
                int total = list.Columns.Cast<ColumnHeader>().Sum(c => c.Width);
                if (total > list.ClientSize.Width + SystemInformation.VerticalScrollBarWidth)
                    problems.Add($"{LayoutFitTests.Describe(list)} columns need {total} pixels but the list is " +
                                 $"{list.ClientSize.Width} wide");
                foreach (ColumnHeader column in list.Columns)
                {
                    if (column.Width < 20)
                        problems.Add($"{LayoutFitTests.Describe(list)} column '{column.Text}' is only {column.Width} wide");
                }
            }
        }

        // ── Scaling ────────────────────────────────────────────────────────────

        [DataTestMethod]
        [DynamicData(nameof(AllWindows), DynamicDataDisplayName = nameof(CaseName))]
        public void Window_IsAutoScaledByTheDisplayDpi(string window)
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                LayoutFitTests.AssertTestHostIs96Dpi();
                using (var data = new TestData())
                using (ScaledForm form = data.Create(window))
                {
                    Assert.AreEqual(AutoScaleMode.Dpi, form.AutoScaleMode,
                        "AutoScaleMode.Font scales width and height by different factors on a scaled display.");
                    Assert.AreEqual(new SizeF(96F, 96F), form.AutoScaleDimensions,
                        "The design is in 96-DPI pixels, so the auto-scaling must start from 96x96.");
                    Assert.AreEqual(1f, form.LayoutScale, 0.0001f, "At 96 DPI code-built sizes must not be scaled.");
                    Assert.AreEqual(1, form.FinishLayoutCount,
                        "The constructor must end with FinishLayout() exactly once: it resumes the suspended layout " +
                        "and is where the window auto-scales.");
                }
            });
        }

        /// <summary>
        /// A pixel literal set after the auto-scaling stays at its 96-DPI value on a scaled display.
        /// Each window is built at 100% and 200% (a whole factor, so spacing must double exactly) and
        /// every pixel size is compared.
        /// </summary>
        [DataTestMethod]
        [DynamicData(nameof(AllWindows), DynamicDataDisplayName = nameof(CaseName))]
        public void Window_CodeBuiltSizesFollowTheDisplayScaling(string window)
        {
            var at100 = new Dictionary<string, LayoutFitTests.Metric>();
            var at200 = new Dictionary<string, LayoutFitTests.Metric>();
            WithWindow(window, 100, false, (form, area, outer) => Measure(form, at100));
            WithWindow(window, 200, false, (form, area, outer) => Measure(form, at200));

            CollectionAssert.AreEquivalent(at100.Keys.ToList(), at200.Keys.ToList(),
                "The two windows must have the same controls.");

            var problems = new List<string>();
            foreach (var pair in at100)
            {
                LayoutFitTests.Metric small = pair.Value;
                int large = at200[pair.Key].Value;
                // Windows caps the minimum size of a window at about the screen size, so the window's
                // own minimum cannot be compared on a small test screen.
                if (pair.Key.StartsWith(window + " M") && pair.Key.Contains("imumSize."))
                    continue;

                bool scaled =
                    small.Value == 0 ||
                    (small.IsDefault && at200[pair.Key].IsDefault) ||   // WinForms defaults are not ours
                    (small.Exact ? Math.Abs(large - 2 * small.Value) <= (pair.Key.Contains("MinimumSize.") ? 4 : 0)
                                 : large >= 1.5 * small.Value);   // a minimum size is scaled less its 2-pixel text box border
                if (!scaled)
                    problems.Add($"{pair.Key} is {small.Value} at 100% and {large} at 200%");
            }

            Assert.AreEqual(0, problems.Count,
                $"{window}: sizes that do not follow the display scaling:" + Environment.NewLine +
                string.Join(Environment.NewLine, problems.Distinct()));
        }

        private static void Measure(ScaledForm form, Dictionary<string, LayoutFitTests.Metric> metrics)
        {
            var measured = new Dictionary<string, LayoutFitTests.Metric>();
            LayoutFitTests.Measure(form, form.GetType().Name, measured);
            foreach (var pair in measured)   // the footer label shows the time, so its name changes
                metrics[Regex.Replace(pair.Key, "'Generated: [^']*'", "'Generated'")] = pair.Value;

            // Grid sizes are set in code and are not covered by the generic measure.
            foreach (DataGridView grid in LayoutFitTests.AllControls(form).OfType<DataGridView>())
            {
                string path = form.GetType().Name + " " + LayoutFitTests.Describe(grid);
                metrics[path + " header height"] = new LayoutFitTests.Metric { Value = grid.ColumnHeadersHeight };
                metrics[path + " row template height"] = new LayoutFitTests.Metric { Value = grid.RowTemplate.Height };
                if (grid.Rows.Count > 0)
                    metrics[path + " first row height"] = new LayoutFitTests.Metric { Value = grid.Rows[0].Height };
            }
        }

        // ── The fitting rule ───────────────────────────────────────────────────

        [TestMethod]
        public void FitSize_NeverExceedsTheScreenAndKeepsASmallerWindow()
        {
            var area = new Rectangle(0, 0, 1280, 680);
            Assert.AreEqual(new Size(820, 680), ScaledForm.FitSize(new Size(820, 820), area));
            Assert.AreEqual(new Size(1280, 680), ScaledForm.FitSize(new Size(1500, 900), area));
            Assert.AreEqual(new Size(340, 520), ScaledForm.FitSize(new Size(340, 520), area));
        }

        // ── Hosting ────────────────────────────────────────────────────────────

        /// <summary>
        /// Shows the window as the app would on a display scaled to <paramref name="percent"/> whose
        /// working area is 1280x680 logical pixels (or unlimited), hosted as a child window with its
        /// title bar and borders. <paramref name="action"/> gets the window, the screen area and the size of the window with its title bar and borders.
        /// </summary>
        private static void WithWindow(string window, int percent, bool limitedScreen,
                                       Action<ScaledForm, Rectangle, Size> action)
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                LayoutFitTests.AssertTestHostIs96Dpi();

                float scale = percent / 100f;
                var area = limitedScreen
                    ? new Rectangle(Point.Empty, new Size((int)Math.Round(WorkingArea.Width * scale),
                                                          (int)Math.Round(WorkingArea.Height * scale)))
                    : new Rectangle(0, 0, 10000, 10000);

                Func<Form, Rectangle> previous = ScaledForm.WorkingAreaProvider;
                ScaledForm.WorkingAreaProvider = f => area;
                try
                {
                    var fonts = new List<Font>();
                    using (var data = new TestData())
                    using (var host = new Form
                    {
                        ClientSize    = new Size(200, 200),
                        ShowInTaskbar = false,
                        StartPosition = FormStartPosition.Manual,
                        Location      = Point.Empty,
                    })
                    using (ScaledForm form = data.Create(window))
                    {
                        // The size the window is designed at, scaled around its unscaled title bar and borders.
                        // (A window that is not created yet already caps its size at about the screen size.)
                        Size designSize = form.Size, designClient = form.ClientSize;
                        Size natural = new Size(
                            (int)Math.Round(designClient.Width * scale) + designSize.Width - designClient.Width,
                            (int)Math.Round(designClient.Height * scale) + designSize.Height - designClient.Height);

                        if (percent != 100)
                            LayoutFitTests.SimulateStartupScaling(form, scale, fonts);

                        Assert.AreEqual(scale, form.LayoutScale, 0.0001f,
                            "LayoutScale must follow the simulated scaling exactly once.");

                        Size expected = ScaledForm.FitSize(natural, area);

                        form.TopLevel = false;
                        host.Controls.Add(form);
                        host.Show();
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        if (percent != 100)
                            LayoutFitTests.ScaleFonts(form, scale, fonts);   // fonts set in code or on Load

                        // Windows caps a window with a sizing border at about the screen size, even a child,
                        // so a larger screen than the test host's cannot be shown with the real border.
                        Size track = SystemInformation.MaxWindowTrackSize;

                        // What the window opened at, before any test fallback changes it. Windows holds a
                        // window to the track size, so that is the most that can be seen on this host
                        // (on a small CI screen the cap is observable at 100% only).
                        Size opened     = form.Size;
                        Size openedWant = new Size(Math.Min(expected.Width, track.Width),
                                                   Math.Min(expected.Height, track.Height));
                        Assert.AreEqual(openedWant, opened,
                            $"{window} must open at its size capped to the screen {area.Size} " +
                            $"(window limit on this host {track}).");

                        if (expected.Width <= track.Width && expected.Height <= track.Height)
                        {
                            // opened is the whole expected size, already asserted.
                        }
                        else
                        {
                            // Same client area, without the border (the window may be any size then).
                            form.FormBorderStyle = FormBorderStyle.None;
                            LayoutFitTests.SetExactSize(form, expected - (designSize - designClient));
                            Assert.AreEqual(expected - (designSize - designClient), form.ClientSize,
                                "The window did not take the requested client size.");
                        }

                        form.PerformLayout();
                        WinFormsTestHelper.PumpEvents();
                        LayoutFitTests.ResetScrolling(form);

                        action(form, area, expected);
                    }
                }
                finally
                {
                    ScaledForm.WorkingAreaProvider = previous;
                }
            });
        }


        /// <summary>A scratch database and the windows built on it.</summary>
        private sealed class TestData : IDisposable
        {
            private static readonly PizzaGroupBuilder Pizzas = new PizzaGroupBuilder(new CartService());

            private readonly string _dir =
                Path.Combine(Path.GetTempPath(), "PizzaExpressFit_" + Guid.NewGuid().ToString("N"));
            private readonly OrderRepository _orders;
            private readonly SettingsRepository _settings;
            private readonly CashUpRepository _cashUps;

            public TestData()
            {
                Directory.CreateDirectory(_dir);
                DatabaseMigrator.Run(_dir);
                _orders   = new OrderRepository(_dir);
                _settings = new SettingsRepository(_dir);
                _cashUps  = new CashUpRepository(_dir);
            }

            public ScaledForm Create(string window)
            {
                switch (window)
                {
                    case "EndOfDayForm":         return new EndOfDayForm(_orders, DateTime.Today, _settings, _cashUps);
                    case "SalesReportForm":      return new SalesReportForm(_orders);
                    case "SettingsForm":         return new SettingsForm(_settings, _dir);
                    case "OrderHistoryForm":     return new OrderHistoryForm(_orders, _settings);
                    case "PinLoginForm":         return new PinLoginForm(_settings);
                    case "EditPizzaDialog":
                        var current = new PizzaChoice
                        {
                            Size = PizzaSize.Large, Crust = CrustType.Cheesy, Quantity = 12,
                            Toppings = AppConfig.Toppings.Take(3).ToList(),
                        };
                        return new EditPizzaDialog("Large Cheesy Pizza", current, AppConfig.Toppings,
                                                   PriceOf(current), PriceOf);
                    case "LineNotesDialog":
                        return new LineNotesDialog("Large Pizza", new List<string>(), "", AppConfig.NoteChips);
                    case "ReasonDialog":         return new ReasonDialog("Void order", "Void order");
                    case "ReceiptOptionsDialog":
                        return new ReceiptOptionsDialog("receipt", s => { }, s => { }, () => { });
                    case "KeyboardHelpDialog":   return new KeyboardHelpDialog();
                    case "ResumeDraftDialog":
                        return new ResumeDraftDialog(new DraftOrder
                        {
                            SavedAtUtc = DateTime.UtcNow,
                            Lines = Enumerable.Range(1, 12).Select(i => new CartLine
                                { Name = "Cheesy Crust Extra Large Pizza", Quantity = i, UnitPrice = 12.5m }).ToList(),
                        }, "This order came from the restored backup. It may already have been made or paid for. " +
                           "Resume adds these items to the 12 already in the cart.");
                    default: throw new ArgumentException("Unknown window " + window);
                }
            }

            private static decimal PriceOf(PizzaChoice c) => PizzaGroupBuilder.Total(Pizzas.Build(c, Guid.Empty));

            public void Dispose()
            {
                try
                {
                    if (Directory.Exists(_dir))
                        Directory.Delete(_dir, recursive: true);
                }
                catch (IOException) { /* the scratch folder is cleaned up by the OS temp cleanup */ }
            }
        }
    }
}
