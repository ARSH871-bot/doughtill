using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;

namespace DemoDriver
{
    /// <summary>
    /// Draws the build steps of a diagram of the hiring video as 1920x960 PNGs: a 6 x 4 grid of cells on the brand
    /// colour holding headings, white boxes, chips and arrows. Step N shows every element whose step is N or less, and
    /// the boxes, chips and arrows of later steps as faint outlines at their final places (no text), so each step is
    /// balanced and nothing moves from one step to the next.
    ///
    /// Tidiness is enforced here, not left to the author of a diagram:
    ///  - every shape is a grid cell (<see cref="CellRect"/>), so shapes in a row share top and height and shapes in a
    ///    column share left and width, with equal 72 px gutters;
    ///  - one font size per kind (box, chip, heading) per diagram: 40 px, shrunk together to a 22 px floor, at most
    ///    two lines per box (one per chip), centred with at least 24 px of padding, else the render fails;
    ///  - arrows are straight between edge midpoints when two shapes share a row or column, otherwise one right-angle
    ///    elbow (never diagonal), 12 px clear of each shape, one head size, and never across another shape;
    ///  - the columns and rows in use are centred on the canvas; all text is greyscale anti-aliased (no ClearType
    ///    colour fringes to smear in the H.264 video).
    /// </summary>
    internal static class DiagramRenderer
    {
        public const int CanvasWidth = 1920;
        public const int CanvasHeight = 960;
        public const int Margin = 80;
        public const int Gutter = 72;
        public const float StartFontPx = 40f;
        public const float MinFontPx = 22f;
        public const int MaxBoxLines = 2;
        public const int TextPadding = 24;
        public const int CornerRadius = 22;
        public const int ChipHeight = 72;
        public const int ArrowGap = 12;
        public const int ArrowHeadLength = 24;
        public const int ArrowHeadWidth = 30;
        public const int MinArrowShaft = 24;
        public const float ArrowLineWidth = 6f;

        public const float PlaceholderTint = 0.40f;     // share of white mixed into the brand colour
        public const float PlaceholderLineWidth = 3f;

        private static readonly string[] Kinds = { "heading", "box", "chip", "arrow" };

        /// <summary>The light tint of the brand colour that outlines a later step's shapes (the brand mixed with 40% white).</summary>
        public static Color PlaceholderColor(Color brand)
        {
            Func<int, int> mix = c => (int)Math.Round(c + (255 - c) * PlaceholderTint);
            return Color.FromArgb(mix(brand.R), mix(brand.G), mix(brand.B));
        }

        // ---------------------------------------------------------------- grid

        /// <summary>True when the 1-based cell (col, row, span columns wide) lies inside the 6 x 4 grid. The parser shares this.</summary>
        public static bool CellInGrid(int col, int row, int span)
        {
            return col >= 1 && row >= 1 && span >= 1
                && row <= HiringStoryboard.GridRows
                && col + span - 1 <= HiringStoryboard.GridColumns;
        }

