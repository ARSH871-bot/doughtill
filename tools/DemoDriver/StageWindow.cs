using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DemoDriver
{
    /// <summary>
    /// A plain borderless window in the storyboard brand colour that covers the primary work area. It sits behind
    /// the app for the whole run and is never activated (WS_EX_NOACTIVATE, ShowWithoutActivation).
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

        private Form _form;
        private Thread _thread;
        private readonly ManualResetEvent _ready = new ManualResetEvent(false);

        public Rectangle WorkArea { get; private set; }

        public void Start(string brandHex)
        {
            Color brand = ColorTranslator.FromHtml(brandHex);
            _thread = new Thread(() =>
            {
                Application.EnableVisualStyles();
                WorkArea = Screen.PrimaryScreen.WorkingArea; // physical pixels (the process is DPI aware)
                _form = new StageForm
                {
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.Manual,
                    Bounds = WorkArea,
                    BackColor = brand,
                    ShowInTaskbar = false,
                    TopMost = false,
                    Text = "Demo stage",
                };
                _form.Shown += (s, e) => _ready.Set();
                Application.Run(_form);
            });
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.IsBackground = true;
            _thread.Start();
            if (!_ready.WaitOne(10000)) throw new DriverFailure("The stage window did not appear.");
        }

        /// <summary>Pushes the stage to the bottom of the z-order without activating anything.</summary>
        public void SendToBack()
        {
            if (_form == null) return;
            IntPtr h = IntPtr.Zero;
            _form.Invoke((Action)(() => h = _form.Handle));
            Native.SetWindowPos(h, Native.HWND_BOTTOM, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        /// <summary>
        /// Raises the stage above every other window without activating it, so the capture can never show the desktop behind it.
        /// <paramref name="topmost"/> keeps it above even other topmost windows (used when the app has exited).
        /// </summary>
        public void BringToFront(bool topmost)
        {
            if (_form == null) return;
            IntPtr h = IntPtr.Zero;
            _form.Invoke((Action)(() => h = _form.Handle));
            Native.SetWindowPos(h, topmost ? Native.HWND_TOPMOST : Native.HWND_TOP, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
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
