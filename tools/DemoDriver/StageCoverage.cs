using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace DemoDriver
{
    /// <summary>
    /// Review C1 guard: at chosen moments of the recorded pass, the primary work area (what ffmpeg captures, physical
    /// pixels) must show nothing but the stage or the app. Two checks:
    /// <list type="number">
    /// <item>Z-order: every app window on screen is above the stage, and no ordinary (non-topmost, uncloaked) window of
    /// another process lies between the app and the stage, which would show as soon as the app window is not maximized.</item>
    /// <item>Pixels: a screenshot of the work area, sampled every <see cref="SampleStep"/> px; every sample outside the
    /// app's windows must be the stage colour. Within <see cref="ShadowBandPx"/> of an app window a sample may also be
    /// the stage colour darkened by the window's DWM drop shadow (black over the stage: every channel scaled by the same
    /// factor); anywhere else a darkened stage fails too, since a translucent foreign window looks the same.</item>
    /// </list>
    /// A failure logs "FAIL stage-coverage &lt;where&gt;" and throws <see cref="DriverFailure"/> (screenshot, normal wind-down).
    /// A window animation (restore, maximize) can still be on its way when the check starts, so a failing probe is
    /// repeated a few times before the check fails.
    /// </summary>
    internal static class StageCoverage
    {
        private const int Tolerance = 16;     // per colour channel
        private const int FrameMarginPx = 8;  // anti-aliased window edge around an app window rectangle: not checked
        private const int ShadowBandPx = 96;  // how far a DWM drop shadow reaches beyond an app window (it is offset downwards)
        private const double MinShadowFactor = 0.4; // the darkest a shadow makes the stage
        private const int CursorBoxPx = 24;   // half size of the box around the cursor that is not checked
        private const int SampleStep = 2;
        private const int Attempts = 6;
        private const int RetryMs = 250;
        private const int ComposeMs = 80;     // let DWM compose the latest z-order before the first screenshot

        public static void Check(string where, StageWindow stage, int appPid, DriverLog log)
        {
            var sw = Stopwatch.StartNew();
            string problem = null;
            string detail = null;
            int attempt;
            for (attempt = 1; attempt <= Attempts; attempt++)
            {
                Thread.Sleep(attempt == 1 ? ComposeMs : RetryMs);
                problem = Probe(stage, appPid, out detail);
                if (problem == null) break;
            }

            string took = " [" + sw.Elapsed.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " s" +
                          (attempt > 1 && problem == null ? ", passed on probe " + attempt : string.Empty) + "]";
            log.StageCoverage(where, problem == null, (problem ?? detail) + took);
        }

        /// <summary>Returns null when the work area is covered; otherwise what is wrong.</summary>
        private static string Probe(StageWindow stage, int appPid, out string detail)
        {
            detail = null;
            Rectangle area = stage.WorkArea;
            IntPtr stageHwnd = stage.Handle;

            List<IntPtr> z = Native.TopLevelWindowsInZOrder();
            int stageAt = z.IndexOf(stageHwnd);
            if (stageHwnd == IntPtr.Zero || stageAt < 0 || !Native.IsWindowVisible(stageHwnd)) return "the stage window is not on screen";
            if (Native.WindowRect(stageHwnd) != area) return "the stage window does not cover the work area (" + Native.WindowRect(stageHwnd) + " vs " + area + ")";

            var appRects = new List<Rectangle>();
            var shadowRects = new List<Rectangle>();
            int firstApp = -1;
            for (int i = 0; i < z.Count; i++)
            {
                IntPtr h = z[i];
                if (appPid == 0 || Native.WindowProcessId(h) != (uint)appPid || !Native.IsWindowVisible(h)) continue;
                Rectangle r = Native.WindowRect(h);
                if (r.Width <= 0 || r.Height <= 0 || !r.IntersectsWith(area)) continue;
                if (i > stageAt) return "the app window '" + Native.WindowTitle(h) + "' is under the stage (the viewer cannot see it)";
                if (firstApp < 0) firstApp = i;
                Rectangle shadow = r;
                shadow.Inflate(ShadowBandPx, ShadowBandPx);
                shadowRects.Add(shadow);
                r.Inflate(FrameMarginPx, FrameMarginPx);
                appRects.Add(r);
            }

            if (firstApp >= 0)
            {
                for (int i = firstApp + 1; i < stageAt; i++)
                {
                    IntPtr h = z[i];
                    if (Native.WindowProcessId(h) == (uint)appPid) continue;
                    if (!Native.IsWindowVisible(h) || Native.IsCloaked(h) || Native.IsTopmost(h)) continue;
                    Rectangle r = Native.WindowRect(h);
                    if (r.Width <= 0 || r.Height <= 0 || !r.IntersectsWith(area)) continue;
                    return "a window of process '" + ProcessName(h) + "' lies between the app and the stage (it would show around a restored app window)";
                }
            }

            int[] px;
            using (var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                    Native.CopyScreen(g, area); // SRCCOPY | CAPTUREBLT, as ffmpeg's gdigrab does
                BitmapData data = bmp.LockBits(new Rectangle(Point.Empty, bmp.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    px = new int[area.Width * area.Height];
                    for (int y = 0; y < area.Height; y++)
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), px, y * area.Width, area.Width);
                }
                finally
                {
                    bmp.UnlockBits(data);
                }
            }

            Point cur = Native.CursorPosition();
            var cursorBox = new Rectangle(cur.X - CursorBoxPx, cur.Y - CursorBoxPx, 2 * CursorBoxPx, 2 * CursorBoxPx);
            Color brand = stage.Brand;
            int checkedPx = 0, bad = 0, maxDiff = 0, shadowPx = 0;
            Point firstBad = Point.Empty;
            int firstBadArgb = 0;
            for (int y = 0; y < area.Height; y += SampleStep)
            {
                int sy = area.Y + y;
                for (int x = 0; x < area.Width; x += SampleStep)
                {
                    int sx = area.X + x;
                    if (cursorBox.Contains(sx, sy) || Inside(appRects, sx, sy)) continue;
                    checkedPx++;
                    int argb = px[y * area.Width + x];
                    int r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
                    int diff = Math.Max(Math.Abs(r - brand.R), Math.Max(Math.Abs(g - brand.G), Math.Abs(b - brand.B)));
                    if (diff <= Tolerance)
                    {
                        if (diff > maxDiff) maxDiff = diff;
                        continue;
                    }
                    if (Inside(shadowRects, sx, sy) && IsStageShadow(r, g, b, brand))
                    {
                        shadowPx++;
                        continue;
                    }
                    if (bad == 0) { firstBad = new Point(sx, sy); firstBadArgb = argb; }
                    bad++;
                }
            }

            if (bad > 0)
                return bad + " of " + checkedPx + " sampled pixels outside the app are not the stage colour (first at " + firstBad.X + "," + firstBad.Y +
                       ": #" + (firstBadArgb & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture) + ")";

            detail = appRects.Count + " app window(s) above the stage, nothing between; " + checkedPx + " sampled pixels outside the app, all stage colour" +
                     " (max channel difference " + maxDiff + "; " + shadowPx + " of them the stage under an app window's drop shadow)";
            return null;
        }

        /// <summary>The stage colour under a drop shadow: black blended over it, so every channel shrinks by the same factor.</summary>
        private static bool IsStageShadow(int r, int g, int b, Color brand)
        {
            int max = Math.Max(brand.R, Math.Max(brand.G, brand.B));
            if (max == 0) return false;
            int seen = brand.R == max ? r : brand.G == max ? g : b;
            double f = (double)seen / max;
            if (f < MinShadowFactor || f > 1.0) return false;
            return Math.Abs(r - brand.R * f) <= Tolerance && Math.Abs(g - brand.G * f) <= Tolerance && Math.Abs(b - brand.B * f) <= Tolerance;
        }

        private static bool Inside(List<Rectangle> rects, int x, int y)
        {
            for (int i = 0; i < rects.Count; i++)
                if (rects[i].Contains(x, y)) return true;
            return false;
        }

        private static string ProcessName(IntPtr hwnd)
        {
            uint pid = Native.WindowProcessId(hwnd);
            try { return Process.GetProcessById((int)pid).ProcessName + " (pid " + pid + ")"; }
            catch (Exception) { return "pid " + pid; }
        }
    }
}
