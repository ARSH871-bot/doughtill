using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    internal sealed partial class RecordPass
    {
        private AutomationElement _settings;
        private AutomationElement _settingsTable;

        // ------------------------------------------------------------------ scene 7: settings

        /// <summary>Scrolls the grid (with the mouse wheel, visibly) until the row is in view, then reads its Value cell.</summary>
        private string SettingValue(string label)
        {
            AutomationElement cell = _ui.SettingsValueCell(_settingsTable, label);
            _ui.ScrollWithin(cell, _settingsTable, 42, "setting '" + label + "'");
            return Ui.Collapse(Ui.TextOf(_ui.SettingsValueCell(_settingsTable, label)));
        }

        private void Scene7()
        {
            IDisposable scope = _ui.Expect(SettingsTitle);
            try
            {
                _n.Line("s7-01", () =>
                {
                    using (_ui.Expect(LoginTitle))
                    {
                        _ui.Click(_ui.FindButton(_main, "Settings", true, _ui.DefaultTimeout), "toolbar Settings");
                        OptionalPin();
                    }
                    _settings = _ui.Window(SettingsTitle, _ui.DefaultTimeout);
                    DumpIfAsked(_settings, "settings");
                    _settingsTable = _ui.FindName(_settings, "DataGridView", ControlType.Table, _ui.DefaultTimeout);
                    Eq("settings.shopName", () => SettingValue("Shop Name (receipt header)"));
                    Eq("settings.shopAddress", () => SettingValue("Shop Address (receipt header)"));
                    Eq("settings.gstNumber", () => SettingValue("GST Number (8 or 9 digits, optional)"));
                });

                _n.Line("s7-02", () =>
                {
                    Eq("settings.priceLarge", () => SettingValue("Pizza Price - Large ($)"));
                    Hold();
                });

                _n.Line("s7-03", () =>
                {
                    Eq("settings.pinPlaceholder", () => SettingValue("Staff PIN (leave blank to disable)"));
                    Hold();
                });

                _n.Line("s7-04", () =>
                {
                    AutomationElement status = _ui.FindId(_settings, "lblBackupStatus", _ui.DefaultTimeout);
                    // Never rest the cursor on this label: its tooltip shows the backups folder path. The cursor waits on
                    // empty panel space beside the Save/Cancel buttons instead (below the label, no tooltip there).
                    AutomationElement save = _ui.FindButton(_settings, "Save Changes", false, _ui.DefaultTimeout);
                    Rectangle sbnd = Ui.Bounds(save);
                    _ui.HoverAt(new Point(sbnd.Left - 220, sbnd.Y + sbnd.Height / 2), "empty space beside the buttons (not the backup label: tooltip shows a path)");
                    Eq("settings.backupStatus", () => Ui.TextOf(status));
                });

                _n.Line("s7-05", () =>
                {
                    Hold();
                    _ui.ClickButton(_settings, "Cancel");
                    if (!_ui.WindowGone(SettingsTitle, _pacing.WindowWaitSeconds)) throw new DriverFailure("The Settings window did not close.");
                });
            }
            finally
            {
                scope.Dispose();
            }
        }

        // ------------------------------------------------------------------ scene 8: fits every screen

        private const double MinLogicalWidth = 1000;
        private const double MinLogicalHeight = 640;
        private const int SizeTolerancePx = 24; // the window rectangle includes the invisible resize border

        private static double SystemScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                return g.DpiX / 96.0;
        }

        private void Scene8()
        {
            _n.Line("s8-01", () =>
            {
                // The window stops covering the work area now: the stage must be directly under it (review C1).
                _stage.PlaceBelowApp(_app.Process.Id, "scene 8 restores the window");
                _ui.ClickTitleButton(_main, "Restore");
                _ui.WaitUntil(() => { Rectangle b = Ui.Bounds(_main); return b.Width < _stage.WorkArea.Width - 40 || b.Height < _stage.WorkArea.Height - 40; }, _pacing.WindowWaitSeconds, "the window to be restored");
                CheckStage("scene8-restored");
                DragToMinimumSize();
                CheckStage("scene8-min-size");
            });

            _n.Line("s8-02", () =>
            {
                AutomationElement cards = _ui.FindId(_main, "flpOrderCards", _ui.DefaultTimeout);
                Rectangle r = Ui.Bounds(cards);
                var at = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
                _input.Wheel(at, -3, "order cards");
                Thread.Sleep(TimeSpan.FromSeconds(_pacing.HoverOverSeconds));
                _input.Wheel(at, -3, "order cards");
                Thread.Sleep(TimeSpan.FromSeconds(_pacing.HoverOverSeconds));
                _input.Wheel(at, 6, "order cards");
            });

            _n.Line("s8-03", () =>
            {
                AssertEverythingReachable();
            });

            _n.Line("s8-04", () =>
            {
                _ui.ClickTitleButton(_main, "Maximize");
                _ui.WaitUntil(() =>
                {
                    Rectangle b = Ui.Bounds(_main);
                    return b.Width >= _stage.WorkArea.Width - 20 && b.Height >= _stage.WorkArea.Height - 20;
                }, _pacing.WindowWaitSeconds, "the window to be maximized again");
                CheckStage("scene8-maximized");
            });

            // The one Exit click of the whole video ends the recorded part (the closing card is rendered afterwards).
            ExitApp();
        }

        /// <summary>Drags the bottom-right corner of the restored window inwards until the window stops at its minimum size.</summary>
        private void DragToMinimumSize()
        {
            Rectangle b = Ui.Bounds(_main);
            double scale = SystemScale();
            int minW = (int)Math.Round(MinLogicalWidth * scale);
            int minH = (int)Math.Round(MinLogicalHeight * scale);
            DragCornerInward(b, minW, minH);

            Rectangle after = Ui.Bounds(_main);
            if (Math.Abs(after.Width - minW) > SizeTolerancePx || Math.Abs(after.Height - minH) > SizeTolerancePx)
            {
                _log.Warn("the window is " + after.Width + "x" + after.Height + " after the drag; the minimum is " + minW + "x" + minH + ". Trying a second drag.");
                DragCornerInward(after, minW, minH);
                after = Ui.Bounds(_main);
            }

            string expected = _sb.Expect("scene8.minSize");
            string actual = after.Width + "x" + after.Height + " physical pixels (expected about " + minW + "x" + minH + " at " + (int)Math.Round(scale * 100) + "%)";
            bool ok = Math.Abs(after.Width - minW) <= SizeTolerancePx && Math.Abs(after.Height - minH) <= SizeTolerancePx;
            _log.AssertThat("scene8.minSize", ok, expected, actual, "within " + SizeTolerancePx + " px of the logical minimum scaled to the display");
        }

        /// <summary>
        /// Drags a corner of the restored window inwards. The bottom-right corner is used when it lies inside the work area; a
        /// restored window often reaches under the taskbar, and then the top-left corner is grabbed instead (the window clamps
        /// at its minimum size, the cursor goes on a little further).
        /// </summary>
        private void DragCornerInward(Rectangle b, int minW, int minH)
        {
            const int Grip = 3;     // inside the window rectangle, on the resize border
            const int Overshoot = 60;
            if (b.Bottom - Grip < _stage.WorkArea.Bottom - 6 && b.Right - Grip < _stage.WorkArea.Right - 6)
            {
                _input.Drag(new Point(b.Right - Grip, b.Bottom - Grip), new Point(b.Left + minW - Overshoot, b.Top + minH - Overshoot), "window corner");
            }
            else
            {
                _input.Drag(new Point(b.Left + Grip, b.Top + Grip), new Point(b.Right - minW + Overshoot, b.Bottom - minH + Overshoot), "window corner");
            }
        }

        /// <summary>The action buttons and the toolbar buttons must be on screen (and inside the window) at the minimum size.</summary>
        private void AssertEverythingReachable()
        {
            Rectangle win = Ui.Bounds(_main);
            var bad = new List<string>();
            var toHover = new List<AutomationElement>();

            Action<string, AutomationElement> check = (name, el) =>
            {
                Rectangle r = Ui.Bounds(el);
                bool inside = r.Left >= win.Left - 2 && r.Top >= win.Top - 2 && r.Right <= win.Right + 2 && r.Bottom <= win.Bottom + 2;
                if (Ui.IsOffscreen(el) || !inside) bad.Add(name);
                else toHover.Add(el);
            };

            foreach (string id in new[] { "btnAddPizzaToCart", "btnConfirmOrder" })
                check(id, _ui.FindId(_main, id, _ui.DefaultTimeout));
            foreach (string name in new[] { "Order History", "Sales Report", "End of Day", "About" })
                check(name, _ui.FindButton(_main, name, false, _ui.DefaultTimeout));
            check("Settings", _ui.FindButton(_main, "Settings", true, _ui.DefaultTimeout));

            string expected = _sb.Expect("scene8.visible");
            string actual = bad.Count == 0
                ? "btnAddPizzaToCart, btnConfirmOrder, toolbar buttons Order History, Sales Report, End of Day, Settings, About all report IsOffscreen = false"
                : "not reachable: " + string.Join(", ", bad);
            _log.AssertThat("scene8.visible", bad.Count == 0, expected, actual, "equals");

            // Point at what the narration says stays in view: the action bar and the toolbar.
            // (every button is asserted above; the cursor visits the action bar and two toolbar ends, which is what the voice says)
            foreach (AutomationElement el in toHover.Where((e, i) => i == 0 || i == 1 || i == 2 || i == toHover.Count - 1))
                _ui.HoverOver(el, "visible control");
        }
    }
}
