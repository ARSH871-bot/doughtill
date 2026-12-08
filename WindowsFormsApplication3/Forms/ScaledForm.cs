using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    /// <summary>
    /// Base for the secondary windows, which build their controls in code with 96-DPI pixel
    /// values. The app is System DPI aware, so the window scales those values with the display
    /// (AutoScaleMode.Dpi, as Form1 does), scales list column widths too (WinForms leaves
    /// them alone), and never opens larger than the screen's working area.
    ///
    /// The constructor of a derived window builds its controls and then calls
    /// <see cref="FinishLayout"/>, which is where the auto-scaling happens.
    /// </summary>
    public class ScaledForm : Form
    {
        /// <summary>The usable screen area for a window. A seam so tests can pick a small screen.</summary>
        internal static Func<Form, Rectangle> WorkingAreaProvider = DefaultWorkingArea;

        // How far this window is scaled from its 96-DPI design: by WinForms auto-scaling when it is
        // created on a scaled display, times any later Scale call. Control.DeviceDpi cannot be used:
        // a System DPI aware .NET Framework app reports 96 there whatever the display scaling.
        private float _layoutScale = 1f;

        /// <summary>The factor sizes built in code are scaled by (1 at 96 DPI).</summary>
        internal float LayoutScale => _layoutScale;

        protected ScaledForm()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode       = AutoScaleMode.Dpi;
        }

        /// <summary>Ends the layout suspended by the constructor; the window scales to the display here.</summary>
        protected void FinishLayout()
        {
            ResumeLayout(false);
        }

        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            // One scaling pass can call this twice, for different bounds; the width is in one only.
            if ((specified & BoundsSpecified.Width) != 0)
            {
                _layoutScale *= factor.Width;
                ScaleListColumns(this, factor.Width);
                ScaleGrids(this, factor.Width);
            }

            base.ScaleControl(factor, specified);
        }

        private static void ScaleListColumns(Control parent, float factor)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is ListView list)
                {
                    foreach (ColumnHeader column in list.Columns)
                        column.Width = (int)Math.Round(column.Width * factor);
                }

                ScaleListColumns(child, factor);
            }
        }

        // WinForms does not scale the header and row heights of a grid either.
        private static void ScaleGrids(Control parent, float factor)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is DataGridView grid)
                {
                    grid.ColumnHeadersHeight = (int)Math.Round(grid.ColumnHeadersHeight * factor);
                    grid.RowTemplate.Height  = (int)Math.Round(grid.RowTemplate.Height * factor);
                    foreach (DataGridViewRow row in grid.Rows)
                        row.Height = (int)Math.Round(row.Height * factor);
                }

                ScaleGrids(child, factor);
            }
        }

        /// <summary>
        /// Keeps the columns of a list in the proportions they were designed in, filling the width of
        /// the list (less a vertical scroll bar), so that no horizontal scroll bar is needed at any
        /// window size or display scaling.
        /// </summary>
        protected static void FillWidth(ListView list)
        {
            int[] weights = new int[list.Columns.Count];
            for (int i = 0; i < weights.Length; i++)
                weights[i] = Math.Max(1, list.Columns[i].Width);
            int total = 0;
            foreach (int weight in weights)
                total += weight;

            void Fit()
            {
                int available = list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
                if (available <= 0 || list.Columns.Count != weights.Length)
                    return;

                int used = 0;
                for (int i = 0; i < weights.Length; i++)
                {
                    int width = i == weights.Length - 1 ? available - used : available * weights[i] / total;
                    list.Columns[i].Width = Math.Max(1, width);
                    used += width;
                }
            }

            list.ClientSizeChanged += (s, e) => Fit();
            list.HandleCreated     += (s, e) => Fit();
        }

        /// <summary>Converts a 96-DPI pixel size to this window's scale.</summary>
        protected int ScaleToDpi(int pixels)
        {
            return (int)Math.Round(pixels * _layoutScale);
        }

        // ── Fit to the screen ─────────────────────────────────────────────────

        protected override void OnLoad(EventArgs e)
        {
            FitToWorkingArea();
            base.OnLoad(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            KeepOnScreen(ScreenArea());
        }

        /// <summary>The size limited to the area, so a window is never bigger than the screen.</summary>
        internal static Size FitSize(Size size, Rectangle area)
        {
            return new Size(Math.Min(size.Width, area.Width), Math.Min(size.Height, area.Height));
        }

        private void FitToWorkingArea()
        {
            Rectangle area = ScreenArea();
            if (area.Width <= 0 || area.Height <= 0)
                return;

            // A minimum size larger than the screen would stop the window shrinking to fit.
            if (MinimumSize.Width > area.Width || MinimumSize.Height > area.Height)
                MinimumSize = FitSize(MinimumSize, area);

            Size fitted = FitSize(Size, area);
            if (fitted == Size)
                return;

            Size = fitted;
            CenterOverOwner(area);
            KeepOnScreen(area);
        }

        private void CenterOverOwner(Rectangle area)
        {
            Rectangle around = Owner != null ? Owner.Bounds : area;
            Location = new Point(around.Left + (around.Width - Width) / 2,
                                 around.Top + (around.Height - Height) / 2);
        }

        private void KeepOnScreen(Rectangle area)
        {
            if (area.Width <= 0 || area.Height <= 0 || WindowState != FormWindowState.Normal)
                return;

            int x = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
            int y = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
            if (x != Left || y != Top)
                Location = new Point(x, y);
        }

        private Rectangle ScreenArea() => WorkingAreaProvider(this);

        private static Rectangle DefaultWorkingArea(Form form)
        {
            Control around = form.Owner ?? (Control)form;
            return Screen.FromControl(around).WorkingArea;
        }
    }
}
