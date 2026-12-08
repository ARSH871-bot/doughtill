using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DemoDriver
{
    /// <summary>
    /// Proves the abort guard works before any real run: the cursor is moved "by someone" (SetCursorPos from another
    /// thread) and the foreground check is pointed at a process that is not in the foreground. Only the cursor moves;
    /// nothing is clicked and no app is launched.
    /// </summary>
    internal static class GuardSelfTest
    {
        public static void Run(DriverLog log, string testRealDb)
        {
            Pacing pacing = Pacing.Fast();
            pacing.ForegroundGraceSeconds = 0.4;
            var guard = new InputGuard(pacing, log);
            var input = new InputDriver(pacing, guard, log);

            Point home = new Point(400, 400);
            Native.SetCursorPos(home.X, home.Y);
            Thread.Sleep(100);
            guard.LastDriverPosition = Native.CursorPosition();

            // 1. cursor unchanged: passes
            guard.Check("self-test baseline");
            log.Info("guard self-test 1/9 PASS: untouched cursor is accepted");

            // 2. cursor moved by 60 px between actions: must abort
            Native.SetCursorPos(home.X + 60, home.Y);
            Thread.Sleep(50);
            Expect<GuardAbortException>(() => guard.Check("self-test cursor"), "moved cursor");
            log.Info("guard self-test 2/9 PASS: a moved cursor aborts");

            // 3. within tolerance (+-3 px) is accepted
            guard.LastDriverPosition = Native.CursorPosition();
            Point p = Native.CursorPosition();
            Native.SetCursorPos(p.X + 2, p.Y - 2);
            Thread.Sleep(50);
            guard.Check("self-test tolerance");
            log.Info("guard self-test 3/9 PASS: +-2 px jitter is tolerated");

            // 4. foreground not the app: pretend the app is a process that is not in the foreground
            guard.AppPid = Process.GetCurrentProcess().Id;
            guard.LastDriverPosition = Native.CursorPosition();
            Expect<GuardAbortException>(() => guard.Check("self-test foreground"), "foreground lost");
            guard.AppPid = 0;
            log.Info("guard self-test 4/9 PASS: a foreground window that is not the app aborts");

            // 5. mouse grabbed in the middle of a long eased move
            pacing = Pacing.Full();
            guard = new InputGuard(pacing, log);
            input = new InputDriver(pacing, guard, log);
            Native.SetCursorPos(200, 200);
            Thread.Sleep(100);
            guard.LastDriverPosition = Native.CursorPosition();
            var thief = new Thread(() =>
            {
                Thread.Sleep(150);
                // a hand grabbing the mouse: it keeps pulling the cursor for a while (a single poke can race with an in-flight SendInput)
                for (int k = 0; k < 20; k++) { Native.SetCursorPos(900 + k * 3, 700); Thread.Sleep(10); }
            });
            thief.Start();
            Expect<GuardAbortException>(() => input.MoveTo(new Point(1500, 300), "self-test target"), "mid-move interference");
            thief.Join();
            log.Info("guard self-test 5/9 PASS: grabbing the mouse in the middle of a move aborts");

            UnexpectedDialogTests(log);
            PrePressTests(log);

            if (testRealDb != null)
            {
                // The guard in Runner watches this scratch file; changing it must end the run with exit 9.
                System.IO.File.AppendAllText(testRealDb, "changed by the guard self-test");
                log.Info("guard self-test: scratch real-DB file modified; the run must now exit with code 9");
            }
        }

        private sealed class NoActivateForm : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        /// <summary>A real top-level window of THIS process stands in for an unexpected app dialog.</summary>
        private static void UnexpectedDialogTests(DriverLog log)
        {
            Pacing pacing = Pacing.Fast();
            var guard = new InputGuard(pacing, log);
            var input = new InputDriver(pacing, guard, log);
            var ui = new Ui(Process.GetCurrentProcess(), pacing, input, log);

            // No dialog open: passes.
            guard.Check("self-test no dialog");
            log.Info("guard self-test 6/9 PASS: no dialog open is accepted");

            Form dialog = null;
            var shown = new ManualResetEvent(false);
            var t = new Thread(() =>
            {
                dialog = new NoActivateForm { Text = "Unexpected Test Dialog", StartPosition = FormStartPosition.Manual, Location = new Point(50, 50), Size = new Size(260, 120), ShowInTaskbar = false };
                dialog.Shown += (s, e) => shown.Set();
                Application.Run(dialog);
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            try
            {
                if (!shown.WaitOne(10000)) throw new DriverFailure("Guard self-test: the test dialog did not appear.");
                Thread.Sleep(300);

                Expect<DriverFailure>(() => guard.Check("self-test undeclared dialog"), "an undeclared dialog");
                log.Info("guard self-test 7/9 PASS: an undeclared dialog aborts the run");

                using (ui.Expect("Unexpected Test"))
                    guard.Check("self-test declared dialog");
                log.Info("guard self-test 8/9 PASS: the same dialog is accepted when the step declares it");
            }
            finally
            {
                try { dialog.Invoke((Action)(() => dialog.Close())); } catch (Exception) { /* gone */ }
                t.Join(3000);
            }
        }

        /// <summary>A mouse touch during the hover (after the move, before the press) must stop the click.</summary>
        private static void PrePressTests(DriverLog log)
        {
            Pacing pacing = Pacing.Fast();
            pacing.HoverBeforeClickSeconds = 0.5; // long enough for the "someone" to touch the mouse
            var guard = new InputGuard(pacing, log);
            var input = new InputDriver(pacing, guard, log);
            Native.SetCursorPos(300, 300);
            Thread.Sleep(100);
            guard.LastDriverPosition = Native.CursorPosition();
            var thief = new Thread(() => { Thread.Sleep(350); Native.SetCursorPos(900, 600); });
            thief.Start();
            // Target (600,600) sits in empty desktop space only if the press is NOT sent: the guard must throw before any button event.
            Expect<GuardAbortException>(() => input.Click(new Point(600, 600), "self-test pre-press target"), "touch during hover");
            thief.Join();
            log.Info("guard self-test 9/9 PASS: a mouse touch between hover and press aborts before the click is sent");
        }

        private static void Expect<T>(Action action, string what) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }
            throw new DriverFailure("Guard self-test failed: no abort for " + what);
        }
    }
}
