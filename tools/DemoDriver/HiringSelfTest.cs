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

            // ---- HiringStoryboard: Fill
            add("Fill_ReplacesPlaceholders", Fill_ReplacesPlaceholders);
            add("Fill_UnknownPlaceholder_Fails", Fill_UnknownPlaceholder_Fails);
            add("Fill_FactNotInFactsTable_Fails", Fill_FactNotInFactsTable_Fails);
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
    }
}
