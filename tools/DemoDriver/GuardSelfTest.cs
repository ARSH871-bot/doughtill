using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace DemoDriver
{
    /// <summary>
    /// Proves the abort guard works before any real run: the cursor is moved "by someone" (SetCursorPos from another
    /// thread) and the foreground check is pointed at a process that is not in the foreground. Only the cursor moves;
    /// nothing is clicked and no app is launched.
    /// </summary>
    internal static class GuardSelfTest
    {
        public static void Run(DriverLog log)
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
            log.Info("guard self-test 1/4 PASS: untouched cursor is accepted");

            // 2. cursor moved by 60 px between actions: must abort
            Native.SetCursorPos(home.X + 60, home.Y);
            Thread.Sleep(50);
            Expect<GuardAbortException>(() => guard.Check("self-test cursor"), "moved cursor");
            log.Info("guard self-test 2/4 PASS: a moved cursor aborts");

            // 3. within tolerance (+-3 px) is accepted
            guard.LastDriverPosition = Native.CursorPosition();
            Point p = Native.CursorPosition();
            Native.SetCursorPos(p.X + 2, p.Y - 2);
            Thread.Sleep(50);
            guard.Check("self-test tolerance");
            log.Info("guard self-test 3/4 PASS: +-2 px jitter is tolerated");

            // 4. foreground not the app: pretend the app is a process that is not in the foreground
            guard.AppPid = Process.GetCurrentProcess().Id;
            guard.LastDriverPosition = Native.CursorPosition();
            Expect<GuardAbortException>(() => guard.Check("self-test foreground"), "foreground lost");
            guard.AppPid = 0;
            log.Info("guard self-test 4/4 PASS: a foreground window that is not the app aborts");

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
                Native.SetCursorPos(900, 700);
            });
            thief.Start();
            Expect<GuardAbortException>(() => input.MoveTo(new Point(1500, 300), "self-test target"), "mid-move interference");
            thief.Join();
            log.Info("guard self-test 5/5 PASS: grabbing the mouse in the middle of a move aborts");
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