        /// <summary>Pixel rectangle of a cell: about 80 px margin, 72 px gutters, equal integer column widths and row heights; <paramref name="span"/> columns wide.</summary>
        public static Rectangle CellRect(int col, int row, int span)
        {
            if (!CellInGrid(col, row, span))
                throw new DriverFailure("Cell " + col + "," + row + "," + span + " is outside the " + HiringStoryboard.GridColumns + " x " + HiringStoryboard.GridRows + " grid (columns and rows start at 1).");

            // Every column is exactly the same integer width and every row the same integer height; the few pixels
            // left over go into the outer margins, half on each side.
            int cw = (CanvasWidth - 2 * Margin - (HiringStoryboard.GridColumns - 1) * Gutter) / HiringStoryboard.GridColumns;
            int ch = (CanvasHeight - 2 * Margin - (HiringStoryboard.GridRows - 1) * Gutter) / HiringStoryboard.GridRows;
            int marginX = (CanvasWidth - (HiringStoryboard.GridColumns * cw + (HiringStoryboard.GridColumns - 1) * Gutter)) / 2;
            int marginY = (CanvasHeight - (HiringStoryboard.GridRows * ch + (HiringStoryboard.GridRows - 1) * Gutter)) / 2;
            int left = marginX + (col - 1) * (cw + Gutter);
            int right = left + span * cw + (span - 1) * Gutter;
            int top = marginY + (row - 1) * (ch + Gutter);
            int bottom = top + ch;
            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        /// <summary>The drawn shape of a box, chip or heading: boxes and headings fill their cell; a chip is a slim pill centred in its cell.</summary>
        public static Rectangle ShapeRect(DiagramElement e)
        {
            Rectangle cell = CellRect(e.Col, e.Row, e.Span);
            if (e.Kind != "chip") return cell;
            int h = Math.Min(ChipHeight, cell.Height);
            return new Rectangle(cell.X, cell.Y + (cell.Height - h) / 2, cell.Width, h);
        }

        /// <summary>A heading across all six columns is already centred on the canvas, so it is never shifted sideways.</summary>
        public static bool IsFullWidthHeading(DiagramElement e)
        {
            return e.Kind == "heading" && e.Span >= HiringStoryboard.GridColumns;
        }

        /// <summary>
        /// The shift that centres the used columns and rows on the canvas: the bounding box of every box, chip and
        /// heading cell, horizontally and vertically. A full-width heading is already centred horizontally, so it is
        /// left out of the horizontal box and never shifted sideways (it moves vertically with the content block).
        /// </summary>
        public static Point ContentShift(IEnumerable<DiagramElement> elements)
        {
            List<DiagramElement> all = elements.Where(e => e.Kind != "arrow").ToList();
            if (all.Count == 0) return Point.Empty;
            int top = all.Min(e => CellRect(e.Col, e.Row, e.Span).Top);
            int bottom = all.Max(e => CellRect(e.Col, e.Row, e.Span).Bottom);
            int dy = (CanvasHeight - (top + bottom)) / 2;

            List<DiagramElement> body = all.Where(e => !IsFullWidthHeading(e)).ToList();
            int dx = 0;
            if (body.Count > 0)
            {
                int left = body.Min(e => CellRect(e.Col, e.Row, e.Span).Left);
                int right = body.Max(e => CellRect(e.Col, e.Row, e.Span).Right);
                dx = (CanvasWidth - (left + right)) / 2;
            }

            return new Point(dx, dy);
        }

        // ---------------------------------------------------------------- validation

        /// <summary>Checks the whole element list (not only what the parser saw); throws one DriverFailure listing every problem.</summary>
        public static void Validate(string name, IList<DiagramElement> elements)
        {
            var errors = new List<string>();
            string who = "Diagram " + name;
            if (elements == null || elements.Count == 0) errors.Add(who + ": it has no elements");
            else CollectErrors(who, elements, errors);
            if (errors.Count > 0) throw new DriverFailure(string.Join(Environment.NewLine, errors));
        }

        private static void CollectErrors(string who, IList<DiagramElement> elements, List<string> errors)
        {
            var placed = new List<DiagramElement>();
            foreach (DiagramElement e in elements)
            {
                string where = who + " " + (string.IsNullOrEmpty(e.Id) ? "(no id)" : e.Id);
                if (e.Step < 1) errors.Add(where + ": step must be 1 or more");
                if (!Kinds.Contains(e.Kind))
                {
                    errors.Add(where + ": kind '" + e.Kind + "' must be heading, box, chip or arrow");
                    continue;
                }

                if (e.Kind == "arrow") continue;
                if (string.IsNullOrWhiteSpace(e.Id)) errors.Add(where + ": a " + e.Kind + " needs an id");
                if (string.IsNullOrWhiteSpace(e.Text)) errors.Add(where + ": a " + e.Kind + " needs text");
                if (!CellInGrid(e.Col, e.Row, e.Span))
                {
                    errors.Add(where + ": cell " + e.Col + "," + e.Row + "," + e.Span + " is outside the " + HiringStoryboard.GridColumns + " x " + HiringStoryboard.GridRows + " grid (columns and rows start at 1)");
                    continue;
                }

                DiagramElement dup = placed.FirstOrDefault(p => p.Id == e.Id);
                if (dup != null) errors.Add(where + ": the id is used twice");
                DiagramElement hit = placed.FirstOrDefault(p => CellRect(p.Col, p.Row, p.Span).IntersectsWith(CellRect(e.Col, e.Row, e.Span)));
                if (hit != null) errors.Add(where + ": overlaps '" + hit.Id + "' (cells " + e.Col + "," + e.Row + "," + e.Span + " and " + hit.Col + "," + hit.Row + "," + hit.Span + ")");
                placed.Add(e);
            }

            foreach (DiagramElement a in elements.Where(x => x.Kind == "arrow"))
            {
                string where = who + " arrow " + a.Id + " -> " + a.Target;
                DiagramElement from = placed.FirstOrDefault(p => p.Id == a.Id && p.Kind != "heading");
                DiagramElement to = placed.FirstOrDefault(p => p.Id == a.Target && p.Kind != "heading");
                if (from == null) errors.Add(where + ": unknown id '" + a.Id + "' (an arrow leaves a box or chip)");
                if (to == null) errors.Add(where + ": unknown id '" + a.Target + "' (an arrow points at a box or chip)");
                if (from == null || to == null) continue;
                if (from == to) errors.Add(where + ": the arrow points at the element it leaves");
                if (from.Step > a.Step || to.Step > a.Step) errors.Add(where + ": the arrow appears at step " + a.Step + " before its boxes do");
            }
        }

        // ---------------------------------------------------------------- render

        /// <summary>Writes <c>&lt;outDir&gt;\diagrams\&lt;name&gt;-&lt;step&gt;.png</c> for steps 1..max; returns the paths in step order.</summary>
        public static List<string> Render(string name, IList<DiagramElement> elements, IDictionary<string, string> look, string outDir)
        {
            Validate(name, elements);
            if (look == null || !look.ContainsKey("brand") || !look.ContainsKey("band") || !look.ContainsKey("font"))
                throw new DriverFailure("Diagram " + name + ": the look needs brand, band and font");

            Color brand = ColorTranslator.FromHtml(look["brand"]);
            Color band = ColorTranslator.FromHtml(look["band"]);
            Color tint = PlaceholderColor(brand);
            string family = look["font"];
            int maxStep = elements.Max(e => e.Step);

            // Everything is planned before any file is written, so a failure never leaves a half-built diagram.
            Dictionary<DiagramElement, float> fonts = PlanFonts(name, elements, family);
            Dictionary<DiagramElement, List<Point>> arrows = PlanArrows(name, elements);
            Point shift = ContentShift(elements);

            string dir = Path.Combine(outDir, "diagrams");
            Directory.CreateDirectory(dir);
            var paths = new List<string>();
            for (int step = 1; step <= maxStep; step++)
            {
                string path = Path.Combine(dir, name + "-" + step + ".png");
                using (var bmp = new Bitmap(CanvasWidth, CanvasHeight, PixelFormat.Format24bppRgb))
                {
                    bmp.SetResolution(96f, 96f);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        g.Clear(brand);
                        DrawPlaceholders(g, elements.Where(e => e.Step > step).ToList(), arrows, tint, shift);
                        DrawStep(g, elements.Where(e => e.Step <= step).ToList(), fonts, arrows, family, band, shift);
                    }

                    bmp.Save(path, ImageFormat.Png);
                }

                paths.Add(path);
            }

            return paths;
        }

