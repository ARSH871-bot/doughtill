using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DemoDriver
{
    /// <summary>
    /// A plain borderless window in the storyboard brand colour that covers the primary work area, so the capture shows
    /// nothing but the stage or the app (spec D9/D10). It is never activated (WS_EX_NOACTIVATE, ShowWithoutActivation).
    /// <para>
    /// Z-order (review C1). The driver is a background process: HWND_TOP cannot raise its window above the foreground
    /// window of another process (SetWindowPos needs SetForegroundWindow permission for that), but topmost changes and
    /// moving a window down are always allowed. So:
    /// </para>
    /// <list type="bullet">
    /// <item>While the app has no window on screen (before launch, after exit) the stage is topmost (<see cref="CoverAll"/>).</item>
    /// <item>When the app is about to show a window or to take its last one away while the stage must keep covering
    /// everything (the PIN keypad before the main window exists; the Exit confirmation), the app's windows are lifted
    /// into the topmost band and the stage sits directly under them (<see cref="LiftAppAbove"/>). Whatever Windows
    /// activates when such a window closes (often the owner's editor) then comes up under the stage.</item>
    /// <item>Once the main window is up and in front, the stage goes directly under the app's lowest window and so
    /// leaves the topmost band (<see cref="PlaceBelowApp"/>): nothing can sit between the app and the stage, so a restored
    /// or shrunken app window shows only the stage around it. Never HWND_BOTTOM.</item>
    /// </list>
    /// The owner's own windows are never moved, resized, minimized or re-ordered; only the stage and the app's windows are.
    /// </summary>
    internal sealed class StageWindow : IDisposable
    {
        private sealed class StageForm : Form
        {
            private const int WS_EX_NOACTIVATE = 0x08000000;
            private const int WS_EX_TOOLWINDOW = 0x00000080;

            protected override bool ShowWithoutActivation
            {
                get { return true; }
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                    return cp;
                }
            }
        }

        private const uint KeepPlace = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;

        private Form _form;
        private Thread _thread;
        private IntPtr _handle;
        private DriverLog _log;
        private readonly ManualResetEvent _ready = new ManualResetEvent(false);

        public Rectangle WorkArea { get; private set; }

        /// <summary>The stage colour (the stage-coverage check compares captured pixels with it).</summary>
        public Color Brand { get; private set; }

        /// <summary>The stage's window handle (zero before <see cref="Start"/>).</summary>
        public IntPtr Handle { get { return _handle; } }

        public void Start(string brandHex, DriverLog log)
        {
            _log = log;
            Brand = ColorTranslator.FromHtml(brandHex);
            _thread = new Thread(() =>
            {
                Application.EnableVisualStyles();
                WorkArea = Screen.PrimaryScreen.WorkingArea; // physical pixels (the process is DPI aware)
                _form = new StageForm
                {
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.Manual,
                    Bounds = WorkArea,
                    BackColor = Brand,
                    ShowInTaskbar = false,
                    TopMost = false,
                    Text = "Demo stage",
                };
                _form.Shown += (s, e) =>
                {
                    _handle = _form.Handle;
                    Native.DoNotRoundCorners(_handle);
                    _ready.Set();
                };
                Application.Run(_form);
            });
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.IsBackground = true;
            _thread.Start();
            if (!_ready.WaitOne(10000)) throw new DriverFailure("The stage window did not appear.");
        }

        /// <summary>
        /// The stage above every window (top of the topmost band), for the moments the app has no window on screen.
        /// <paramref name="noWait"/> posts the change instead of waiting for the stage thread (wind-down, where that thread may be gone).
        /// </summary>
        public void CoverAll(string why, bool noWait = false)
        {
            if (_handle == IntPtr.Zero) return;
            Place(_handle, Native.HWND_TOPMOST, noWait ? Native.SWP_ASYNCWINDOWPOS : 0);
            if (_log != null) _log.Info("stage: topmost over everything (" + why + ")");
        }

        /// <summary>
        /// The stage directly under the app's lowest window on screen (normally the main window). The stage leaves the
        /// topmost band when that window is not topmost ("a topmost window placed after a non-topmost window is no longer
        /// topmost"), so later app dialogs, which Windows shows above their owner, are never hidden by it.
        /// </summary>
        public void PlaceBelowApp(int pid, string why)
        {
            if (_handle == IntPtr.Zero) return;
            List<IntPtr> app = AppWindows(pid, why);
            IntPtr lowest = app[app.Count - 1];
            Place(_handle, lowest, 0);
            _log.Info("stage: directly under the app window '" + Native.WindowTitle(lowest) + "' (stage topmost: " +
                      (Native.IsTopmost(_handle) ? "yes" : "no") + "; " + why + ")");
        }

        /// <summary>
        /// The app's windows on screen go into the topmost band (lowest first, so their order is kept; owned windows follow
        /// their owner) and the stage directly under them, still topmost. Used while the stage must keep covering everything
        /// else although an app window is showing: the PIN keypad (the app's first window) and the Exit confirmation.
        /// </summary>
        public void LiftAppAbove(int pid, string why)
        {
            if (_handle == IntPtr.Zero) return;
            List<IntPtr> app = AppWindows(pid, why);
            for (int i = app.Count - 1; i >= 0; i--) Place(app[i], Native.HWND_TOPMOST, 0);
            IntPtr lowest = app[app.Count - 1];
            Place(_handle, lowest, 0);
            string how = "directly under them";
            if (!Native.IsTopmost(_handle))
            {
                // Inserting after a topmost window did not make the stage topmost on this system: stage on top first, then the app
                // windows above it again (at worst one frame of plain stage colour where the app is; never anything else).
                Place(_handle, Native.HWND_TOPMOST, 0);
                for (int i = app.Count - 1; i >= 0; i--) Place(app[i], Native.HWND_TOPMOST, 0);
                how = "stage raised first, app windows re-lifted above it";
            }
            bool appTop = app.TrueForAll(Native.IsTopmost);
            _log.Info("stage: app window(s) lifted above the topmost stage, " + how + " (" + app.Count + " window(s), all topmost: " +
                      (appTop ? "yes" : "NO") + ", stage topmost: " + (Native.IsTopmost(_handle) ? "yes" : "NO") + "; " + why + ")");
        }

        private List<IntPtr> AppWindows(int pid, string why)
        {
            List<IntPtr> app = Native.ShownWindowsOfProcessTopFirst(pid, WorkArea);
            if (app.Count == 0) throw new DriverFailure("The stage cannot be placed: the app has no window on screen (" + why + ").");
            return app;
        }

        private void Place(IntPtr hwnd, IntPtr insertAfter, uint extraFlags)
        {
            if (!Native.SetWindowPos(hwnd, insertAfter, 0, 0, 0, 0, KeepPlace | extraFlags) && _log != null)
                _log.Warn("stage: SetWindowPos failed for window '" + Native.WindowTitle(hwnd) + "': " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }

        public void Dispose()
        {
            Form f = _form;
            if (f == null) return;
            try { f.Invoke((Action)(() => f.Close())); }
            catch (Exception) { /* already gone */ }
        }
    }
}
