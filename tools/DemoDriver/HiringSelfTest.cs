using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DemoDriver
{
    /// <summary>
    /// Checks for the hiring-video code behind <c>--mode selftest</c>. No app, no stage window, no recorder, no input:
    /// pure data checks, so it is safe to run at any time. Each case logs "PASS name" or "FAIL name: why".
    /// </summary>
    internal static class HiringSelfTest
    {
        /// <summary>Runs every case; returns the number of failures (0 = all good).</summary>
        public static int Run(DriverLog log)
        {
            int failures = 0;
            foreach (KeyValuePair<string, Action> c in Cases())
            {
                try
                {
                    c.Value();
                    log.Info("PASS " + c.Key);
                }
                catch (Exception ex)
                {
                    failures++;
                    log.Error("FAIL " + c.Key + ": " + ex.Message);
                }
            }

            log.Info("selftest finished: " + failures + " failure(s)");
            return failures;
        }

        private static List<KeyValuePair<string, Action>> Cases()
        {
            var cases = new List<KeyValuePair<string, Action>>();
            Action<string, Action> add = (name, body) => cases.Add(new KeyValuePair<string, Action>(name, body));

            // ---- HiringStoryboard: parser
            add("Parse_Valid_ReadsAllTables", Parse_Valid_ReadsAllTables);
            add("Parse_NonAscii_Fails", () => ExpectFail("h0-01 | 0 | card:title | Hello", "h0-01 | 0 | card:title | Caf\u00e9", "non-ASCII"));
            add("Parse_TextOver100_Fails", () => ExpectFail("| Hello |", "| " + new string('x', 101) + " |", "limit 100"));
            add("Parse_DuplicateId_Fails", () => ExpectFail("h1-01 |", "h0-01 |", "duplicate ID 'h0-01'"));
            add("Parse_UnknownVisualKind_Fails", () => ExpectFail("card:work", "video:work", "visual"));
            add("Parse_VisualTargetMissing_Fails", Parse_VisualTargetMissing_Fails);
            add("Parse_SceneWithoutLine_Fails", Parse_SceneWithoutLine_Fails);
            add("Parse_ClipAnchorOffset_Accepted", Parse_ClipAnchorOffset_Accepted);
            add("Parse_ClipAnchorBadOffset_Fails", Parse_ClipAnchorBadOffset_Fails);

            // ---- HiringStoryboard: Fill
            add("Fill_ReplacesPlaceholders", Fill_ReplacesPlaceholders);
            add("Fill_UnknownPlaceholder_Fails", Fill_UnknownPlaceholder_Fails);
            add("Fill_FactNotInFactsTable_Fails", Fill_FactNotInFactsTable_Fails);

            // ---- DiagramRenderer
            add("Diagram_CellRect_GridMath", Diagram_CellRect_GridMath);
            add("Diagram_StepsAccumulate", Diagram_StepsAccumulate);
            add("Diagram_ArrowUnknownId_Fails", Diagram_ArrowUnknownId_Fails);
            add("Diagram_CellOutsideGrid_Fails", Diagram_CellOutsideGrid_Fails);
            add("Diagram_BoxesOverlap_Fails", Diagram_BoxesOverlap_Fails);
            add("Diagram_TextTooLong_Fails", Diagram_TextTooLong_Fails);
            add("Diagram_Png_Is1920x960", Diagram_Png_Is1920x960);
            add("Diagram_SameRowBoxes_ShareTopAndHeight", Diagram_SameRowBoxes_ShareTopAndHeight);
            add("Diagram_FontUniformPerKind", Diagram_FontUniformPerKind);
            add("Diagram_Arrow_StraightAtEdgeMidpoints", Diagram_Arrow_StraightAtEdgeMidpoints);
            add("Diagram_Arrow_ElbowIsRightAngle", Diagram_Arrow_ElbowIsRightAngle);
            add("Diagram_Arrow_CrossingBox_Fails", Diagram_Arrow_CrossingBox_Fails);
            add("Diagram_Arrow_NoRoom_Fails", Diagram_Arrow_NoRoom_Fails);
            add("Diagram_AdjacentStack_FourBoxesWithArrows_Renders", Diagram_AdjacentStack_FourBoxesWithArrows_Renders);
            add("Diagram_Arrow_DifferentWidths_StaysOnBoth", Diagram_Arrow_DifferentWidths_StaysOnBoth);
            add("Diagram_ThreeLines_Fails", Diagram_ThreeLines_Fails);
            add("Diagram_ContentCentred", Diagram_ContentCentred);
            add("Diagram_Text_IsGreyscale", Diagram_Text_IsGreyscale);
            add("Diagram_Grid_ColumnsAndRowsEqual", Diagram_Grid_ColumnsAndRowsEqual);
            add("Diagram_Content_CentredVertically", Diagram_Content_CentredVertically);
            add("Diagram_LongWord_NeverBreaksMidWord", Diagram_LongWord_NeverBreaksMidWord);
            add("Diagram_FutureSteps_FaintPlaceholders", Diagram_FutureSteps_FaintPlaceholders);

            // ---- HiringPlan: computed timeline and segments
            add("Plan_LineTiming", Plan_LineTiming);
            add("Plan_SegmentsMergeSameVisual", Plan_SegmentsMergeSameVisual);
            add("Plan_ClipShorterThanNarration_HoldsLastFrame", Plan_ClipShorterThanNarration_HoldsLastFrame);
            add("Plan_ClipLonger_IsCut", Plan_ClipLonger_IsCut);
            add("Plan_ClipAnchorMissing_Fails", Plan_ClipAnchorMissing_Fails);
            add("Plan_ClipNegativeLength_Fails", Plan_ClipNegativeLength_Fails);
            add("Plan_ClipAnchorOffset_ShiftsSource", Plan_ClipAnchorOffset_ShiftsSource);
            add("Plan_ClipAnchorOffsetBeforeFootage_Fails", Plan_ClipAnchorOffsetBeforeFootage_Fails);
            add("Plan_SceneStarts", Plan_SceneStarts);
            add("Timeline_RoundTrips", Timeline_RoundTrips);
            return cases;
        }

        // ---------------------------------------------------------------- the minimal valid storyboard

        private static readonly string[] SceneTargets = { "6", "30", "55", "60", "55", "25", "50", "45", "30", "8" };

        /// <summary>
        /// Ten scenes (each with one line), three cards, one clip, one diagram with two steps and three facts.
        /// Scene 1 shows the work card, scene 2 builds the diagram, scene 3 plays the clip, the rest show the title card.
        /// </summary>
        private static string ValidText()
        {
            var sb = new StringBuilder();
            sb.Append("# Hiring storyboard (selftest)\n\n");
            sb.Append("## Look\n\n| Key | Value |\n|---|---|\n| brand | #C04000 |\n| band | #1A1A1A |\n| font | Segoe UI |\n\n");

            sb.Append("## Scenes\n\n| Scene | Title | Target |\n|---|---|---|\n");
            for (int i = 0; i < SceneTargets.Length; i++) sb.Append("| " + i + " | Scene " + i + " | " + SceneTargets[i] + " |\n");

            sb.Append("\n## Cards\n\n| Card | Line | Text |\n|---|---|---|\n");
            sb.Append("| title | 1 | How I built it |\n");
            sb.Append("| title | 2 | A pizza shop system |\n");
            sb.Append("| work | 1 | {tests} tests, {coverage} covered |\n");
            sb.Append("| closing | 1 | Thank you - Arsh |\n");

            sb.Append("\n## Narration\n\n| ID | Scene | Visual | Text |\n|---|---|---|---|\n");
            for (int i = 0; i < SceneTargets.Length; i++)
            {
                string visual = i == 1 ? "card:work" : i == 3 ? "clip:demo" : "card:title";
                string text = i == 0 ? "Hello" : "Scene " + i + " narration";
                if (i == 2)
                {
                    sb.Append("| h2-01 | 2 | diagram:layers#1 | I built it in layers, {tests} tests |\n");
                    sb.Append("| h2-02 | 2 | diagram:layers#2 | The screen sits on top |\n");
                    continue;
                }
                sb.Append("| h" + i + "-01 | " + i + " | " + visual + " | " + text + " |\n");
            }

            sb.Append("\n## Clips\n\n| Clip | From | To |\n|---|---|---|\n");
            sb.Append("| demo | s1-01.start | s2-03.end |\n");

            sb.Append("\n## Diagrams\n\n| Diagram | Step | Kind | Id | Cell | Text | Target |\n|---|---|---|---|---|---|---|\n");
            sb.Append("| layers | 1 | heading | head | 1,1,6 | The layers |  |\n");
            sb.Append("| layers | 1 | box | data | 1,3,3 | Saved data |  |\n");
            sb.Append("| layers | 2 | box | screen | 4,3,3 | The screen, {tests} checks |  |\n");
            sb.Append("| layers | 2 | arrow | screen |  |  | data |\n");

            sb.Append("\n## Facts\n\n| Key | Kind | Source |\n|---|---|---|\n");
            sb.Append("| tests | measured | validation summary |\n");
            sb.Append("| coverage | measured | validation summary |\n");
            sb.Append("| upgrades | claim | the migration notes |\n");
            return sb.ToString();
        }

        /// <summary>The valid text with one exact replacement (the target must exist, so a case can never pass vacuously).</summary>
        private static string Mutated(string find, string replace)
        {
            string text = ValidText();
            if (text.IndexOf(find, StringComparison.Ordinal) < 0) throw new Exception("selftest bug: '" + find + "' not in the valid storyboard");
            return text.Replace(find, replace);
        }

        private static readonly Dictionary<string, string> GoodFacts = new Dictionary<string, string>
        {
            { "tests", "900" },
            { "coverage", "96.6%" },
        };

        // ---------------------------------------------------------------- assertions

        private static void Check(bool ok, string why)
        {
            if (!ok) throw new Exception(why);
        }

        private static void ExpectUsage(Action action, string fragment)
        {
            try
            {
                action();
            }
            catch (UsageException ex)
            {
                Check(ex.Message.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0,
                    "UsageException did not mention '" + fragment + "': " + ex.Message);
                return;
            }

            throw new Exception("expected a UsageException mentioning '" + fragment + "', but nothing was thrown");
        }

        private static void ExpectFail(string find, string replace, string fragment)
        {
            string text = Mutated(find, replace);
            ExpectUsage(() => HiringStoryboard.Parse(text), fragment);
        }

        // ---------------------------------------------------------------- parser cases

        private static void Parse_Valid_ReadsAllTables()
        {
            HiringStoryboard sb = HiringStoryboard.Parse(ValidText());
            Check(sb.Look.Count == 3, "Look has " + sb.Look.Count + " keys, expected 3");
            Check(sb.Look["brand"] == "#C04000", "Look brand is '" + sb.Look["brand"] + "'");
            Check(sb.Scenes.Count == 10, "Scenes has " + sb.Scenes.Count + ", expected 10");
            Check(sb.Scenes[2].Seconds == 55, "scene 2 target is " + sb.Scenes[2].Seconds);
            Check(sb.Cards.Count == 4, "Cards has " + sb.Cards.Count + ", expected 4");
            Check(sb.Lines.Count == 11, "Lines has " + sb.Lines.Count + ", expected 11");
            Check(sb.Lines[0].VisualKind == "card", "Lines[0].VisualKind is '" + sb.Lines[0].VisualKind + "'");
            Check(sb.Lines[0].VisualName == "title", "Lines[0].VisualName is '" + sb.Lines[0].VisualName + "'");

            HiringLine step2 = sb.Lines.First(l => l.Id == "h2-02");
            Check(step2.VisualKind == "diagram" && step2.VisualName == "layers", "h2-02 visual is " + step2.VisualKind + ":" + step2.VisualName);
            Check(step2.DiagramStep == 2, "h2-02 DiagramStep is " + step2.DiagramStep + ", expected 2");

            Check(sb.Clips.Count == 1 && sb.Clips["demo"].From == "s1-01.start" && sb.Clips["demo"].To == "s2-03.end", "Clips table not read");
            Check(sb.Diagrams.Count == 1 && sb.Diagrams["layers"].Count == 4, "Diagrams table not read");
            DiagramElement box = sb.Diagrams["layers"].First(e => e.Id == "screen" && e.Kind == "box");
            Check(box.Step == 2 && box.Col == 4 && box.Row == 3 && box.Span == 3, "box cell is " + box.Col + "," + box.Row + "," + box.Span + " step " + box.Step);
            DiagramElement arrow = sb.Diagrams["layers"].First(e => e.Kind == "arrow");
            Check(arrow.Target == "data", "arrow target is '" + arrow.Target + "'");
            Check(sb.Facts.Count == 3, "Facts has " + sb.Facts.Count + ", expected 3");
            Check(sb.NarrationLines().Count() == 11, "NarrationLines() yielded " + sb.NarrationLines().Count());
        }

        private static void Parse_VisualTargetMissing_Fails()
        {
            ExpectFail("card:work", "card:nosuchcard", "nosuchcard");
            ExpectFail("diagram:layers#2", "diagram:layers#9", "step 9");
            ExpectFail("diagram:layers#2", "diagram:nosuchdiagram#1", "nosuchdiagram");
            ExpectFail("clip:demo", "clip:nosuchclip", "nosuchclip");
        }

        private static void Parse_SceneWithoutLine_Fails()
        {
            // Drop scene 9's only line, which leaves that scene without narration.
            string text = ValidText();
            string line = "| h9-01 | 9 | card:title | Scene 9 narration |\n";
            Check(text.IndexOf(line, StringComparison.Ordinal) >= 0, "selftest bug: scene 9 line not found");
            string cut = text.Replace(line, string.Empty);
            ExpectUsage(() => HiringStoryboard.Parse(cut), "scene 9");
        }

        private static void Parse_ClipAnchorOffset_Accepted()
        {
            HiringStoryboard sb = HiringStoryboard.Parse(Mutated("| demo | s1-01.start | s2-03.end |", "| demo | s1-01.start+1.4 | s2-03.end-0.25 |"));
            Check(sb.Clips["demo"].From == "s1-01.start+1.4" && sb.Clips["demo"].To == "s2-03.end-0.25",
                "clip anchors read as '" + sb.Clips["demo"].From + "' and '" + sb.Clips["demo"].To + "'");
        }

        private static void Parse_ClipAnchorBadOffset_Fails()
        {
            ExpectFail("| demo | s1-01.start |", "| demo | s1-01.start+x |", "From 's1-01.start+x'");
            ExpectFail("| demo | s1-01.start |", "| demo | s1-01.start+ 1 |", "From");
            ExpectFail("| s2-03.end |", "| s2-03.end*2 |", "To 's2-03.end*2'");
            ExpectFail("| s2-03.end |", "| s2-03.end-0.1234 |", "To");
        }

        // ---------------------------------------------------------------- Fill cases

        private static void Fill_ReplacesPlaceholders()
        {
            HiringStoryboard filled = HiringStoryboard.Parse(ValidText()).Fill(GoodFacts);
            Check(filled.Lines.First(l => l.Id == "h2-01").Text == "I built it in layers, 900 tests", "line text is '" + filled.Lines.First(l => l.Id == "h2-01").Text + "'");
            Check(filled.Cards.First(c => c.Card == "work").Text == "900 tests, 96.6% covered", "card text is '" + filled.Cards.First(c => c.Card == "work").Text + "'");
            Check(filled.Diagrams["layers"].First(e => e.Id == "screen" && e.Kind == "box").Text == "The screen, 900 checks", "diagram text not filled");
            Check(filled.NarrationLines().First(n => n.Id == "h2-01").Text == "I built it in layers, 900 tests", "NarrationLines() not filled");
        }

        private static void Fill_UnknownPlaceholder_Fails()
        {
            HiringStoryboard sb = HiringStoryboard.Parse(Mutated("Scene 4 narration", "Scene {nope} narration"));
            ExpectUsage(() => sb.Fill(GoodFacts), "{nope}");
        }

        private static void Fill_FactNotInFactsTable_Fails()
        {
            HiringStoryboard sb = HiringStoryboard.Parse(ValidText());
            // supplied, but the Facts table never declares it as measured
            var extra = new Dictionary<string, string>(GoodFacts) { { "speed", "fast" } };
            ExpectUsage(() => sb.Fill(extra), "speed");
            // a claim is not measured, so it can not be filled in
            var claim = new Dictionary<string, string>(GoodFacts) { { "upgrades", "5" } };
            ExpectUsage(() => sb.Fill(claim), "upgrades");
        }

        // ---------------------------------------------------------------- diagram renderer cases

        private static readonly Dictionary<string, string> DiagramLook = new Dictionary<string, string>
        {
            { "brand", "#C04000" },
            { "band", "#1A1A1A" },
            { "font", "Segoe UI" },
        };

        private static DiagramElement Box(int step, string id, int col, int row, int span, string text)
        {
            return new DiagramElement { Step = step, Kind = "box", Id = id, Col = col, Row = row, Span = span, Text = text };
        }

        private static DiagramElement Arrow(int step, string from, string to)
        {
            return new DiagramElement { Step = step, Kind = "arrow", Id = from, Target = to, Span = 1 };
        }

        private static void ExpectFailure(Action action, string fragment)
        {
            try
            {
                action();
            }
            catch (DriverFailure ex)
            {
                Check(ex.Message.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0,
                    "DriverFailure did not mention '" + fragment + "': " + ex.Message);
                return;
            }

            throw new Exception("expected a DriverFailure mentioning '" + fragment + "', but nothing was thrown");
        }

        /// <summary>Renders into a fresh temp folder, runs the check on the result, and always deletes the folder.</summary>
        private static void WithRender(string name, IList<DiagramElement> elements, Action<List<string>> check)
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hiring-selftest-" + Guid.NewGuid().ToString("N"));
            try
            {
                check(DiagramRenderer.Render(name, elements, DiagramLook, dir));
            }
            finally
            {
                if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            }
        }

        private static void Diagram_CellRect_GridMath()
        {
            System.Drawing.Rectangle first = DiagramRenderer.CellRect(1, 1, 1);
            Check(first.X == 81 && first.Y == 80, "cell 1,1 starts at " + first.X + "," + first.Y + ", expected 81,80 (80 margin plus half of the 2 px left over by equal 233 px columns)");
            System.Drawing.Rectangle wide = DiagramRenderer.CellRect(1, 1, 6);
            Check(wide.Right == 1839 && 1920 - wide.Right == wide.X, "cell 1,1,6 spans " + wide.X + ".." + wide.Right + ", expected 81..1839 (symmetric margins)");
            System.Drawing.Rectangle last = DiagramRenderer.CellRect(6, 4, 1);
            Check(last.Right == 1839 && last.Bottom == 880, "cell 6,4 ends at " + last.Right + "," + last.Bottom + ", expected 1839,880");
            System.Drawing.Rectangle second = DiagramRenderer.CellRect(2, 2, 1);
            Check(second.X - first.Right == 72, "column gutter is " + (second.X - first.Right) + ", expected 72");
            Check(second.Y - first.Bottom == 72, "row gutter is " + (second.Y - first.Bottom) + ", expected 72");
        }

        private static void Diagram_StepsAccumulate()
        {
            var els = new List<DiagramElement> { Box(1, "a", 1, 2, 2, "First"), Box(2, "b", 4, 2, 2, "Second") };
            WithRender("steps", els, paths =>
            {
                Check(paths.Count == 2, "expected 2 PNGs, got " + paths.Count);
                Check(paths[0].EndsWith("steps-1.png", StringComparison.Ordinal) && paths[1].EndsWith("steps-2.png", StringComparison.Ordinal),
                    "unexpected names " + string.Join(", ", paths));
                System.Drawing.Rectangle second = DiagramRenderer.CellRect(4, 2, 2);
                System.Drawing.Point shift = DiagramRenderer.ContentShift(els);
                int dx = shift.X, dy = shift.Y;
                int cx = second.X + second.Width / 2 + dx, cy = second.Y + second.Height / 2 + dy;
                System.Drawing.Color one, two, firstBoxInOne;
                System.Drawing.Rectangle firstRect = DiagramRenderer.CellRect(1, 2, 2);
                using (var b1 = new System.Drawing.Bitmap(paths[0]))
                using (var b2 = new System.Drawing.Bitmap(paths[1]))
                {
                    one = b1.GetPixel(cx, cy);
                    two = b2.GetPixel(cx, cy);
                    firstBoxInOne = b1.GetPixel(firstRect.X + dx + 40, firstRect.Y + dy + 40);
                    Check(b2.GetPixel(firstRect.X + dx + 40, firstRect.Y + dy + 40) == firstBoxInOne, "step 1 box is missing from the step 2 image");
                }

                Check(one != two, "the step 2 box centre is the same colour (" + one + ") in both images");
                Check(firstBoxInOne.ToArgb() == System.Drawing.Color.White.ToArgb(), "a box is not white inside, got " + firstBoxInOne);
            });
        }

        private static void Diagram_ArrowUnknownId_Fails()
        {
            var els = new List<DiagramElement> { Box(1, "a", 1, 2, 2, "First"), Arrow(1, "a", "nosuchbox") };
            ExpectFailure(() => WithRender("bad", els, p => { }), "nosuchbox");
            var els2 = new List<DiagramElement> { Box(1, "a", 1, 2, 2, "First"), Arrow(1, "ghost", "a") };
            ExpectFailure(() => WithRender("bad", els2, p => { }), "ghost");
        }

        private static void Diagram_CellOutsideGrid_Fails()
        {
            ExpectFailure(() => WithRender("bad", new List<DiagramElement> { Box(1, "a", 1, 5, 1, "Low") }, p => { }), "grid");
            ExpectFailure(() => WithRender("bad", new List<DiagramElement> { Box(1, "a", 5, 1, 3, "Wide") }, p => { }), "grid");
            ExpectFailure(() => WithRender("bad", new List<DiagramElement> { Box(1, "a", 0, 1, 1, "Zero") }, p => { }), "grid");
        }

        private static void Diagram_BoxesOverlap_Fails()
        {
            var els = new List<DiagramElement> { Box(1, "a", 1, 2, 3, "First"), Box(2, "b", 3, 2, 2, "Second") };
            ExpectFailure(() => WithRender("bad", els, p => { }), "overlap");
        }

        private static void Diagram_TextTooLong_Fails()
        {
            var els = new List<DiagramElement> { Box(1, "a", 1, 2, 1, new string('x', 300)) };
            ExpectFailure(() => WithRender("bad", els, p => { }), "too long");
            var words = new List<DiagramElement> { Box(1, "a", 1, 2, 1, string.Join(" ", System.Linq.Enumerable.Repeat("word", 60))) };
            ExpectFailure(() => WithRender("bad", words, p => { }), "too long");
        }

        private static void Diagram_Png_Is1920x960()
        {
            var els = new List<DiagramElement>
            {
                new DiagramElement { Step = 1, Kind = "heading", Id = "h", Col = 1, Row = 1, Span = 6, Text = "The layers" },
                Box(1, "a", 2, 2, 4, "Top layer"),
                Box(1, "b", 2, 4, 4, "Bottom layer"),
                new DiagramElement { Step = 1, Kind = "chip", Id = "c", Col = 1, Row = 3, Span = 1, Text = "A label" },
                Arrow(1, "a", "b"),
            };
            WithRender("size", els, paths =>
            {
                Check(paths.Count == 1, "expected 1 PNG, got " + paths.Count);
                using (var bmp = new System.Drawing.Bitmap(paths[0]))
                {
                    Check(bmp.Width == 1920 && bmp.Height == 960, "PNG is " + bmp.Width + "x" + bmp.Height + ", expected 1920x960");
                    System.Drawing.Color corner = bmp.GetPixel(5, 5);
                    Check(corner.ToArgb() == System.Drawing.ColorTranslator.FromHtml("#C04000").ToArgb(), "background is " + corner + ", expected the brand colour");
                }
            });
        }

        private static void Diagram_SameRowBoxes_ShareTopAndHeight()
        {
            var a = Box(1, "a", 1, 2, 1, "A");
            var b = Box(1, "b", 3, 2, 2, "B");
            var c = Box(1, "c", 6, 2, 1, "C");
            var below = Box(1, "d", 1, 4, 1, "D");
            System.Drawing.Rectangle ra = DiagramRenderer.ShapeRect(a), rb = DiagramRenderer.ShapeRect(b), rc = DiagramRenderer.ShapeRect(c);
            Check(ra.Y == rb.Y && rb.Y == rc.Y, "same-row boxes start at " + ra.Y + ", " + rb.Y + ", " + rc.Y);
            Check(ra.Height == rb.Height && rb.Height == rc.Height, "same-row boxes are " + ra.Height + ", " + rb.Height + ", " + rc.Height + " high");
            System.Drawing.Rectangle rd = DiagramRenderer.ShapeRect(below);
            Check(rd.X == ra.X && rd.Width == ra.Width, "same-column boxes differ: " + ra + " and " + rd);
            Check(Math.Abs(rb.X - ra.Right - (2 * DiagramRenderer.Gutter + ra.Width)) <= 1, "column gap between a and b is " + (rb.X - ra.Right) + ", expected an empty column plus two gutters");
        }

        private static void Diagram_FontUniformPerKind()
        {
            var els = new List<DiagramElement>
            {
                Box(1, "short", 1, 2, 1, "Short"),
                Box(1, "long", 3, 2, 1, "A box with more words in it"),
                Box(1, "other", 5, 2, 1, "Other"),
                new DiagramElement { Step = 1, Kind = "chip", Id = "c1", Col = 1, Row = 4, Span = 1, Text = "One" },
                new DiagramElement { Step = 1, Kind = "chip", Id = "c2", Col = 3, Row = 4, Span = 1, Text = "A longer label" },
            };
            Dictionary<DiagramElement, float> fonts = DiagramRenderer.PlanFonts("fonts", els, "Segoe UI");
            Check(fonts[els[0]] == fonts[els[1]] && fonts[els[1]] == fonts[els[2]], "box font sizes differ: " + fonts[els[0]] + ", " + fonts[els[1]] + ", " + fonts[els[2]]);
            Check(fonts[els[0]] < DiagramRenderer.StartFontPx, "the long box did not shrink the others (size " + fonts[els[0]] + ")");
            Check(fonts[els[3]] == fonts[els[4]], "chip font sizes differ: " + fonts[els[3]] + ", " + fonts[els[4]]);
            Check(fonts[els[0]] >= DiagramRenderer.MinFontPx && fonts[els[3]] >= DiagramRenderer.MinFontPx, "font below the floor");
        }

        private static void Diagram_Arrow_StraightAtEdgeMidpoints()
        {
            var obstacles = new List<System.Drawing.Rectangle>();
            // horizontal: boxes in one row with a free column between them
            System.Drawing.Rectangle left = DiagramRenderer.CellRect(1, 2, 1), right = DiagramRenderer.CellRect(3, 2, 1);
            List<System.Drawing.Point> h = DiagramRenderer.PlanArrow("h", left, right, obstacles);
            Check(h.Count == 2, "a straight arrow has " + h.Count + " points");
            Check(h[0].X == left.Right + 12 && h[1].X == right.Left - 12, "horizontal gaps are " + (h[0].X - left.Right) + " and " + (right.Left - h[1].X) + ", expected 12 and 12");
            int midY = left.Y + left.Height / 2;
            Check(h[0].Y == midY && h[1].Y == midY, "horizontal arrow is at y " + h[0].Y + "/" + h[1].Y + ", expected " + midY);
            // vertical: boxes in one column with a free row between them
            System.Drawing.Rectangle top = DiagramRenderer.CellRect(2, 1, 2), bottom = DiagramRenderer.CellRect(2, 3, 2);
            List<System.Drawing.Point> v = DiagramRenderer.PlanArrow("v", top, bottom, obstacles);
            Check(v[0].Y == top.Bottom + 12 && v[1].Y == bottom.Top - 12, "vertical gaps are " + (v[0].Y - top.Bottom) + " and " + (bottom.Top - v[1].Y) + ", expected 12 and 12");
            int midX = top.X + top.Width / 2;
            Check(Math.Abs(v[0].X - midX) <= 1 && v[0].X == v[1].X, "vertical arrow is at x " + v[0].X + "/" + v[1].X + ", expected " + midX);
            // upwards and leftwards work the same way
            List<System.Drawing.Point> up = DiagramRenderer.PlanArrow("up", bottom, top, obstacles);
            Check(up[0].Y == bottom.Top - 12 && up[1].Y == top.Bottom + 12, "upward arrow gaps are wrong: " + up[0] + " " + up[1]);
        }

        private static void Diagram_Arrow_ElbowIsRightAngle()
        {
            System.Drawing.Rectangle from = DiagramRenderer.CellRect(1, 2, 1), to = DiagramRenderer.CellRect(3, 4, 1);
            var obstacles = new List<System.Drawing.Rectangle> { from, to };
            List<System.Drawing.Point> p = DiagramRenderer.PlanArrow("elbow", from, to, obstacles);
            Check(p.Count == 3, "an elbow arrow has " + p.Count + " points, expected 3");
            Check((p[0].Y == p[1].Y && p[1].X == p[2].X) || (p[0].X == p[1].X && p[1].Y == p[2].Y), "the elbow is not made of one horizontal and one vertical leg: " + string.Join(" ", p));
            Check(p[0].X == from.Right + 12 && p[0].Y == from.Y + from.Height / 2, "the elbow does not leave the middle of the source edge 12 px out: " + p[0]);
            Check(Math.Abs(p[2].X - (to.X + to.Width / 2)) <= 1 && p[2].Y == to.Top - 12, "the elbow does not arrive at the middle of the target edge 12 px short: " + p[2]);
        }

        private static void Diagram_Arrow_CrossingBox_Fails()
        {
            // a and c share a row with b between them: the straight arrow would run through b
            var els = new List<DiagramElement>
            {
                Box(1, "a", 1, 2, 1, "A"), Box(1, "b", 3, 2, 1, "B"), Box(1, "c", 5, 2, 1, "C"), Arrow(1, "a", "c"),
            };
            ExpectFailure(() => WithRender("cross", els, p => { }), "cross");
        }

        private static void Diagram_Arrow_NoRoom_Fails()
        {
            // two 12 px gaps plus a head and a shaft need 72 px; shapes 60 px apart leave no visible arrow
            var obstacles = new List<System.Drawing.Rectangle>();
            var a = new System.Drawing.Rectangle(100, 100, 200, 100);
            var below = new System.Drawing.Rectangle(100, 260, 200, 100);
            var beside = new System.Drawing.Rectangle(360, 100, 200, 100);
            ExpectFailure(() => DiagramRenderer.PlanArrow("tight", a, below, obstacles), "no room");
            ExpectFailure(() => DiagramRenderer.PlanArrow("tight", a, beside, obstacles), "no room");
            // neighbouring cells (72 px apart) are enough: a 48 px arrow
            System.Drawing.Rectangle c1 = DiagramRenderer.CellRect(2, 1, 1), c2 = DiagramRenderer.CellRect(2, 2, 1);
            List<System.Drawing.Point> ok = DiagramRenderer.PlanArrow("adjacent", c1, c2, obstacles);
            Check(ok[1].Y - ok[0].Y == 48, "adjacent-cell arrow is " + (ok[1].Y - ok[0].Y) + " px long, expected 48");
        }

        private static void Diagram_AdjacentStack_FourBoxesWithArrows_Renders()
        {
            var els = new List<DiagramElement>
            {
                Box(1, "l1", 2, 1, 4, "Screens"), Box(1, "l2", 2, 2, 4, "Rules"), Box(1, "l3", 2, 3, 4, "Storage"), Box(1, "l4", 2, 4, 4, "Files"),
                Arrow(1, "l1", "l2"), Arrow(1, "l2", "l3"), Arrow(1, "l3", "l4"),
            };
            WithRender("stack4", els, paths =>
            {
                Check(paths.Count == 1, "expected 1 PNG, got " + paths.Count);
                System.Drawing.Point shift = DiagramRenderer.ContentShift(els);
                int dx = shift.X, dy = shift.Y;
                using (var bmp = new System.Drawing.Bitmap(paths[0]))
                    for (int row = 1; row <= 3; row++)
                    {
                        System.Drawing.Rectangle upper = DiagramRenderer.CellRect(2, row, 4), lower = DiagramRenderer.CellRect(2, row + 1, 4);
                        int x = upper.X + upper.Width / 2 + dx, y = (upper.Bottom + lower.Top) / 2 + dy;
                        System.Drawing.Color c = bmp.GetPixel(x, y);
                        Check(c.ToArgb() == System.Drawing.Color.White.ToArgb(), "no white arrow between layer " + row + " and " + (row + 1) + " (pixel " + x + "," + y + " is " + c + ")");
                    }
            });
        }

        private static void Diagram_Arrow_DifferentWidths_StaysOnBoth()
        {
            // a wide box over a narrow one that is not centred under it: the arrow runs through the shared columns
            System.Drawing.Rectangle wide = DiagramRenderer.CellRect(1, 1, 4), narrow = DiagramRenderer.CellRect(3, 2, 2);
            List<System.Drawing.Point> p = DiagramRenderer.PlanArrow("widths", wide, narrow, new List<System.Drawing.Rectangle>());
            int lo = Math.Max(wide.Left, narrow.Left), hi = Math.Min(wide.Right, narrow.Right);
            Check(p[0].X == p[1].X, "the arrow is not vertical: " + p[0] + " " + p[1]);
            Check(Math.Abs(p[0].X - (lo + hi) / 2) <= 1, "the arrow is at x " + p[0].X + ", expected the middle of the shared columns " + (lo + hi) / 2);
            Check(p[0].X > wide.Left && p[0].X < wide.Right && p[0].X > narrow.Left && p[0].X < narrow.Right, "the arrow is off one of the boxes");
            // both centred on the same line: the common centre
            System.Drawing.Rectangle a = DiagramRenderer.CellRect(2, 1, 4), b = DiagramRenderer.CellRect(3, 2, 2);
            List<System.Drawing.Point> q = DiagramRenderer.PlanArrow("centred", a, b, new List<System.Drawing.Rectangle>());
            int common = a.X + a.Width / 2;
            Check(Math.Abs(q[0].X - common) <= 1, "centred boxes: arrow at x " + q[0].X + ", expected the common centre " + common);
        }

        private static void Diagram_ThreeLines_Fails()
        {
            // about 70 characters: a third line at every size down to the floor in a one-column box
            var els = new List<DiagramElement> { Box(1, "a", 1, 2, 1, "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi") };
            ExpectFailure(() => WithRender("lines", els, p => { }), "too long");
        }

        private static void Diagram_ContentCentred()
        {
            // content only in the left three columns: the renderer must move it to the middle of the canvas
            // (a full-width heading is already centred and is left out, so only the rows below it are scanned, after the vertical shift)
            var els = new List<DiagramElement>
            {
                new DiagramElement { Step = 1, Kind = "heading", Id = "h", Col = 1, Row = 1, Span = 6, Text = "A heading" },
                Box(1, "a", 1, 2, 2, "Left box"),
                Box(1, "b", 3, 3, 1, "Corner"),
            };
            WithRender("centre", els, paths =>
            {
                using (var bmp = new System.Drawing.Bitmap(paths[0]))
                {
                    System.Drawing.Color brand = System.Drawing.ColorTranslator.FromHtml("#C04000");
                    int minX = int.MaxValue, maxX = -1;
                    for (int y = 360; y < bmp.Height; y += 2)
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            System.Drawing.Color c = bmp.GetPixel(x, y);
                            if (Math.Abs(c.R - brand.R) + Math.Abs(c.G - brand.G) + Math.Abs(c.B - brand.B) > 60)
                            {
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                            }
                        }

                    Check(maxX > minX, "nothing was drawn");
                    double centre = (minX + maxX + 1) / 2.0;
                    Check(Math.Abs(centre - 960) <= 1.0, "content spans " + minX + ".." + maxX + ", centre " + centre + ", expected 960 within 1 px");
                }
            });
        }

        private static void Diagram_Grid_ColumnsAndRowsEqual()
        {
            int cw = DiagramRenderer.CellRect(1, 1, 1).Width, ch = DiagramRenderer.CellRect(1, 1, 1).Height;
            for (int c = 1; c <= 6; c++)
                Check(DiagramRenderer.CellRect(c, 1, 1).Width == cw, "column " + c + " is " + DiagramRenderer.CellRect(c, 1, 1).Width + " px wide, column 1 is " + cw);
            for (int r = 1; r <= 4; r++)
                Check(DiagramRenderer.CellRect(1, r, 1).Height == ch, "row " + r + " is " + DiagramRenderer.CellRect(1, r, 1).Height + " px high, row 1 is " + ch);
            for (int c = 1; c < 6; c++)
                Check(DiagramRenderer.CellRect(c + 1, 1, 1).X - DiagramRenderer.CellRect(c, 1, 1).Right == 72, "column gutter after column " + c + " is not 72");
            for (int r = 1; r < 4; r++)
                Check(DiagramRenderer.CellRect(1, r + 1, 1).Y - DiagramRenderer.CellRect(1, r, 1).Bottom == 72, "row gutter after row " + r + " is not 72");
            System.Drawing.Rectangle all = DiagramRenderer.CellRect(1, 1, 6);
            Check(Math.Abs(all.X - (1920 - all.Right)) <= 1, "left and right margins are " + all.X + " and " + (1920 - all.Right));
            Check(Math.Abs(DiagramRenderer.CellRect(1, 1, 1).Y - (960 - DiagramRenderer.CellRect(1, 4, 1).Bottom)) <= 1, "top and bottom margins differ");
            Check(DiagramRenderer.CellRect(1, 1, 2).Width == 2 * cw + 72, "a 2-column span is not two columns plus one gutter");
        }

        private static void Diagram_Content_CentredVertically()
        {
            var els = new List<DiagramElement> { Box(1, "a", 2, 1, 4, "Top row"), Box(1, "b", 2, 2, 4, "Second row") };
            WithRender("vcentre", els, paths =>
            {
                using (var bmp = new System.Drawing.Bitmap(paths[0]))
                {
                    System.Drawing.Color brand = System.Drawing.ColorTranslator.FromHtml("#C04000");
                    int minY = int.MaxValue, maxY = -1;
                    for (int y = 0; y < bmp.Height; y++)
                    {
                        System.Drawing.Color c = bmp.GetPixel(960, y);
                        if (Math.Abs(c.R - brand.R) + Math.Abs(c.G - brand.G) + Math.Abs(c.B - brand.B) > 60)
                        {
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }

                    Check(maxY > minY, "nothing was drawn");
                    int top = minY, bottom = bmp.Height - (maxY + 1);
                    Check(Math.Abs(top - bottom) <= 1, "space above is " + top + " px, below is " + bottom + " px");
                    Check(top > 150, "the content still sits high on the canvas (top space " + top + " px)");
                }
            });
        }

        private static void Diagram_LongWord_NeverBreaksMidWord()
        {
            foreach (string word in new[] { "Infrastructure", "Configuration", "Authentication", "Internationalization" })
            {
                var els = new List<DiagramElement> { Box(1, "a", 3, 2, 1, word) };
                try
                {
                    WithRender("longword", els, paths =>
                    {
                        // One line of text means one band of dark rows inside the box; a mid-word break would make two.
                        System.Drawing.Point shift = DiagramRenderer.ContentShift(els);
                        System.Drawing.Rectangle box = DiagramRenderer.CellRect(3, 2, 1);
                        using (var bmp = new System.Drawing.Bitmap(paths[0]))
                        {
                            int bands = 0;
                            bool inBand = false;
                            for (int y = box.Top + 30 + shift.Y; y < box.Bottom - 30 + shift.Y; y++)
                            {
                                bool dark = false;
                                for (int x = box.Left + 6 + shift.X; x < box.Right - 6 + shift.X && !dark; x++)
                                    dark = bmp.GetPixel(x, y).R < 128;
                                if (dark && !inBand) bands++;
                                inBand = dark;
                            }

                            Check(bands == 1, "'" + word + "' was drawn in " + bands + " text lines instead of one");
                        }

                        Dictionary<DiagramElement, float> fonts = DiagramRenderer.PlanFonts("longword", els, "Segoe UI");
                        Check(fonts[els[0]] >= DiagramRenderer.MinFontPx, "'" + word + "' got font size " + fonts[els[0]]);
                    });
                }
                catch (DriverFailure ex)
                {
                    Check(ex.Message.IndexOf("too long", StringComparison.OrdinalIgnoreCase) >= 0, "'" + word + "' failed for another reason: " + ex.Message);
                }
            }
        }

        private static void Diagram_FutureSteps_FaintPlaceholders()
        {
            // Step 1 must already show where the step 2 box and arrow will go (a thin light outline, no fill, no text),
            // so every frame is balanced and nothing moves between steps; step 2 draws the real box over it.
            var els = new List<DiagramElement> { Box(1, "a", 1, 2, 2, "First"), Box(2, "b", 4, 2, 2, "Second"), Arrow(2, "a", "b") };
            WithRender("future", els, paths =>
            {
                System.Drawing.Point shift = DiagramRenderer.ContentShift(els);
                System.Drawing.Rectangle b = DiagramRenderer.CellRect(4, 2, 2), a = DiagramRenderer.CellRect(1, 2, 2);
                System.Drawing.Color brand = System.Drawing.ColorTranslator.FromHtml("#C04000");
                System.Drawing.Color tint = DiagramRenderer.PlaceholderColor(brand);
                Func<System.Drawing.Color, System.Drawing.Color, int> dist = (p, q) => Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B);
                int midX = b.X + b.Width / 2 + shift.X, midY = b.Y + b.Height / 2 + shift.Y;
                int arrowX = (a.Right + b.Left) / 2 + shift.X;
                using (var one = new System.Drawing.Bitmap(paths[0]))
                using (var two = new System.Drawing.Bitmap(paths[1]))
                {
                    bool outline = false;
                    for (int y = b.Top - 2 + shift.Y; y <= b.Top + 6 + shift.Y && !outline; y++)
                        outline = dist(one.GetPixel(midX, y), tint) <= 12;
                    Check(outline, "step 1 has no placeholder outline on the top edge of the step 2 box (x " + midX + ", near y " + (b.Top + shift.Y) + ")");
                    bool left = false;
                    for (int x = b.Left - 2 + shift.X; x <= b.Left + 6 + shift.X && !left; x++)
                        left = dist(one.GetPixel(x, midY - 60), tint) <= 12;
                    Check(left, "step 1 has no placeholder outline on the left edge of the step 2 box");
                    System.Drawing.Color centre = one.GetPixel(midX, midY);
                    Check(centre.ToArgb() != System.Drawing.Color.White.ToArgb(), "the step 2 box centre is already white in step 1");
                    Check(dist(centre, brand) <= 3, "the placeholder is filled or has text: its centre is " + centre + ", expected the brand colour");
                    Check(dist(one.GetPixel(arrowX, midY), tint) <= 12, "step 1 has no faint arrow placeholder (pixel " + one.GetPixel(arrowX, midY) + ")");
                    Check(two.GetPixel(arrowX, midY).ToArgb() == System.Drawing.Color.White.ToArgb(), "step 2 does not draw the real white arrow over the placeholder");
                    Check(two.GetPixel(midX, midY).ToArgb() == System.Drawing.Color.White.ToArgb(), "step 2 does not draw the real white box over the placeholder");
                    Check(dist(two.GetPixel(midX, b.Top + 2 + shift.Y), System.Drawing.Color.White) <= 3, "the placeholder outline still shows inside the real box at step 2");
                }
            });
        }

        private static void Diagram_Text_IsGreyscale()
        {
            // ClearType would put coloured fringes on the edges of the letters; greyscale anti-aliasing never does.
            var els = new List<DiagramElement>
            {
                Box(1, "a", 2, 1, 2, "Greyscale text"),
                new DiagramElement { Step = 1, Kind = "chip", Id = "c", Col = 4, Row = 1, Span = 2, Text = "A chip" },
            };
            WithRender("grey", els, paths =>
            {
                System.Drawing.Point shift = DiagramRenderer.ContentShift(els);
                using (var bmp = new System.Drawing.Bitmap(paths[0]))
                    foreach (System.Drawing.Rectangle cell in new[] { DiagramRenderer.CellRect(2, 1, 2), DiagramRenderer.CellRect(4, 1, 2) })
                    {
                        int checkedPixels = 0;
                        for (int y = cell.Top + 40 + shift.Y; y < cell.Bottom - 40 + shift.Y; y++)
                            for (int x = cell.Left + 30 + shift.X; x < cell.Right - 30 + shift.X; x++)
                            {
                                System.Drawing.Color c = bmp.GetPixel(x, y);
                                int spread = Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));
                                Check(spread <= 2, "coloured text pixel " + c + " at " + x + "," + y);
                                checkedPixels++;
                            }

                        Check(checkedPixels > 1000, "scanned too few pixels");
                    }
            });
        }

        // ---------------------------------------------------------------- plan cases

        /// <summary>A demo run's timeline with the given lines (id, start, end).</summary>
        private static DemoTimeline DemoWith(params object[] idStartEnd)
        {
            var sb = new StringBuilder("{\"aborted\": false, \"lines\": [");
            for (int i = 0; i < idStartEnd.Length; i += 3)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("{\"id\": \"" + idStartEnd[i] + "\", \"scene\": 1, \"text\": \"x\", \"start\": " +
                          Convert.ToString(idStartEnd[i + 1], System.Globalization.CultureInfo.InvariantCulture) + ", \"audioEnd\": 0, \"end\": " +
                          Convert.ToString(idStartEnd[i + 2], System.Globalization.CultureInfo.InvariantCulture) + ", \"duration\": 0}");
            }

            return DemoTimeline.Parse(sb.Append("]}").ToString());
        }

        /// <summary>A storyboard built in code: line i is in scene i and shows visuals[i] (card:x, diagram:x#n or clip:x).</summary>
        private static HiringStoryboard Mini(string from, string to, params string[] visuals)
        {
            var sb = new HiringStoryboard();
            sb.Clips["demo"] = new ClipSpec { Name = "demo", From = from, To = to };
            for (int i = 0; i < visuals.Length; i++)
            {
                sb.Scenes.Add(new SceneInfo { Scene = i, Title = "Scene " + i, Seconds = 10 });
                string kind = visuals[i].Substring(0, visuals[i].IndexOf(':'));
                string rest = visuals[i].Substring(visuals[i].IndexOf(':') + 1);
                sb.Lines.Add(new HiringLine { Id = "h" + i + "-01", Scene = i, Visual = visuals[i], Text = "Line " + i, VisualKind = kind, VisualName = rest, DiagramStep = 0 });
            }

            return sb;
        }

        private static Dictionary<string, double> Secs(HiringStoryboard sb, double all, params object[] overrides)
        {
            var d = new Dictionary<string, double>();
            foreach (HiringLine l in sb.Lines) d[l.Id] = all;
            for (int i = 0; i < overrides.Length; i += 2) d[(string)overrides[i]] = Convert.ToDouble(overrides[i + 1]);
            return d;
        }

        private static void Near(double actual, double expected, string what)
        {
            Check(Math.Abs(actual - expected) < 0.0005, what + " is " + actual.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) +
                                                         ", expected " + expected.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static void Plan_LineTiming()
        {
            HiringStoryboard sb = Mini("s1-01.start", "s1-01.end", "card:title", "card:work");
            HiringPlan plan = HiringPlan.Build(sb, new Dictionary<string, double> { { "h0-01", 2.0 }, { "h1-01", 3.0 } }, DemoWith("s1-01", 1, 2));
            Check(plan.Lines.Count == 2, "plan has " + plan.Lines.Count + " lines");
            Near(plan.Lines[0].Start, 0.6, "line 1 start");
            Near(plan.Lines[0].AudioEnd, 2.6, "line 1 audioEnd");
            Near(plan.Lines[0].End, 2.6, "line 1 end (== audioEnd)");
            Near(plan.Lines[1].Start, 3.1, "line 2 start");
            Near(plan.Lines[1].AudioEnd, 6.1, "line 2 audioEnd");
            Near(plan.Lines[1].Duration, 3.0, "line 2 duration");
            Near(plan.Total, 7.6, "Total");
        }

        private static void Plan_SegmentsMergeSameVisual()
        {
            HiringStoryboard sb = HiringStoryboard.Parse(ValidText());
            HiringPlan plan = HiringPlan.Build(sb, Secs(sb, 2.0), DemoWith("s1-01", 10, 11, "s2-03", 12, 14));
            // title (h0), work (h1), layers#1, layers#2, clip, then h4..h9 all show the title card: one segment
            Check(plan.Segments.Count == 6, "expected 6 segments, got " + plan.Segments.Count + ": " + string.Join(", ", plan.Segments.ConvertAll(s => s.Kind + ":" + s.Name + "#" + s.Step)));
            PlanSegment last = plan.Segments[5];
            Check(last.Kind == "card" && last.Name == "title", "last segment is " + last.Kind + ":" + last.Name);
            Near(last.Start, plan.Lines.First(l => l.Id == "h4-01").Start, "merged segment start");
            Near(last.End, plan.Total, "merged segment end");
            Near(plan.Segments[0].Start, 0, "first segment start");
            for (int i = 1; i < plan.Segments.Count; i++)
                Near(plan.Segments[i].Start, plan.Segments[i - 1].End, "segment " + i + " start (contiguous)");
            Check(plan.Segments[2].Kind == "diagram" && plan.Segments[2].Step == 1 && plan.Segments[3].Step == 2, "diagram steps not in order");
        }

        private static void Plan_ClipShorterThanNarration_HoldsLastFrame()
        {
            // the segment is audio + 0.5 s gap: 4.5 + 0.5 = 5.0 s; the source is 2.0 s long
            HiringStoryboard sb = Mini("s1-01.start", "s1-01.end", "card:title", "clip:demo", "card:title");
            HiringPlan plan = HiringPlan.Build(sb, Secs(sb, 2.0, "h1-01", 4.5), DemoWith("s1-01", 100, 102));
            PlanSegment clip = plan.Segments.First(s => s.Kind == "clip");
            Near(clip.End - clip.Start, 5.0, "segment length");
            Near(clip.SrcStart, 100, "srcStart");
            Near(clip.Play, 2.0, "play");
            Near(clip.Hold, 3.0, "hold");
        }

        private static void Plan_ClipLonger_IsCut()
        {
            HiringStoryboard sb = Mini("s1-01.start", "s1-01.end", "card:title", "clip:demo", "card:title");
            HiringPlan plan = HiringPlan.Build(sb, Secs(sb, 2.0, "h1-01", 3.5), DemoWith("s1-01", 100, 109));
            PlanSegment clip = plan.Segments.First(s => s.Kind == "clip");
            Near(clip.End - clip.Start, 4.0, "segment length");
            Near(clip.Play, 4.0, "play (cut, not sped up)");
            Near(clip.Hold, 0, "hold");
        }

        private static void Plan_ClipAnchorMissing_Fails()
        {
            HiringStoryboard sb = Mini("s1-01.start", "s9-99.end", "card:title", "clip:demo");
            ExpectUsage(() => HiringPlan.Build(sb, Secs(sb, 2.0), DemoWith("s1-01", 100, 102)), "s9-99.end");
        }

        private static void Plan_ClipNegativeLength_Fails()
        {
            HiringStoryboard sb = Mini("s1-01.start", "s1-01.start", "card:title", "clip:demo");
            ExpectUsage(() => HiringPlan.Build(sb, Secs(sb, 2.0), DemoWith("s1-01", 100, 102)), "not after");
            HiringStoryboard back = Mini("s1-01.end", "s1-01.start", "card:title", "clip:demo");
            ExpectUsage(() => HiringPlan.Build(back, Secs(back, 2.0), DemoWith("s1-01", 100, 102)), "not after");
        }

        private static void Plan_ClipAnchorOffset_ShiftsSource()
        {
            // s1-01 runs 100..109; the clip starts 1.5 s in and ends 2 s early: 101.5..107, 5.5 s of footage
            HiringStoryboard sb = Mini("s1-01.start+1.5", "s1-01.end-2", "card:title", "clip:demo", "card:title");
            HiringPlan plan = HiringPlan.Build(sb, Secs(sb, 2.0, "h1-01", 10.0), DemoWith("s1-01", 100, 109));
            PlanSegment clip = plan.Segments.First(s => s.Kind == "clip");
            Near(clip.SrcStart, 101.5, "srcStart");
            Near(clip.Play, 5.5, "play (the shifted source length)");
            Near(clip.Hold, 5.0, "hold (10.5 s segment - 5.5 s)");
            // a shift that crosses the other end still fails as a non-positive length
            HiringStoryboard cross = Mini("s1-01.start+5", "s1-01.end-5", "card:title", "clip:demo");
            ExpectUsage(() => HiringPlan.Build(cross, Secs(cross, 2.0), DemoWith("s1-01", 100, 109)), "not after");
            // the base anchor must still exist
            HiringStoryboard missing = Mini("s7-07.start+1", "s1-01.end", "card:title", "clip:demo");
            ExpectUsage(() => HiringPlan.Build(missing, Secs(missing, 2.0), DemoWith("s1-01", 100, 109)), "s7-07.start+1");
        }

        private static void Plan_ClipAnchorOffsetBeforeFootage_Fails()
        {
            HiringStoryboard sb = Mini("s1-01.start-200", "s1-01.end", "card:title", "clip:demo");
            ExpectUsage(() => HiringPlan.Build(sb, Secs(sb, 2.0), DemoWith("s1-01", 100, 109)), "before the start");
        }

        private static void Plan_SceneStarts()
        {
            HiringStoryboard sb = Mini("s1-01.start", "s1-01.end", "card:title", "card:work", "card:title");
            HiringPlan plan = HiringPlan.Build(sb, Secs(sb, 2.0), DemoWith("s1-01", 1, 2));
            Check(plan.Scenes.Count == 3, "plan has " + plan.Scenes.Count + " scenes");
            Near(plan.Scenes[0].Start, 0, "scene 0 start");
            Near(plan.Scenes[1].Start, plan.Lines[1].Start, "scene 1 start (its first line)");
            Near(plan.Scenes[0].End, plan.Scenes[1].Start, "scene 0 end (next scene start)");
            Near(plan.Scenes[2].Start, plan.Lines[2].Start, "scene 2 start");
            Near(plan.Scenes[2].End, plan.Total, "last scene end (Total)");
            Near(plan.Scenes[1].Target, 10, "scene 1 target");
        }

        private static void Timeline_RoundTrips()
        {
            HiringStoryboard sb = HiringStoryboard.Parse(ValidText());
            var wavs = new Dictionary<string, string>();
            foreach (HiringLine l in sb.Lines) wavs[l.Id] = "narration\\" + l.Id + ".wav";
            var pngs = new Dictionary<string, IList<string>> { { "layers", new List<string> { "diagrams\\layers-1.png", "diagrams\\layers-2.png" } } };
            HiringPlan plan = HiringPlan.Build(sb, Secs(sb, 2.5), DemoWith("s1-01", 10, 11, "s2-03", 12, 14), wavs, pngs);
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hiring-selftest-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string tl = System.IO.Path.Combine(dir, "timeline.json");
                string sg = System.IO.Path.Combine(dir, "segments.json");
                plan.WriteTimeline(tl, "Microsoft David Desktop", -1);
                plan.WriteSegments(sg);
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var root = (Dictionary<string, object>)ser.DeserializeObject(System.IO.File.ReadAllText(tl));
                Check((bool)root["aborted"] == false && (bool)root["recorded"] == false, "aborted/recorded flags wrong");
                Check((string)root["voice"] == "Microsoft David Desktop" && Convert.ToInt32(root["rate"]) == -1, "voice or rate wrong");
                var scenes = (object[])root["scenes"];
                var lines = (object[])root["lines"];
                Check(scenes.Length == plan.Scenes.Count && scenes.Length == 10, "scene count " + scenes.Length);
                Check(lines.Length == plan.Lines.Count && lines.Length == 11, "line count " + lines.Length);
                for (int i = 0; i < lines.Length; i++)
                {
                    var l = (Dictionary<string, object>)lines[i];
                    Check((string)l["id"] == plan.Lines[i].Id, "line " + i + " id");
                    Near(Convert.ToDouble(l["start"]), plan.Lines[i].Start, "line " + i + " start");
                    Near(Convert.ToDouble(l["audioEnd"]), plan.Lines[i].AudioEnd, "line " + i + " audioEnd");
                    Near(Convert.ToDouble(l["end"]), plan.Lines[i].End, "line " + i + " end");
                    Near(Convert.ToDouble(l["duration"]), 2.5, "line " + i + " duration");
                    Check((string)l["wav"] == wavs[plan.Lines[i].Id], "line " + i + " wav");
                    Check((string)l["text"] == plan.Lines[i].Text, "line " + i + " text");
                }

                for (int i = 0; i < scenes.Length; i++)
                {
                    var s = (Dictionary<string, object>)scenes[i];
                    Near(Convert.ToDouble(s["start"]), plan.Scenes[i].Start, "scene " + i + " start");
                    Near(Convert.ToDouble(s["end"]), plan.Scenes[i].End, "scene " + i + " end");
                    Check((bool)s["done"], "scene " + i + " done");
                }

                var segs = (object[])ser.DeserializeObject(System.IO.File.ReadAllText(sg));
                Check(segs.Length == plan.Segments.Count && segs.Length == 6, "segment count " + segs.Length);
                for (int i = 0; i < segs.Length; i++)
                {
                    var s = (Dictionary<string, object>)segs[i];
                    Check((string)s["kind"] == plan.Segments[i].Kind && (string)s["name"] == plan.Segments[i].Name, "segment " + i + " kind/name");
                    Near(Convert.ToDouble(s["start"]), plan.Segments[i].Start, "segment " + i + " start");
                    Near(Convert.ToDouble(s["end"]), plan.Segments[i].End, "segment " + i + " end");
                }

                var d1 = (Dictionary<string, object>)segs[2];
                Check((string)d1["png"] == "diagrams\\layers-1.png" && Convert.ToInt32(d1["step"]) == 1, "diagram segment png/step");
                var clip = (Dictionary<string, object>)segs[4];
                Near(Convert.ToDouble(clip["srcStart"]), 10, "clip srcStart");
                Near(Convert.ToDouble(clip["play"]) + Convert.ToDouble(clip["hold"]), Convert.ToDouble(clip["end"]) - Convert.ToDouble(clip["start"]), "clip play + hold == segment length");
            }
            finally
            {
                System.IO.Directory.Delete(dir, true);
            }
        }
    }
}