        private static void DrawStep(Graphics g, IList<DiagramElement> visible, Dictionary<DiagramElement, float> fonts,
            Dictionary<DiagramElement, List<Point>> arrows, string family, Color band, Point shift)
        {
            foreach (DiagramElement e in visible.Where(x => x.Kind == "heading"))
            {
                g.ResetTransform();
                g.TranslateTransform(IsFullWidthHeading(e) ? 0 : shift.X, shift.Y);
                DrawText(g, e.Text, family, FontStyle.Bold, fonts[e], Brushes.White, Rectangle.Inflate(ShapeRect(e), -TextPadding, -TextPadding));
            }

            g.ResetTransform();
            g.TranslateTransform(shift.X, shift.Y);
            foreach (DiagramElement e in visible.Where(x => x.Kind == "box"))
            {
                Rectangle r = ShapeRect(e);
                using (GraphicsPath path = RoundedRect(r, CornerRadius))
                    g.FillPath(Brushes.White, path);
                using (var dark = new SolidBrush(band))
                    DrawText(g, e.Text, family, FontStyle.Regular, fonts[e], dark, Rectangle.Inflate(r, -TextPadding, -TextPadding));
            }

            foreach (DiagramElement e in visible.Where(x => x.Kind == "chip"))
            {
                Rectangle r = ShapeRect(e);
                using (GraphicsPath path = RoundedRect(r, r.Height / 2))
                using (var fill = new SolidBrush(band))
                {
                    g.FillPath(fill, path);
                    DrawText(g, e.Text, family, FontStyle.Regular, fonts[e], Brushes.White, ChipTextArea(r));
                }
            }

            foreach (DiagramElement a in visible.Where(x => x.Kind == "arrow"))
                DrawArrow(g, arrows[a], Color.White, ArrowLineWidth);
        }

