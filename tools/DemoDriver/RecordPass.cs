using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    internal enum TextMatch
    {
        Equals,
        Contains,
        StartsWith,
    }

    /// <summary>
    /// The recorded pass: scenes 0 to 10 of the storyboard, narrated. Every narration line starts together with its
    /// actions and the next line starts only when both the audio and the actions are done. Money and text on screen are
    /// asserted against the storyboard's Expected table; a mismatch aborts the run (screenshot and UIA dump).
    /// Values typed or clicked come from the storyboard's Main order table by step number, so the storyboard stays the
    /// single source.
    /// </summary>
    internal sealed partial class RecordPass
    {
        /// <summary>Every Expected key this pass reads (validated at load: a missing key must not silently skip an assertion).</summary>
        public static readonly string[] ExpectedKeys =
        {
            "scene1.status", "scene1.helpRow",
            "scene2.statusLarge", "scene2.livePizzaA", "scene2.statusAfterA", "scene2.liveAfterBConfig", "scene2.statusAfterB",
            "scene2.liveAfterCoke", "scene2.liveAfterWater", "scene2.liveAfterBread", "scene2.liveTotal",
            "scene3.statusConfirm", "scene3.reviewSubtotal", "scene3.reviewGst", "scene3.reviewTotal",
            "scene3.incSubtotal", "scene3.incGst", "scene3.incTotal",
            "scene3.removeSubtotal", "scene3.removeGst", "scene3.removeTotal", "scene3.statusRemoved",
            "scene3.dupSubtotal", "scene3.dupGst", "scene3.dupTotal", "scene3.noteRow", "scene3.editPizzaLabel",
            "scene3.finalSubtotal", "scene3.finalGst", "scene3.finalTotal", "scene3.statusFinal", "scene3.clearPrompt",
            "scene4.amountDueBeforePromo", "scene4.promoStatus", "scene4.totalDue", "scene4.shortPayError", "scene4.change",
            "scene4.completeText", "scene4.quickStatus", "scene4.quickSubtotal", "scene4.quickGst", "scene4.quickTotal", "scene4.quickChange",
            "scene5.statsBefore", "scene5.resultCountSearch", "scene5.resultCountAll", "history.mainRow",
            "history.detailDiscount", "history.detailNet", "history.detailGst", "history.detailTotal",
            "scene5.voidedStatus", "scene5.voidDetailStatus", "scene5.voidDetailReason", "scene5.countAfterRemove",
            "scene5.removedStatus", "scene5.countShowRemoved", "scene5.statsAfter",
            "report.orders", "report.total", "report.gst", "report.avg", "report.dailyRow", "report.payCash", "report.payCredit", "report.payDebit",
            "eod.orders", "eod.revenue", "eod.gst", "eod.avg", "eod.trustSummary", "eod.float", "eod.cashSales", "eod.cashExpected",
            "eod.counted", "eod.overShort", "eod.savedStatus",
            "settings.shopName", "settings.shopAddress", "settings.gstNumber", "settings.priceLarge", "settings.pinPlaceholder", "settings.backupStatus",
            "scene8.minSize", "scene8.visible",
        };

        private readonly Storyboard _sb;
        private readonly Pacing _pacing;
        private readonly InputGuard _guard;
        private readonly InputDriver _input;
        private readonly DriverLog _log;
        private readonly StageWindow _stage;
        private readonly FailureReporter _reporter;
        private readonly Options _opts;
        private readonly string _dataDir;
        private readonly Narrator _n;
        private readonly Dictionary<string, MainStep> _steps;
        private readonly DemoDataCheck _dataCheck;

        private AppSession _app;
        private Ui _ui;
        private AutomationElement _main;

        private const string LoginTitle = "Pizza Express - Staff Login";

        public RecordPass(Storyboard sb, Pacing pacing, InputGuard guard, InputDriver input, DriverLog log, StageWindow stage,
            FailureReporter reporter, Options opts, string dataDir, Narrator narrator, DemoDataCheck dataCheck)
        {
            _dataCheck = dataCheck;
            _sb = sb;
            _pacing = pacing;
            _guard = guard;
            _input = input;
            _log = log;
            _stage = stage;
            _reporter = reporter;
            _opts = opts;
            _dataDir = dataDir;
            _n = narrator;
            _steps = sb.MainOrder.ToDictionary(s => s.Step, s => s);
        }

        // ------------------------------------------------------------------ top level

        public void Run()
        {
            _log.Info("=== recorded pass ===");
            int start = _opts.StartScene;
            int stop = _opts.StopAfter;

            if (start == 1)
                _n.Scene(0, () => _n.Line("s0-01"), holdToTarget: true);

            if (start > 1)
            {
                // Development: pick the pass up at a later scene on an already seeded folder (login without narration).
                BeginApp();
                LoginWithoutNarration();
            }

            if (start <= 1) _n.Scene(1, Scene1);
            if (stop < 2) return;
            if (start <= 2) _n.Scene(2, Scene2);
            if (stop < 3) { FinishEarly(); return; }
            if (start <= 3) _n.Scene(3, Scene3);
            if (stop < 4) { FinishEarly(); return; }
            if (start <= 4) _n.Scene(4, Scene4);
            if (stop < 5) { FinishEarly(); return; }
            if (start <= 5) _n.Scene(5, Scene5);
            if (stop < 6) { FinishEarly(); return; }
            if (start <= 6) _n.Scene(6, Scene6);
            if (stop < 7) { FinishEarly(); return; }
            if (start <= 7) _n.Scene(7, Scene7);
            if (stop < 8) { FinishEarly(); return; }
            if (start <= 8) _n.Scene(8, Scene8);
            if (AppExited != null) AppExited();
            _n.Scene(9, () => { _n.Line("s9-01"); _n.Line("s9-02"); }, holdToTarget: true);
            _n.Scene(10, () => _n.Line("s10-01"), holdToTarget: true);

            if (start == 1 && stop == 10)
            {
                var missing = _sb.Narration.Where(l => !_n.Spoken.Contains(l.Id)).Select(l => l.Id).ToList();
                if (missing.Count > 0) throw new DriverFailure("Narration lines never spoken: " + string.Join(", ", missing));
            }
            _log.Info("=== recorded pass done ===");
        }

        /// <summary>--stop-after N (development): end the app the normal way so the data folder can be copied as a snapshot.</summary>
        private void FinishEarly()
        {
            _log.Info("-- stopping early (--stop-after)");
            ExitAppQuietly();
        }

        // ------------------------------------------------------------------ small helpers

        private string V(string step)
        {
            MainStep s;
            if (!_steps.TryGetValue(step, out s)) throw new DriverFailure("Main order step '" + step + "' is not in the storyboard.");
            return s.Value;
        }

        /// <summary>Reads the screen until it matches the storyboard's expected value (or the wait runs out), then asserts.</summary>
        private void Eq(string key, Func<string> read, TextMatch how = TextMatch.Equals)
        {
            string expected = Ui.Collapse(_sb.Expect(key));
            Func<string, bool> ok;
            switch (how)
            {
                case TextMatch.Contains: ok = a => a.IndexOf(expected, StringComparison.Ordinal) >= 0; break;
                case TextMatch.StartsWith: ok = a => a.StartsWith(expected, StringComparison.Ordinal); break;
                default: ok = a => string.Equals(a, expected, StringComparison.Ordinal); break;
            }
            string actual = _ui.ReadUntil(read, ok, _pacing.AssertWaitSeconds);
            _log.AssertThat(key, ok(actual), expected, actual, how.ToString().ToLowerInvariant());
            _input.Gate.Mark(); // the asserted text is on screen now: the next action waits out the hold
        }

        /// <summary>Clicks a button whose result is visible (a tab opens, a total changes) and starts the hold.</summary>
        private void ClickResult(string id)
        {
            _ui.ClickId(_main, id);
            _input.Gate.Mark();
        }

        /// <summary>Called once the app has exited and the capture can stop (scenes 9 and 10 are cards composed later).</summary>
        public Action AppExited;

        private void EqId(string key, string id, TextMatch how = TextMatch.Equals)
        {
            Eq(key, () => _ui.ReadId(_main, id), how);
        }

        /// <summary>Types into a text box and reads it back; a box that does not show the typed text is re-done once.</summary>
        private void TypeInto(string id, string text)
        {
            for (int attempt = 1; ; attempt++)
            {
                _ui.SetText(_main, id, text);
                string now = _ui.ReadUntil(() => _ui.ReadId(_main, id), a => a == text, _pacing.TypeSettleSeconds);
                if (now == text) return;
                _log.Warn(id + " reads '" + now + "' after typing '" + text + "' (attempt " + attempt + ")");
                if (attempt >= 2) throw new DriverFailure(id + " does not show the typed text '" + text + "' (it reads '" + now + "').");
            }
        }

        private void Hold()
        {
            _n.Hold();
        }

        private void BeginApp()
        {
            _app = AppSession.Begin(_opts.ExePath, _dataDir, _pacing, _guard, _input, _log, _dataCheck);
            _ui = _app.Ui;
            _reporter.Ui = _ui;
            _ui.DiagDir = _opts.OutDir;
        }

        /// <summary>Review C1 guard: only the stage or the app may be on screen (see <see cref="StageCoverage"/>).</summary>
        private void CheckStage(string where)
        {
            StageCoverage.Check(where, _stage, _app != null ? _app.Process.Id : 0, _log);
        }

        /// <summary>
        /// The PIN keypad is the app's first window and comes up under the topmost stage: it is lifted above the stage, which
        /// stays topmost until the main window is up, so whatever Windows activates when the keypad closes stays hidden.
        /// </summary>
        private void ShowLoginOverStage()
        {
            _stage.LiftAppAbove(_app.Process.Id, "PIN keypad, the app's first window");
            CheckStage("pin-keypad");
        }

        /// <summary>Tabs are selected only when needed (a click on the selected tab changes nothing).</summary>
        private void SelectTab(string name)
        {
            AutomationElement tab = _ui.FindName(_main, name, ControlType.TabItem, _ui.DefaultTimeout);
            if (!Ui.IsToggledOn(tab)) _ui.Click(tab, "tab '" + name + "'");
        }

        private void DumpIfAsked(AutomationElement window, string name)
        {
            if (!_opts.DumpUi) return;
            try
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(_opts.OutDir, "dump-" + name + ".txt"), Ui.DumpTree(window, 14, 1200));
                _log.Info("UIA dump written: dump-" + name + ".txt");
            }
            catch (Exception ex) { _log.Warn("dump failed: " + ex.Message); }
        }

        // ------------------------------------------------------------------ staff PIN

        /// <summary>Types the staff PIN on the keypad with the mouse and presses Unlock.</summary>
        private void TypePin(AutomationElement dialog)
        {
            string pin = _sb.SeedSettings["StaffPin"];
            foreach (char digit in pin)
                _ui.ClickButton(dialog, digit.ToString());
            _ui.ClickButton(dialog, "Unlock");
        }

        /// <summary>The PIN prompt that may or may not appear (the app reuses a PIN typed within 10 minutes).</summary>
        private void OptionalPin()
        {
            AutomationElement dlg = _ui.TryWindow(LoginTitle, _pacing.OptionalDialogWaitSeconds);
            if (dlg == null) { _log.Info("PIN prompt did not appear (recent staff login is reused)"); return; }
            _log.Info("PIN prompt appeared");
            using (_ui.Expect(LoginTitle))
            {
                TypePin(dlg);
                if (!_ui.WindowGone(LoginTitle, _pacing.WindowWaitSeconds)) throw new DriverFailure("The PIN prompt did not close after Unlock.");
            }
        }

        /// <summary>The PIN prompt that always appears (Remove Order re-asks every time).</summary>
        private void RequiredPin()
        {
            using (_ui.Expect(LoginTitle))
            {
                AutomationElement dlg = _ui.Window(LoginTitle, _ui.DefaultTimeout);
                DumpIfAsked(dlg, "pin");
                TypePin(dlg);
                if (!_ui.WindowGone(LoginTitle, _pacing.WindowWaitSeconds)) throw new DriverFailure("The PIN prompt did not close after Unlock.");
            }
        }

        // ------------------------------------------------------------------ app lifetime

        private void LoginWithoutNarration()
        {
            using (_ui.Expect(LoginTitle))
            {
                AutomationElement dlg = _ui.Window(LoginTitle, _pacing.LaunchWaitSeconds);
                ShowLoginOverStage();
                TypePin(dlg);
                _ui.WaitUntil(() => !Native.VisibleWindowsOfProcess(_app.Process.Id).Any(w => w.Value == LoginTitle), _pacing.WindowWaitSeconds, "the PIN dialog to close");
            }
            _app.AwaitMain(_pacing, _guard, _log, _stage);
            _main = _app.Main;
            CheckStage("main-maximized");
        }

        /// <summary>
        /// Exit with the confirmation, then wait for the process to end. Before Yes is clicked the app's windows go above a
        /// topmost stage: when the app closes, the window Windows activates next comes up under the stage, not on camera.
        /// </summary>
        private void ExitApp()
        {
            _log.Info("-- exit");
            using (_ui.Expect("Exit"))
            {
                _ui.ClickId(_main, "btnExit");
                _ui.DismissMessageBox("Exit", "Yes", -1, () =>
                {
                    _stage.LiftAppAbove(_app.Process.Id, "Exit confirmation, the app's last windows");
                    CheckStage("exit-confirm");
                });
            }
            if (!_app.Process.WaitForExit((int)(_pacing.ProcessExitSeconds * 1000))) throw new DriverFailure("The app did not exit after Exit/Yes.");
            _log.Info("app exited with code " + _app.Process.ExitCode);
            CheckStage("after-exit");
        }

        private void ExitAppQuietly()
        {
            SelectTab("Place Your Order");
            ExitApp();
        }

        // ------------------------------------------------------------------ scene 1: start

        private void Scene1()
        {
            _n.Line("s1-01", () =>
            {
                if (_app == null) BeginApp();
                // The PIN keypad is the first thing on screen; the narration says so while it appears.
                AutomationElement dlg = _ui.Window(LoginTitle, _pacing.LaunchWaitSeconds);
                ShowLoginOverStage();
                DumpIfAsked(dlg, "login");
            });

            _n.Line("s1-02", () =>
            {
                using (_ui.Expect(LoginTitle))
                {
                    AutomationElement dlg = _ui.Window(LoginTitle, _ui.DefaultTimeout);
                    TypePin(dlg);
                    _ui.WaitUntil(() => !Native.VisibleWindowsOfProcess(_app.Process.Id).Any(w => w.Value == LoginTitle), _pacing.WindowWaitSeconds, "the PIN dialog to close");
                }
                _app.AwaitMain(_pacing, _guard, _log, _stage);
                _main = _app.Main;
                CheckStage("main-maximized");
                DumpIfAsked(_main, "main");
            });

            _n.Line("s1-03", () =>
            {
                EqStatus("scene1.status");
                LogBackupWarning();
                foreach (string name in new[] { "Order History", "Sales Report", "End of Day" })
                    _ui.HoverOver(_ui.FindButton(_main, name, false, _ui.DefaultTimeout), "toolbar " + name);
                _ui.HoverOver(_ui.FindButton(_main, "Settings", true, _ui.DefaultTimeout), "toolbar Settings");
            });

            _n.Line("s1-04", () =>
            {
                using (_ui.Expect("Keyboard Shortcuts"))
                {
                    _input.PressChord(V("1.4"));
                    AutomationElement help = _ui.Window("Keyboard Shortcuts", _ui.DefaultTimeout);
                    DumpIfAsked(help, "help");
                    Eq("scene1.helpRow", () => HelpRowText(help));
                    Hold();
                    _ui.ClickButton(help, "Close");
                    if (!_ui.WindowGone("Keyboard Shortcuts", _pacing.DialogWaitSeconds)) throw new DriverFailure("The Keyboard Shortcuts dialog did not close.");
                }
            });
        }

        private void EqStatus(string key)
        {
            Eq(key, () => _ui.StatusLeftText(_main));
        }

        private void EqLive(string key)
        {
            Eq(key, () => _ui.LiveTotalText(_main));
        }

        /// <summary>The shortcut list row for Alt+R as "Alt+R Open Sales Report (period)".</summary>
        private string HelpRowText(AutomationElement help)
        {
            foreach (AutomationElement item in help.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem)))
            {
                string row = Ui.Collapse(string.Join(" ", Ui.RowCells(item)));
                if (row.StartsWith("Alt+R ", StringComparison.Ordinal)) return row;
            }
            return string.Empty;
        }

        // ------------------------------------------------------------------ scene 2: build an order

        private void Scene2()
        {
            _n.Line("s2-01", () =>
            {
                _ui.SelectRadio(_main, "rbSizeLarge");
                EqStatus("scene2.statusLarge");
                _ui.SelectRadio(_main, "rbCrustCheesy");
            });

            _n.Line("s2-02", () =>
            {
                _ui.SetNumeric(_main, "nudPizzaQty", int.Parse(V("2.4"), CultureInfo.InvariantCulture));
            });

            _n.Line("s2-03", () =>
            {
                _ui.SetChecked(_main, "cbPepperoni", true);
                _ui.SetChecked(_main, "cbMushroom", true);
                EqLive("scene2.livePizzaA");
            });

            _n.Line("s2-04", () =>
            {
                PointAtStatusBar();
            });

            _n.Line("s2-05", () =>
            {
                AddPizzaToCart();
                EqStatus("scene2.statusAfterA");
            });

            _n.Line("s2-06", () =>
            {
                _ui.SelectRadio(_main, "rbSizeMedium");
                _ui.SetChecked(_main, "cbHam", true);
                _ui.SetChecked(_main, "cbPineapple", true);
                EqLive("scene2.liveAfterBConfig");
                AddPizzaToCart();
                EqStatus("scene2.statusAfterB");
            });

            _n.Line("s2-07", () =>
            {
                _ui.SetChecked(_main, "cbCoke", true);
                TypeInto("txtQtyCoke", V("2.19"));
                EqLive("scene2.liveAfterCoke");
                _ui.SetChecked(_main, "cbWater", true);
                TypeInto("txtQtyWater", V("2.22"));
                EqLive("scene2.liveAfterWater");
                _ui.SetChecked(_main, "cbCheesyGarlicBread", true);
                EqLive("scene2.liveAfterBread");
            });

            _n.Line("s2-08", () =>
            {
                _ui.SetChecked(_main, "cbOnionRings", true);
                EqLive("scene2.liveTotal");
            });

            _n.Line("s2-09", () =>
            {
                ClickResult("btnConfirmOrder");
                _ui.FindId(_main, "txtTotalDue", _ui.DefaultTimeout); // the Review tab is showing
            });
        }

        private void AddPizzaToCart()
        {
            using (_ui.Expect("Pizza Added"))
            {
                _ui.ClickId(_main, "btnAddPizzaToCart");
                _ui.DismissMessageBox("Pizza Added", "OK");
            }
        }

        /// <summary>
        /// Status bar texts other than the cart text and the live total. The only such label is Form1's stale-backup warning
        /// (dark red, shown only when backups are missing or stale); its tooltip shows the backups folder path.
        /// </summary>
        private List<AutomationElement> StatusBarOthers()
        {
            AutomationElement bar = _ui.StatusBarElement(_main);
            var others = new List<AutomationElement>();
            foreach (AutomationElement t in bar.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
            {
                string n = Ui.Collapse(Ui.SafeName(t));
                bool cart = n.StartsWith("Cart is empty", StringComparison.Ordinal) || n.IndexOf(" in cart", StringComparison.Ordinal) >= 0;
                bool live = n.StartsWith("Live total (incl. GST):", StringComparison.Ordinal);
                if (!cart && !live && n.Length > 0) others.Add(t);
            }
            return others;
        }

        /// <summary>Logs whether the stale-backup warning is visible (it must not be in the demo: red text and a path tooltip).</summary>
        private void LogBackupWarning()
        {
            List<AutomationElement> others = StatusBarOthers();
            if (others.Count == 0) _log.Info("stale-backup warning label in the status bar: not visible");
            else _log.Warn("stale-backup warning label IS visible in the status bar: '" + Ui.Collapse(Ui.SafeName(others[0])) + "' (its tooltip shows a path; the cursor stays away from it)");
        }

        /// <summary>
        /// Rests the cursor on the status bar cart text and on the left end of the live total (the narration is about them).
        /// A rest point is never within 250 px of any other status bar label (the backup warning's tooltip shows a path).
        /// </summary>
        private void PointAtStatusBar()
        {
            AutomationElement bar = _ui.StatusBarElement(_main);
            List<System.Drawing.Rectangle> avoid = StatusBarOthers().Select(Ui.Bounds).ToList();
            Action<System.Drawing.Point, string> rest = (p, what) =>
            {
                if (avoid.Any(r => p.X > r.Left - 250 && p.X < r.Right + 250 && p.Y > r.Top - 40 && p.Y < r.Bottom + 40))
                {
                    _log.Warn("not resting on " + what + ": too close to another status bar label (possible path tooltip)");
                    return;
                }
                _ui.HoverAt(p, what);
            };
            foreach (AutomationElement t in bar.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
            {
                string name = Ui.Collapse(Ui.SafeName(t));
                System.Drawing.Rectangle r = Ui.Bounds(t);
                if (name.StartsWith("Cart is empty", StringComparison.Ordinal) || name.IndexOf(" in cart", StringComparison.Ordinal) >= 0)
                    rest(new System.Drawing.Point(r.X + 120, Ui.Center(t).Y), "status bar text");
            }
            foreach (AutomationElement t in bar.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
            {
                if (!Ui.Collapse(Ui.SafeName(t)).StartsWith("Live total (incl. GST):", StringComparison.Ordinal)) continue;
                System.Drawing.Rectangle r = Ui.Bounds(t);
                rest(new System.Drawing.Point(r.X + 40, Ui.Center(t).Y), "live total");
            }
        }
    }
}
