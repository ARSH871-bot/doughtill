using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace DemoDriver
{
    /// <summary>
    /// Safety guard: before every action the cursor must still be where the driver left it (+-3 px) and the
    /// foreground window must belong to the app (main window or one of its dialogs). Otherwise the run aborts.
    /// </summary>
    internal sealed class InputGuard
    {
        public const int CursorTolerancePx = 3;

        private readonly Pacing _pacing;
        private readonly DriverLog _log;

        public int AppPid;
        public Point? LastDriverPosition;

        public InputGuard(Pacing pacing, DriverLog log)
        {
            _pacing = pacing;
            _log = log;
        }

        /// <summary>Titles of the app's open dialogs besides the main window (set by <see cref="Ui"/>).</summary>
        public Func<List<string>> AppWindowTitles;

        private readonly List<string> _expected = new List<string>();

        /// <summary>
        /// Declares dialogs (by title prefix) that the current step expects. Any other app dialog aborts the run.
        /// Dispose the returned scope when the step is over.
        /// </summary>
        public IDisposable Expect(params string[] titles)
        {
            lock (_expected) { _expected.AddRange(titles); }
            return new Scope(() => { lock (_expected) { foreach (string t in titles) _expected.Remove(t); } });
        }

        private sealed class Scope : IDisposable
        {
            private readonly Action _onDispose;
            public Scope(Action onDispose) { _onDispose = onDispose; }
            public void Dispose() { _onDispose(); }
        }

        /// <summary>
        /// Full check before an action: cursor still where the driver left it (+-3 px), foreground is the app, and no
        /// dialog is open that the current step did not declare. Throws <see cref="GuardAbortException"/> (input) or
        /// <see cref="DriverFailure"/> (unexpected dialog).
        /// </summary>
        public void Check(string what)
        {
            CheckQuick(what);
            CheckDialogs(what);
        }

        /// <summary>Cursor and foreground only (cheap; used inside typing bursts).</summary>
        public void CheckQuick(string what)
        {
            CheckCursor(what);
            if (AppPid == 0) return;

            var sw = Stopwatch.StartNew();
            while (true)
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg != IntPtr.Zero && Native.WindowProcessId(fg) == (uint)AppPid) return;
                if (sw.Elapsed.TotalSeconds >= _pacing.ForegroundGraceSeconds)
                {
                    string title = fg == IntPtr.Zero ? "(none)" : Native.WindowTitle(fg);
                    throw new GuardAbortException("Foreground window is not the app (it is '" + title + "', pid " +
                                                  Native.WindowProcessId(fg) + ") before: " + what);
                }
                Thread.Sleep(_pacing.ForegroundPollMs);
                CheckCursor(what);
            }
        }

        /// <summary>Aborts when an app dialog is open that the current step did not declare (short grace for a closing dialog).</summary>
        public void CheckDialogs(string what)
        {
            Func<List<string>> lister = AppWindowTitles;
            if (lister == null) return;

            var sw = Stopwatch.StartNew();
            while (true)
            {
                string offender = null;
                foreach (string title in lister())
                {
                    bool ok;
                    lock (_expected) { ok = _expected.Any(e => TitleMatches(title, e)); }
                    if (!ok) { offender = title; break; }
                }
                if (offender == null) return;
                if (sw.Elapsed.TotalSeconds >= _pacing.DialogGraceSeconds)
                    throw new DriverFailure("Unexpected dialog '" + offender + "' is open before: " + what);
                Thread.Sleep(_pacing.DialogPollMs);
            }
        }

        /// <summary>A declared title is a prefix, or a pattern with * wildcards (matched against the whole title) for titles with a variable middle.</summary>
        internal static bool TitleMatches(string title, string pattern)
        {
            if (pattern.IndexOf('*') < 0) return title.StartsWith(pattern, StringComparison.Ordinal);
            string rx = "^" + string.Join(".*", pattern.Split('*').Select(System.Text.RegularExpressions.Regex.Escape)) + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(title, rx, System.Text.RegularExpressions.RegexOptions.Singleline);
        }

        public void CheckCursor(string what)
        {
            if (LastDriverPosition == null) return;
            Point now = Native.CursorPosition();
            Point was = LastDriverPosition.Value;
            if (Math.Abs(now.X - was.X) > CursorTolerancePx || Math.Abs(now.Y - was.Y) > CursorTolerancePx)
                throw new GuardAbortException("The mouse was moved by someone (driver left it at " + was.X + "," + was.Y +
                                              ", it is at " + now.X + "," + now.Y + ") before: " + what);
        }
    }

    /// <summary>
    /// Enforces the pacing rule "hold at least HoldAfterResultSeconds after every visible result": the pass marks a result
    /// (a total changes, a dialog or tab opens, a row appears); the next input action waits until the hold has passed, and the
    /// shortest hold actually given is kept for the pacing summary.
    /// </summary>
    internal sealed class ResultGate
    {
        private readonly Pacing _pacing;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastResult;
        private bool _pending;

        public double ShortestHold = double.MaxValue;
        public int Results;

        public ResultGate(Pacing pacing)
        {
            _pacing = pacing;
        }

        public void Mark()
        {
            lock (this) { _lastResult = _clock.Elapsed.TotalSeconds; _pending = true; }
        }

        public void BeforeAction()
        {
            double wait;
            lock (this)
            {
                if (!_pending) return;
                wait = _pacing.HoldAfterResultSeconds - (_clock.Elapsed.TotalSeconds - _lastResult);
            }
            if (wait > 0) Thread.Sleep(TimeSpan.FromSeconds(wait));
            lock (this)
            {
                if (!_pending) return;
                double held = _clock.Elapsed.TotalSeconds - _lastResult;
                if (held < ShortestHold) ShortestHold = held;
                Results++;
                _pending = false;
            }
        }
    }

    /// <summary>Visible, human-paced mouse and keyboard input through SendInput.</summary>
    internal sealed class InputDriver
    {
        private readonly Pacing _pacing;
        private readonly InputGuard _guard;
        private readonly DriverLog _log;

        public InputGuard Guard { get { return _guard; } }

        private readonly ResultGate _gate;
        private readonly Stopwatch _busyClock = Stopwatch.StartNew();

        public InputDriver(Pacing pacing, InputGuard guard, DriverLog log)
        {
            _pacing = pacing;
            _guard = guard;
            _log = log;
            _gate = new ResultGate(pacing);
        }

        public void MoveTo(Point target, string what)
        {
            double t0 = Begin();
            MoveToImpl(target, what);
            End(t0);
        }

        public void Click(Point target, string what)
        {
            double t0 = Begin();
            ClickImpl(target, what);
            End(t0);
        }

        public void RightClick(Point target, string what)
        {
            double t0 = Begin();
            RightClickImpl(target, what);
            End(t0);
        }

        public void DoubleClick(Point target, string what)
        {
            double t0 = Begin();
            DoubleClickImpl(target, what);
            End(t0);
        }

        public void Drag(Point from, Point to, string what)
        {
            double t0 = Begin();
            DragImpl(from, to, what);
            End(t0);
        }

        public void Wheel(Point at, int notches, string what)
        {
            double t0 = Begin();
            WheelImpl(at, notches, what);
            End(t0);
        }

        public void TypeText(string text, string what)
        {
            double t0 = Begin();
            TypeTextImpl(text, what);
            End(t0);
        }

        public void PressChord(string chord)
        {
            double t0 = Begin();
            PressChordImpl(chord);
            End(t0);
        }

        /// <summary>Visible-result gate: an action that follows a visible result waits until the hold has passed.</summary>
        public ResultGate Gate { get { return _gate; } }

        /// <summary>Raised after every input action with how long the cursor or keyboard was busy (seconds); feeds the dead-air metric.</summary>
        public event Action<double> Busy;

        private double Begin()
        {
            _gate.BeforeAction();
            return _busyClock.Elapsed.TotalSeconds;
        }

        private void End(double t0)
        {
            Action<double> h = Busy;
            if (h != null) h(_busyClock.Elapsed.TotalSeconds - t0);
        }

        // ------------------------------------------------------------ mouse

        private void MoveToImpl(Point target, string what)
        {
            MoveTo(target, what, false);
        }

        /// <param name="dragging">
        /// During a window-corner drag Windows runs its own size loop and the foreground window is no longer reported as
        /// the app's; only the cursor is guarded then (the button is held, nobody else can click).
        /// </param>
        private void MoveTo(Point target, string what, bool dragging)
        {
            if (dragging) _guard.CheckCursor("move to " + what);
            else _guard.Check("move to " + what);

            Point start = Native.CursorPosition();
            double dist = Math.Sqrt(Math.Pow(target.X - start.X, 2) + Math.Pow(target.Y - start.Y, 2));
            if (dist >= 1)
            {
                double seconds = _pacing.MoveSeconds(dist);
                int steps = Math.Max(2, (int)(seconds / _pacing.MoveStepSeconds));
                var sw = Stopwatch.StartNew();
                Point prev = start;
                for (int i = 1; i <= steps; i++)
                {
                    // somebody grabbing the mouse mid-move: the cursor is not where the previous step left it
                    Point now = Native.CursorPosition();
                    if (Math.Abs(now.X - prev.X) > InputGuard.CursorTolerancePx || Math.Abs(now.Y - prev.Y) > InputGuard.CursorTolerancePx)
                        throw new GuardAbortException("The mouse was moved by someone during a move to " + what);

                    double t = (double)i / steps;
                    double eased = t * t * (3 - 2 * t); // smoothstep
                    int x = (int)Math.Round(start.X + (target.X - start.X) * eased);
                    int y = (int)Math.Round(start.Y + (target.Y - start.Y) * eased);
                    SendAbsoluteMove(x, y);
                    prev = new Point(x, y);
                    // wait until the step's share of the duration has elapsed
                    double due = seconds * t;
                    while (sw.Elapsed.TotalSeconds < due) Thread.Sleep(1);
                }
            }
            else
            {
                SendAbsoluteMove(target.X, target.Y);
            }

            Thread.Sleep((int)_pacing.MoveSettleMs);
            _guard.LastDriverPosition = Native.CursorPosition();
        }

        private void ClickImpl(Point target, string what)
        {
            MoveTo(target, what);
            Hover();
            _guard.Check("press click on " + what);
            _log.Action("click " + what + " @" + target.X + "," + target.Y);
            ButtonPress(Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_LEFTUP);
            Settle();
        }

        private void RightClickImpl(Point target, string what)
        {
            MoveTo(target, what);
            Hover();
            _guard.Check("press right-click on " + what);
            _log.Action("right-click " + what + " @" + target.X + "," + target.Y);
            ButtonPress(Native.MOUSEEVENTF_RIGHTDOWN, Native.MOUSEEVENTF_RIGHTUP);
            Settle();
        }

        private void DoubleClickImpl(Point target, string what)
        {
            MoveTo(target, what);
            Hover();
            _guard.Check("press double-click (1st) on " + what);
            _log.Action("double-click " + what + " @" + target.X + "," + target.Y);
            ButtonPress(Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_LEFTUP);
            Thread.Sleep((int)_pacing.DoubleClickGapMs);
            _guard.CheckQuick("press double-click (2nd) on " + what);
            ButtonPress(Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_LEFTUP);
            Settle();
        }

        /// <summary>Presses the left button at one point, moves (eased, visible) to another and releases there.</summary>
        private void DragImpl(Point from, Point to, string what)
        {
            MoveTo(from, what + " (grab)");
            Hover();
            _guard.Check("press drag on " + what);
            _log.Action("drag " + what + " " + from.X + "," + from.Y + " -> " + to.X + "," + to.Y);
            Send(MouseEvent(Native.MOUSEEVENTF_LEFTDOWN));
            Thread.Sleep((int)_pacing.ClickHoldMs);
            _guard.LastDriverPosition = Native.CursorPosition();
            try
            {
                MoveTo(to, what + " (drag)", true);
            }
            finally
            {
                Send(MouseEvent(Native.MOUSEEVENTF_LEFTUP));
            }
            Settle();
        }

        /// <summary>Turns the mouse wheel over a point (negative notches scroll down).</summary>
        private void WheelImpl(Point at, int notches, string what)
        {
            MoveTo(at, what);
            _guard.Check("wheel over " + what);
            _log.Action("wheel " + notches + " over " + what);
            var inp = new Native.INPUT { type = Native.INPUT_MOUSE };
            inp.u.mi.dwFlags = Native.MOUSEEVENTF_WHEEL;
            inp.u.mi.mouseData = notches * 120;
            Send(inp);
            Settle();
        }

        private void ButtonPress(uint down, uint up)
        {
            Send(MouseEvent(down));
            Thread.Sleep((int)_pacing.ClickHoldMs);
            Send(MouseEvent(up));
        }

        private void Hover()
        {
            Thread.Sleep((int)(_pacing.HoverBeforeClickSeconds * 1000));
        }

        private void Settle()
        {
            Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
            _guard.LastDriverPosition = Native.CursorPosition();
        }

        // ------------------------------------------------------------ keyboard

        /// <summary>Types text character by character at human pace (never pastes).</summary>
        private void TypeTextImpl(string text, string what)
        {
            _guard.Check("type into " + what);
            _log.Action("type '" + text + "' into " + what);
            int n = 0;
            foreach (char c in text)
            {
                if (++n % 6 == 0) _guard.CheckQuick("typing into " + what);
                Send(UnicodeKey(c, false), UnicodeKey(c, true));
                Thread.Sleep((int)_pacing.TypeMsPerChar);
            }
            Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
        }

        /// <summary>Sends a key chord such as "F1", "Ctrl+A", "Alt+R", "Tab", "Enter".</summary>
        private void PressChordImpl(string chord)
        {
            _guard.Check("press " + chord);
            _log.Action("press " + chord);
            string[] parts = chord.Split('+');
            var vks = parts.Select(VirtualKey).ToArray();
            foreach (ushort vk in vks) Send(VkKey(vk, false));
            Thread.Sleep((int)_pacing.KeyHoldMs);
            foreach (ushort vk in vks.Reverse()) Send(VkKey(vk, true));
            Thread.Sleep((int)(_pacing.PostActionSettleSeconds * 1000));
        }

        /// <summary>
        /// Selects the whole line of the focused single-line text box (Home, then Shift+End). A WinForms TextBox does not
        /// handle Ctrl+A, so typing over existing text would append to it.
        /// </summary>
        public void SelectLine()
        {
            PressChord("Home");
            PressChord("Shift+End");
        }

        private static bool IsExtendedKey(ushort vk)
        {
            // Navigation keys are "extended" keys; without the flag Windows may treat them as the numeric keypad.
            return vk == 0x24 || vk == 0x23 || vk == 0x25 || vk == 0x26 || vk == 0x27 || vk == 0x28 || vk == 0x2E || vk == 0x2D || vk == 0x21 || vk == 0x22;
        }

        internal static ushort VirtualKey(string name)
        {
            switch (name.Trim().ToLowerInvariant())
            {
                case "ctrl": case "control": return 0x11;
                case "alt": return 0x12;
                case "shift": return 0x10;
                case "tab": return 0x09;
                case "enter": case "return": return 0x0D;
                case "esc": case "escape": return 0x1B;
                case "space": return 0x20;
                case "delete": case "del": return 0x2E;
                case "back": case "backspace": return 0x08;
                case "home": return 0x24;
                case "end": return 0x23;
                case "up": return 0x26;
                case "down": return 0x28;
                case "left": return 0x25;
                case "right": return 0x27;
            }

            string n = name.Trim();
            if (n.Length >= 2 && (n[0] == 'F' || n[0] == 'f'))
            {
                int f;
                if (int.TryParse(n.Substring(1), out f) && f >= 1 && f <= 12) return (ushort)(0x6F + f);
            }
            if (n.Length == 1)
            {
                char c = char.ToUpperInvariant(n[0]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return c;
            }
            throw new UsageException("Unknown key '" + name + "'");
        }

        // ------------------------------------------------------------ SendInput plumbing

        private static void SendAbsoluteMove(int x, int y)
        {
            int vx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
            int vy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int vw = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN);
            int vh = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
            var inp = new Native.INPUT { type = Native.INPUT_MOUSE };
            inp.u.mi.dx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
            inp.u.mi.dy = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
            inp.u.mi.dwFlags = Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK;
            Send(inp);
        }

        private static Native.INPUT MouseEvent(uint flags)
        {
            var inp = new Native.INPUT { type = Native.INPUT_MOUSE };
            inp.u.mi.dwFlags = flags;
            return inp;
        }

        private static Native.INPUT UnicodeKey(char c, bool up)
        {
            var inp = new Native.INPUT { type = Native.INPUT_KEYBOARD };
            inp.u.ki.wVk = 0;
            inp.u.ki.wScan = c;
            inp.u.ki.dwFlags = Native.KEYEVENTF_UNICODE | (up ? Native.KEYEVENTF_KEYUP : 0);
            return inp;
        }

        private static Native.INPUT VkKey(ushort vk, bool up)
        {
            var inp = new Native.INPUT { type = Native.INPUT_KEYBOARD };
            inp.u.ki.wVk = vk;
            inp.u.ki.dwFlags = (up ? Native.KEYEVENTF_KEYUP : 0) | (IsExtendedKey(vk) ? Native.KEYEVENTF_EXTENDEDKEY : 0);
            return inp;
        }

        private static void Send(params Native.INPUT[] inputs)
        {
            uint sent = Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
            if (sent != inputs.Length)
                throw new DriverFailure("SendInput sent " + sent + " of " + inputs.Length + " events (error " + Marshal.GetLastWin32Error() + "). Is another process blocking input?");
        }
    }
}
