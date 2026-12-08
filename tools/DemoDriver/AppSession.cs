using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    /// <summary>The launched app: process, main window and the UI helper bound to it.</summary>
    internal sealed class AppSession
    {
        public Process Process;
        public Ui Ui;
        public AutomationElement Main;
        public IntPtr MainHandle;

        /// <summary>
        /// Launches the app with PIZZAEXPRESS_DATA_DIR set, waits for its main window, maximizes it and brings it to the foreground.
        /// </summary>
        public static AppSession Launch(string exePath, string dataDir, Pacing pacing, InputGuard guard, InputDriver input, DriverLog log, StageWindow stage,
            DemoDataCheck dataCheck)
        {
            AppSession s = Begin(exePath, dataDir, pacing, guard, input, log, dataCheck);
            s.AwaitMain(pacing, guard, log, stage);
            return s;
        }

        /// <summary>
        /// Starts the process (the recorded pass meets the PIN login dialog before the main window exists), waits for its first
        /// window and proves it uses the demo data folder before anything is typed or clicked (review I2).
        /// </summary>
        public static AppSession Begin(string exePath, string dataDir, Pacing pacing, InputGuard guard, InputDriver input, DriverLog log,
            DemoDataCheck dataCheck)
        {
            var psi = new ProcessStartInfo(exePath)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exePath),
            };
            psi.EnvironmentVariables["PIZZAEXPRESS_DATA_DIR"] = dataDir;

            bool demoDbBefore = dataCheck.DemoDbExists();
            log.Action("launch app with PIZZAEXPRESS_DATA_DIR set to the demo data folder");
            Process p = Process.Start(psi);
            if (p == null) throw new DriverFailure("The app did not start.");

            var s = new AppSession { Process = p };
            guard.AppPid = p.Id;
            s.Ui = new Ui(p, pacing, input, log);

            // The app opens its database before it shows any window; its first window means start-up has run.
            s.WaitForFirstWindow(pacing.LaunchWaitSeconds);
            dataCheck.Verify(s, demoDbBefore);
            return s;
        }

        private void WaitForFirstWindow(double timeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                if (Process.HasExited) throw new DriverFailure("The app exited during start-up (exit code " + Process.ExitCode + ").");
                if (Native.VisibleWindowsOfProcess(Process.Id).Any(w => !string.IsNullOrEmpty(w.Value))) return;
                if (sw.Elapsed.TotalSeconds >= timeoutSeconds) throw new DriverFailure("The app showed no window within " + timeoutSeconds + " s of starting.");
                Thread.Sleep(100);
            }
        }

        /// <summary>Waits for the main window, maximizes it, brings it to the front and puts the stage directly under it.</summary>
        public void AwaitMain(Pacing pacing, InputGuard guard, DriverLog log, StageWindow stage)
        {
            AppSession s = this;
            Process p = Process;
            s.Main = s.Ui.MainWindow(pacing.LaunchWaitSeconds);
            s.MainHandle = new IntPtr(s.Main.Current.NativeWindowHandle);
            s.Ui.MainHandle = s.MainHandle;
            log.Info("main window found: '" + Ui.SafeName(s.Main) + "' (pid " + p.Id + ")");

            // The window must not be left minimized or half-sized: maximize it through UI Automation, then foreground.
            object pat;
            if (s.Main.TryGetCurrentPattern(WindowPattern.Pattern, out pat))
            {
                var wp = (WindowPattern)pat;
                if (wp.Current.WindowVisualState != WindowVisualState.Maximized)
                    wp.SetWindowVisualState(WindowVisualState.Maximized);
            }
            Native.ForceForeground(s.MainHandle);

            s.Ui.WaitUntil(() => Native.GetForegroundWindow() == s.MainHandle, pacing.LongWaitSeconds, "the app window to become the foreground window");
            s.Ui.WaitUntil(() =>
            {
                Rectangle b = Ui.Bounds(s.Main);
                return b.Width >= stage.WorkArea.Width - 20 && b.Height >= stage.WorkArea.Height - 20;
            }, 10, "the app window to fill the work area");
            // Directly under the app, never HWND_BOTTOM: no other window may sit between them (scene 8 restores the window).
            stage.PlaceBelowApp(p.Id, "main window up and in front");
            Thread.Sleep((int)pacing.LaunchSettleMs);
            log.Info("app window bounds " + Ui.Bounds(s.Main) + " (work area " + stage.WorkArea + ")");

            guard.LastDriverPosition = Native.CursorPosition();
        }

        /// <summary>Ends the app the polite way only when the caller says so; otherwise leaves it for inspection.</summary>
        public void KillIfRunning()
        {
            try { if (Process != null && !Process.HasExited) Process.Kill(); }
            catch (Exception) { /* gone */ }
        }
    }

    /// <summary>On a failure: screenshot plus a UIA dump of the foreground window; nothing is closed.</summary>
    internal sealed class FailureReporter
    {
        private readonly string _outDir;
        private readonly DriverLog _log;
        private int _count;

        public Ui Ui;

        public FailureReporter(string outDir, DriverLog log)
        {
            _outDir = outDir;
            _log = log;
        }

        public void Capture(string reason)
        {
            _count++;
            string png = Path.Combine(_outDir, "fail-" + _count + ".png");
            string txt = Path.Combine(_outDir, "fail-" + _count + "-ui.txt");
            try
            {
                int vx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
                int vy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
                int vw = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN);
                int vh = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
                using (var bmp = new Bitmap(vw, vh))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(vx, vy, 0, 0, bmp.Size);
                    bmp.Save(png, ImageFormat.Png);
                }
                _log.Error("screenshot saved: fail-" + _count + ".png");
            }
            catch (Exception ex)
            {
                _log.Error("screenshot failed: " + ex.Message);
            }

            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Failure: " + reason);
                IntPtr fg = Native.GetForegroundWindow();
                sb.AppendLine("Foreground window: '" + (fg == IntPtr.Zero ? "(none)" : Native.WindowTitle(fg)) + "' pid " + Native.WindowProcessId(fg));
                if (Ui != null) sb.AppendLine("App windows: " + Ui.TopWindowSummary());
                sb.AppendLine("---- UIA tree of the foreground window ----");
                if (fg != IntPtr.Zero)
                    sb.Append(Ui.DumpTree(AutomationElement.FromHandle(fg), 16, 1500));
                File.WriteAllText(txt, sb.ToString());
                _log.Error("UIA dump saved: fail-" + _count + "-ui.txt");
            }
            catch (Exception ex)
            {
                _log.Error("UIA dump failed: " + ex.Message);
            }
        }
    }
}