        /// <summary>
        /// The boxes, chips and arrows of later steps, already at their final places as thin outlines in a light tint of
        /// the brand colour, with no fill and no text. Every build step is then balanced on the canvas, and nothing moves
        /// when a later step draws the real shape in place of its outline. Headings have no outline to show.
        /// </summary>
        private static void DrawPlaceholders(Graphics g, IList<DiagramElement> later, Dictionary<DiagramElement, List<Point>> arrows, Color tint, Point shift)
        {
            if (later.Count == 0) return;
            g.ResetTransform();
            g.TranslateTransform(shift.X, shift.Y);
            int inset = (int)Math.Ceiling(PlaceholderLineWidth / 2f);   // the whole line stays inside the final shape
            using (var pen = new Pen(tint, PlaceholderLineWidth))
            {
                foreach (DiagramElement e in later.Where(x => x.Kind == "box" || x.Kind == "chip"))
                {
                    Rectangle r = Rectangle.Inflate(ShapeRect(e), -inset, -inset);
                    int radius = e.Kind == "chip" ? r.Height / 2 : CornerRadius - inset;
                    using (GraphicsPath path = RoundedRect(r, radius))
                        g.DrawPath(pen, path);
                }
            }

            foreach (DiagramElement a in later.Where(x => x.Kind == "arrow"))
                DrawArrow(g, arrows[a], tint, PlaceholderLineWidth);
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>A chip's text area: 24 px of padding at the sides, a little less above and below (the chip is only 72 px high).</summary>
        private static Rectangle ChipTextArea(Rectangle chip)
        {
            return Rectangle.Inflate(chip, -TextPadding, -8);
        }

        // ---------------------------------------------------------------- arrows

        /// <summary>
        /// Routes every arrow against every shape of the final image, so an arrow that would cross a box fails the
        /// render even when the box only appears at a later step.
        /// </summary>
        private static Dictionary<DiagramElement, List<Point>> PlanArrows(string name, IList<DiagramElement> elements)
        {
            var result = new Dictionary<DiagramElement, List<Point>>();
            List<DiagramElement> shapes = elements.Where(e => e.Kind != "arrow").ToList();
            var obstacles = shapes.Select(ShapeRect).ToList();
            foreach (DiagramElement a in elements.Where(e => e.Kind == "arrow"))
            {
                DiagramElement from = shapes.First(p => p.Id == a.Id && p.Kind != "heading");
                DiagramElement to = shapes.First(p => p.Id == a.Target && p.Kind != "heading");
                result[a] = PlanArrow("Diagram " + name + " arrow " + a.Id + " -> " + a.Target, ShapeRect(from), ShapeRect(to), obstacles);
            }

            return result;
        }

        /// <summary>
        /// The corner points of one arrow, from just outside <paramref name="from"/> to just outside <paramref name="to"/>
        /// (the last point is where the head's tip lands, 12 px short of the target edge).
        /// Shapes that share columns or rows: a straight line between the middles of the facing edges. Otherwise one
        /// right-angle elbow, leaving along one axis and arriving along the other. Fails when the shapes are too close for
        /// a visible arrow (neighbouring cells are 72 px apart, exactly enough for a 48 px arrow) or when
        /// every route would cross a shape.
        /// </summary>
        public static List<Point> PlanArrow(string label, Rectangle from, Rectangle to, IList<Rectangle> obstacles)
        {
            int xLo = Math.Max(from.Left, to.Left), xHi = Math.Min(from.Right, to.Right);
            int yLo = Math.Max(from.Top, to.Top), yHi = Math.Min(from.Bottom, to.Bottom);
            int minStraight = 2 * ArrowGap + ArrowHeadLength + MinArrowShaft;
            List<Point> route;

            if (xHi > xLo && yHi > yLo)
                throw new DriverFailure(label + ": the shapes overlap");

            if (xHi > xLo)
            {
                int x = (xLo + xHi) / 2;
                bool down = to.Top >= from.Bottom;
                int space = down ? to.Top - from.Bottom : from.Top - to.Bottom;
                if (space < minStraight)
                    throw new DriverFailure(label + ": no room for an arrow (" + space + " px between the shapes, " + minStraight + " px needed); leave an empty row between them");
                route = new List<Point>
                {
                    new Point(x, down ? from.Bottom + ArrowGap : from.Top - ArrowGap),
                    new Point(x, down ? to.Top - ArrowGap : to.Bottom + ArrowGap),
                };
            }
            else if (yHi > yLo)
            {
                int y = (yLo + yHi) / 2;
                bool right = to.Left >= from.Right;
                int space = right ? to.Left - from.Right : from.Left - to.Right;
                if (space < minStraight)
                    throw new DriverFailure(label + ": no room for an arrow (" + space + " px between the shapes, " + minStraight + " px needed); leave an empty column between them");
                route = new List<Point>
                {
                    new Point(right ? from.Right + ArrowGap : from.Left - ArrowGap, y),
                    new Point(right ? to.Left - ArrowGap : to.Right + ArrowGap, y),
                };
            }
            else
            {
                route = ElbowRoute(from, to, obstacles);
                if (route == null)
                    throw new DriverFailure(label + ": no clean right-angle route (too little room, or it would cross a shape)");
                return route;
            }

            Rectangle crossed = FirstCrossed(route, obstacles, from, to);
            if (!crossed.IsEmpty)
                throw new DriverFailure(label + ": the arrow would cross, or pass within 12 px of, the shape at " + crossed.X + "," + crossed.Y + " (" + crossed.Width + "x" + crossed.Height + ")");
            return route;
        }

        /// <summary>Tries out-sideways-then-along (horizontal first), then the other way round; null when neither fits cleanly.</summary>
        private static List<Point> ElbowRoute(Rectangle from, Rectangle to, IList<Rectangle> obstacles)
        {
            bool right = to.Left >= from.Right;
            bool down = to.Top >= from.Bottom;
            int fromMidX = from.X + from.Width / 2, fromMidY = from.Y + from.Height / 2;
            int toMidX = to.X + to.Width / 2, toMidY = to.Y + to.Height / 2;
            int lastMin = ArrowHeadLength + MinArrowShaft;

            // A: leave the side of the source, run to the middle of the target, then drop into its top or bottom edge.
            var a = new List<Point>
            {
                new Point(right ? from.Right + ArrowGap : from.Left - ArrowGap, fromMidY),
                new Point(toMidX, fromMidY),
                new Point(toMidX, down ? to.Top - ArrowGap : to.Bottom + ArrowGap),
            };
            if (SegmentsFit(a, lastMin) && FirstCrossed(a, obstacles, from, to).IsEmpty) return a;

            // B: leave the top or bottom of the source, run to the middle of the target's row, then into its side edge.
            var b = new List<Point>
            {
                new Point(fromMidX, down ? from.Bottom + ArrowGap : from.Top - ArrowGap),
                new Point(fromMidX, toMidY),
                new Point(right ? to.Left - ArrowGap : to.Right + ArrowGap, toMidY),
            };
            if (SegmentsFit(b, lastMin) && FirstCrossed(b, obstacles, from, to).IsEmpty) return b;
            return null;
        }

        /// <summary>The first leg must go the way the arrow leaves (at least 24 px), the last leg must hold the head plus a shaft.</summary>
        private static bool SegmentsFit(IList<Point> p, int lastMin)
        {
            int first = Math.Abs(p[1].X - p[0].X) + Math.Abs(p[1].Y - p[0].Y);
            int last = Math.Abs(p[2].X - p[1].X) + Math.Abs(p[2].Y - p[1].Y);
            return first >= MinArrowShaft && last >= lastMin && IsAxisAligned(p);
        }

        private static bool IsAxisAligned(IList<Point> p)
        {
            for (int i = 1; i < p.Count; i++)
                if (p[i].X != p[i - 1].X && p[i].Y != p[i - 1].Y) return false;
            return true;
        }

        /// <summary>
        /// The first other shape a leg of the route touches or comes within 12 px of (legs are 6 px thick), or
        /// Rectangle.Empty. The two shapes the arrow joins are exempt: it already keeps 12 px clear of them.
        /// </summary>
        private static Rectangle FirstCrossed(IList<Point> route, IList<Rectangle> obstacles, Rectangle from, Rectangle to)
        {
            int half = (int)Math.Ceiling(ArrowLineWidth / 2f);
            for (int i = 1; i < route.Count; i++)
            {
                Rectangle leg = Rectangle.FromLTRB(Math.Min(route[i - 1].X, route[i].X) - half, Math.Min(route[i - 1].Y, route[i].Y) - half,
                    Math.Max(route[i - 1].X, route[i].X) + half, Math.Max(route[i - 1].Y, route[i].Y) + half);
                foreach (Rectangle o in obstacles)
                {
                    if (o == from || o == to) continue;
                    if (leg.IntersectsWith(Rectangle.Inflate(o, ArrowGap, ArrowGap))) return o;
                }
            }

            return Rectangle.Empty;
        }

        /// <summary>A line along the route (white and 6 px; a later step's placeholder is tinted and thinner) with one fixed-size head at the last point.</summary>
        private static void DrawArrow(Graphics g, IList<Point> route, Color color, float lineWidth)
        {
            Point tip = route[route.Count - 1];
            Point prev = route[route.Count - 2];
            int ux = Math.Sign(tip.X - prev.X), uy = Math.Sign(tip.Y - prev.Y);
            var baseCentre = new Point(tip.X - ux * ArrowHeadLength, tip.Y - uy * ArrowHeadLength);

            var line = new List<Point>(route.Take(route.Count - 1)) { baseCentre };
            using (var pen = new Pen(color, lineWidth))
            {
                pen.LineJoin = LineJoin.Miter;
                pen.StartCap = LineCap.Flat;
                pen.EndCap = LineCap.Flat;
                g.DrawLines(pen, line.Select(p => new PointF(p.X, p.Y)).ToArray());
            }

            float half = ArrowHeadWidth / 2f;
            var head = new[]
            {
                new PointF(tip.X, tip.Y),
                new PointF(baseCentre.X - uy * half, baseCentre.Y + ux * half),
                new PointF(baseCentre.X + uy * half, baseCentre.Y - ux * half),
            };
            using (var fill = new SolidBrush(color))
                g.FillPolygon(fill, head);
        }

        // ---------------------------------------------------------------- text

        /// <summary>
        /// One font size per kind of element in the diagram, so boxes (and chips, and headings) look alike: the largest
        /// size from 40 px down to 22 px at which every element of that kind fits (boxes and headings in two lines or
        /// fewer, chips in one). An element that does not fit at 22 px fails the render.
        /// </summary>
        public static Dictionary<DiagramElement, float> PlanFonts(string name, IList<DiagramElement> elements, string family)
        {
            var result = new Dictionary<DiagramElement, float>();
            using (var bmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                foreach (string kind in new[] { "heading", "box", "chip" })
                {
                    List<DiagramElement> group = elements.Where(e => e.Kind == kind).ToList();
                    float size = StartFontPx;
                    foreach (DiagramElement e in group)
                    {
                        float fit = FitSize(g, e, family);
                        if (fit < MinFontPx)
                            throw new DriverFailure("Diagram " + name + " " + e.Id + ": the text is too long for its cell (" + e.Col + "," + e.Row + "," + e.Span + "): it needs more than "
                                + (kind == "chip" ? 1 : MaxBoxLines) + " line(s) even at " + MinFontPx + " px: '" + e.Text + "'");
                        size = Math.Min(size, fit);
                    }

                    foreach (DiagramElement e in group) result[e] = size;
                }
            }

            return result;
        }

        /// <summary>The largest whole pixel size (40 down) at which the text fits its area, or 0 when even 22 px does not fit.</summary>
        private static float FitSize(Graphics g, DiagramElement e, string family)
        {
            Rectangle area = e.Kind == "chip" ? ChipTextArea(ShapeRect(e)) : Rectangle.Inflate(ShapeRect(e), -TextPadding, -TextPadding);
            int maxLines = e.Kind == "chip" ? 1 : MaxBoxLines;
            FontStyle style = e.Kind == "heading" ? FontStyle.Bold : FontStyle.Regular;
            for (float size = StartFontPx; size >= MinFontPx; size -= 1f)
            {
                using (var font = new Font(family, size, style, GraphicsUnit.Pixel))
                    if (Fits(g, e.Text, font, area.Size, maxLines)) return size;
            }

            return 0f;
        }

        private static bool Fits(Graphics g, string text, Font font, Size area, int maxLines)
        {
            // Measured with the very format the text is drawn with. A word that does not fit on one line of the area
            // would be broken mid-word, which is never acceptable: it counts as not fitting (so the size shrinks).
            using (StringFormat sf = TextFormat())
            {
                foreach (string word in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int wordChars, wordLines;
                    SizeF w = g.MeasureString(word, font, new SizeF(area.Width, 100000f), sf, out wordChars, out wordLines);
                    if (wordLines > 1 || wordChars < word.Length) return false;
                    if (g.MeasureString(word, font, 100000, sf).Width > area.Width) return false;
                }

                int chars, lines;
                SizeF size = g.MeasureString(text, font, new SizeF(area.Width, 100000f), sf, out chars, out lines);
                return lines <= maxLines && size.Height <= area.Height;
            }
        }

        private static StringFormat TextFormat()
        {
            return new StringFormat(StringFormatFlags.NoClip)
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.Word,
            };
        }

        private static void DrawText(Graphics g, string text, string family, FontStyle style, float px, Brush brush, Rectangle area)
        {
            using (var font = new Font(family, px, style, GraphicsUnit.Pixel))
            using (StringFormat sf = TextFormat())
                g.DrawString(text, font, brush, area, sf);
        }
    }
}
