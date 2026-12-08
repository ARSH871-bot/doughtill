using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    /// <summary>
    /// The unrecorded seed pass (storyboard "## Seed"): sets the Settings (shop details, demo PIN, cash float in one
    /// Save) and places the seed orders through the UI exactly as the recorded pass places an order, then exits the app.
    /// Fast, no narration. The voids/removal of seed orders 5 and 8 happen on camera in scene 5, not here.
    /// </summary>
    internal sealed class SeedPass
    {
        private static readonly string[] AllToppingIds =
        {
            "cbPepperoni", "cbExtraCheese", "cbMushroom", "cbHam", "cbBacon", "cbGroundBeef", "cbJalapeno",
            "cbPineapple", "cbDriedShrimps", "cbAnchovies", "cbSunDriedTomatoes", "cbSpinach", "cbRoastedGarlic", "cbShreddedChicken",
        };

        private static readonly Dictionary<string, string> SettingLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ShopName", "Shop Name (receipt header)" },
            { "ShopAddress", "Shop Address (receipt header)" },
            { "ShopPhone", "Shop Phone (receipt header)" },
            { "GstNumber", "GST Number (8 or 9 digits, optional)" },
            { "StaffPin", "Staff PIN (leave blank to disable)" },
            { "CashFloat", "Opening Cash Float ($)" },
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
        private readonly DemoDataCheck _dataCheck;

        private AppSession _app;
        private Ui _ui;
        private AutomationElement _main;

        public SeedPass(Storyboard sb, Pacing pacing, InputGuard guard, InputDriver input, DriverLog log, StageWindow stage,
            FailureReporter reporter, Options opts, string dataDir, DemoDataCheck dataCheck)
        {
            _sb = sb;
            _pacing = pacing;
            _guard = guard;
            _input = input;
            _log = log;
            _stage = stage;
            _reporter = reporter;
            _opts = opts;
            _dataDir = dataDir;
            _dataCheck = dataCheck;
        }

        public void Run()
        {
            var sw = Stopwatch.StartNew();
            _log.Info("=== seed pass ===");
            _app = AppSession.Launch(_opts.ExePath, _dataDir, _pacing, _guard, _input, _log, _stage, _dataCheck);
            _ui = _app.Ui;
            _main = _app.Main;
            _reporter.Ui = _ui;
            _ui.DiagDir = _opts.OutDir;

            // The seed pass starts on a database with no PIN, so there is no login dialog.
            ApplySettings();
            foreach (SeedOrder order in _sb.SeedOrders)
                PlaceOrder(order);

            ExitApp();
            _log.Info("=== seed pass done: " + _sb.SeedOrders.Count + " orders in " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s ===");
        }

        // ------------------------------------------------------------------ settings

        private void ApplySettings()
        {
            _log.Info("-- settings");
            using (_ui.Expect("Pizza Express - Settings", "Saved"))
                ApplySettingsInWindow();
        }

        private void ApplySettingsInWindow()
        {
            _ui.Click(_ui.FindButton(_main, "Settings", true, _ui.DefaultTimeout), "toolbar Settings");
            AutomationElement win = _ui.Window("Pizza Express - Settings", _ui.DefaultTimeout);

            // The PIN goes last, together with the others in one Save.
            string[] order = { "ShopName", "ShopAddress", "ShopPhone", "GstNumber", "CashFloat", "StaffPin" };
            foreach (string key in order)
            {
                string value = _sb.SeedSettings[key];
                SetSettingCell(win, SettingLabels[key], value);
            }

            _ui.ClickButton(win, "Save Changes");
            _ui.DismissMessageBox("Saved", "OK");
            if (!_ui.WindowGone("Pizza Express - Settings", _pacing.WindowWaitSeconds)) throw new DriverFailure("The Settings window did not close after Save.");
            _log.Info("settings saved");
            Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
        }

        private void SetSettingCell(AutomationElement win, string label, string value)
        {
            AutomationElement table = _ui.FindName(win, "DataGridView", ControlType.Table, _ui.DefaultTimeout);
            AutomationElement valueCell = FindValueCell(table, label);
            _ui.ScrollWithin(valueCell, table, 42, "setting '" + label + "'");
            _ui.DoubleClick(valueCell, "Value cell of '" + label + "'");
            _input.PressChord("Ctrl+A");
            _input.TypeText(value, "'" + label + "'");
            _input.PressChord("Enter");

            // The cell must now show what was typed (the edit was committed).
            string typed = value;
            _ui.WaitUntil(() =>
            {
                AutomationElement again = FindValueCell(table, label);
                return again != null && string.Equals(Ui.TextOf(again), typed, StringComparison.Ordinal);
            }, 5, "the Value cell of '" + label + "' to show '" + value + "'");
        }

        /// <summary>The grid's Value cell ("Value Row N") of the row whose Setting cell ("Setting Row N") reads the label.</summary>
        private AutomationElement FindValueCell(AutomationElement table, string label)
        {
            return _ui.WaitFor(() =>
            {
                AutomationElementCollection cells = table.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                foreach (AutomationElement cell in cells)
                {
                    string name = Ui.SafeName(cell);
                    if (!name.StartsWith("Setting Row ", StringComparison.Ordinal)) continue;
                    if (!string.Equals(Ui.TextOf(cell), label, StringComparison.Ordinal)) continue;
                    string valueName = "Value Row " + name.Substring("Setting Row ".Length);
                    return _ui.TryFindName(table, valueName, ControlType.Edit);
                }
                return null;
            }, _ui.DefaultTimeout, "Value cell of setting '" + label + "'");
        }

        // ------------------------------------------------------------------ one order

        private void PlaceOrder(SeedOrder o)
        {
            var sw = Stopwatch.StartNew();
            _log.Info("-- seed order " + o.Number + ": " + o.FirstName + " " + o.LastName + " [" + o.RawItems + "]");

            SelectTab("Place Your Order");

            // Every pizza but the last goes in with "Add Pizza to Cart"; the last stays on the controls for Confirm.
            for (int i = 0; i < o.Pizzas.Count; i++)
            {
                ConfigurePizza(o.Pizzas[i]);
                if (i < o.Pizzas.Count - 1)
                {
                    using (_ui.Expect("Pizza Added"))
                    {
                        _ui.ClickId(_main, "btnAddPizzaToCart");
                        _ui.DismissMessageBox("Pizza Added", "OK");
                    }
                }
            }

            foreach (SeedDrink d in o.Drinks)
            {
                string stem = d.Name.Replace(" ", string.Empty);
                _ui.SetChecked(_main, "cb" + stem, true);
                _ui.SetText(_main, "txtQty" + stem, d.Quantity.ToString(CultureInfo.InvariantCulture));
            }
            foreach (string side in o.Sides)
                _ui.SetChecked(_main, "cb" + side.Replace(" ", string.Empty), true);

            _ui.ClickId(_main, "btnConfirmOrder");
            _ui.FindId(_main, "txtTotalDue", _ui.DefaultTimeout); // waits until the Review tab is showing
            _ui.ClickId(_main, "btnCheckOut");

            FillCustomer(o);
            if (o.Promo != null) ApplyPromo(o.Promo);
            Pay(o);

            using (_ui.Expect("Order Confirmed", "Order Complete"))
            {
                _ui.ClickId(_main, "btnSubmitOrder");
                AutomationElement receipt = _ui.Window("Order Confirmed", _ui.DefaultTimeout);
                Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
                _ui.ClickButton(receipt, "Skip");
                _ui.DismissMessageBox("Order Complete", "Yes");
            }
            _ui.WaitUntil(() => { AutomationElement b = _ui.TryFindId(_main, "btnConfirmOrder"); return b != null && !Ui.IsOffscreen(b); }, _pacing.LongWaitSeconds, "a fresh Order tab");
            _log.Info("seed order " + o.Number + " placed in " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
        }

        private void SelectTab(string name)
        {
            AutomationElement tab = _ui.FindName(_main, name, ControlType.TabItem, _ui.DefaultTimeout);
            if (!Ui.IsToggledOn(tab)) _ui.Click(tab, "tab '" + name + "'");
        }

        private void ConfigurePizza(SeedPizza p)
        {
            _ui.SelectRadio(_main, "rbSize" + p.Size.Replace(" ", string.Empty));
            _ui.SelectRadio(_main, "rbCrust" + p.Crust);
            _ui.SetNumeric(_main, "nudPizzaQty", p.Quantity);
            var wanted = new HashSet<string>(p.Toppings.Select(t => "cb" + t.Replace(" ", string.Empty)));
            foreach (string id in wanted)
                if (!AllToppingIds.Contains(id)) throw new DriverFailure("Unknown topping control '" + id + "' in seed order data.");
            var state = AllToppingIds.ToDictionary(id => id, id => wanted.Contains(id));
            _ui.SetCheckedMany(_ui.FindId(_main, "grpToppings", _ui.DefaultTimeout), state);
        }

        private void FillCustomer(SeedOrder o)
        {
            _ui.SetText(_main, "txtFirstName", o.FirstName);
            _ui.SetText(_main, "txtLastName", o.LastName);
            _ui.SetText(_main, "txtAddress", o.Street);
            _ui.SetText(_main, "txtCity", o.City);
            _ui.SelectCombo(_main, "cboRegion", o.Region);
            _ui.SetText(_main, "txtPostalCode", o.Postal);
            _ui.SetText(_main, "txtContactNo", o.Phone);
        }

        private void ApplyPromo(string code)
        {
            _ui.SetText(_main, "txtPromoCode", code);
            _ui.ClickId(_main, "btnApplyPromo");
            AutomationElement status = _ui.FindId(_main, "lblPromoStatus", _ui.DefaultTimeout);
            _ui.WaitUntil(() => Ui.Collapse(Ui.TextOf(status)).Length > 0, _pacing.DialogWaitSeconds, "the promo status text");
            _log.Info("promo status: " + Ui.Collapse(Ui.TextOf(status)));
        }

        private void Pay(SeedOrder o)
        {
            if (o.ExpectedTotal.HasValue)
            {
                string expected = "$" + o.ExpectedTotal.Value.ToString("0.00", CultureInfo.InvariantCulture);
                string actual = Ui.Collapse(Ui.TextOf(_ui.FindId(_main, "txtAmountDue", _ui.DefaultTimeout)));
                _log.Assert("seed" + o.Number + ".amountDue", expected, actual);
            }

            _ui.SelectCombo(_main, "cboPaymentMethod", o.PaymentMethod);
            if (o.PaymentReference != null)
                _ui.SetText(_main, "txtCardOrPromo", o.PaymentReference);
            _ui.SetText(_main, "txtAmountPaid", o.AmountPaid.ToString("0.00", CultureInfo.InvariantCulture));
            _ui.ClickId(_main, "btnPay");

            if (o.ExpectedTotal.HasValue)
            {
                string expectedChange = "$" + (o.AmountPaid - o.ExpectedTotal.Value).ToString("0.00", CultureInfo.InvariantCulture);
                AutomationElement change = _ui.FindId(_main, "txtChange", _ui.DefaultTimeout);
                _ui.WaitUntil(() => Ui.Collapse(Ui.TextOf(change)).Length > 0, _pacing.DialogWaitSeconds, "the change amount");
                _log.Assert("seed" + o.Number + ".change", expectedChange, Ui.Collapse(Ui.TextOf(change)));
            }
        }

        // ------------------------------------------------------------------ exit

        private void ExitApp()
        {
            _log.Info("-- exit");
            SelectTab("Place Your Order");
            using (_ui.Expect("Exit"))
            {
                _ui.ClickId(_main, "btnExit");
                _ui.DismissMessageBox("Exit", "Yes");
            }
            if (!_app.Process.WaitForExit((int)(_pacing.ProcessExitSeconds * 1000))) throw new DriverFailure("The app did not exit after Exit/Yes.");
            _log.Info("app exited with code " + _app.Process.ExitCode);
        }
    }
}
