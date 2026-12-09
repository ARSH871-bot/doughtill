using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DemoDriver
{
    /// <summary>One narration line of the hiring video: the voice and caption text plus what is on screen while it plays.</summary>
    internal sealed class HiringLine
    {
        public string Id;
        public int Scene;
        public string Visual;      // card:<card>, diagram:<name>#<step> or clip:<clip>
        public string Text;
        public string VisualKind;  // card, diagram or clip
        public string VisualName;  // the card, diagram or clip name
        public int DiagramStep;    // diagram visuals only (1-based); 0 otherwise
    }

    /// <summary>A stretch of the demo footage, between two anchors of the demo run's timeline.json.</summary>
    internal sealed class ClipSpec
    {
        public string Name;
        public string From;  // "<demo line id>.start" or ".end", optionally "+1.4" / "-0.3" seconds
        public string To;
    }

    /// <summary>One element of a diagram; it appears from <see cref="Step"/> onward. Cells are 1-based on a 6 x 4 grid.</summary>
    internal sealed class DiagramElement
    {
        public int Step;
        public string Kind;    // heading, box, chip or arrow
        public string Id;      // arrows: the box the arrow leaves
        public int Col;
        public int Row;
        public int Span;       // columns wide; 1 when the cell has no span
        public string Text;
        public string Target;  // arrows only: the box the arrow points at
    }

    /// <summary>A number on screen (measured at compose time) or a statement that was checked against code or docs (claim).</summary>
    internal sealed class FactRow
    {
        public string Key;
        public string Kind;    // measured or claim
        public string Source;
    }

    /// <summary>
    /// The single source of the "How I built it" video: look, scenes, cards, narration with its visual, clips of the
    /// demo footage, diagrams and facts. Parsed from pipe tables like <see cref="Storyboard"/>; all problems are
    /// collected and thrown as one <see cref="UsageException"/>.
    /// </summary>
    internal sealed class HiringStoryboard
    {
        public const int MaxTextLength = 100;
        public const int GridColumns = 6;
        public const int GridRows = 4;
        public const int FirstScene = 0;
        public const int LastScene = 9;

        private static readonly Regex Placeholder = new Regex(@"\{([A-Za-z0-9_]+)\}", RegexOptions.Compiled);
        private static readonly Regex Hex = new Regex("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
        // <demo line id>.start or .end, optionally shifted by seconds: s8-01.start+1.4, s8-04.start-0.3
        private static readonly Regex Anchor = new Regex(@"^[A-Za-z0-9_\-]+\.(start|end)([+-]\d+(\.\d{1,3})?)?$", RegexOptions.Compiled);
        private static readonly Regex CellFormat = new Regex(@"^(\d+)\s*,\s*(\d+)(?:\s*,\s*(\d+))?$", RegexOptions.Compiled);

        public Dictionary<string, string> Look = new Dictionary<string, string>();
        public List<SceneInfo> Scenes = new List<SceneInfo>();   // Seconds holds the target length of the scene
        public List<CardLine> Cards = new List<CardLine>();
        public List<HiringLine> Lines = new List<HiringLine>();
        public Dictionary<string, ClipSpec> Clips = new Dictionary<string, ClipSpec>();
        public Dictionary<string, List<DiagramElement>> Diagrams = new Dictionary<string, List<DiagramElement>>();
        public List<FactRow> Facts = new List<FactRow>();

        // ---------------------------------------------------------------- loading and parsing

        public static HiringStoryboard Load(string path)
        {
            if (!File.Exists(path)) throw new UsageException("Hiring storyboard not found: " + path);
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        public static HiringStoryboard Parse(string text)
        {
            var errors = new List<string>();
            string[] lines = text.Replace("\r\n", "\n").Split('\n');

            // ASCII only (same rule as the demo storyboard).
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (char c in lines[i])
                {
                    if (c > 126 || (c < 32 && c != '\t'))
                    {
                        errors.Add("line " + (i + 1) + ": non-ASCII character U+" + ((int)c).ToString("X4"));
                        break;
                    }
                }
            }

            List<MdTable> tables = Storyboard.ReadTables(lines, errors);
            var sb = new HiringStoryboard();

            foreach (string[] r in Rows(tables, "Look", errors, "Key", "Value"))
            {
                if (sb.Look.ContainsKey(r[0])) errors.Add("Look: duplicate key '" + r[0] + "'");
                sb.Look[r[0]] = r[1];
            }

            foreach (string[] r in Rows(tables, "Scenes", errors, "Scene", "Title", "Target"))
                sb.Scenes.Add(new SceneInfo { Scene = ToInt(r[0], errors, "Scenes"), Title = r[1], Seconds = ToDouble(r[2], errors, "Scenes") });

            foreach (string[] r in Rows(tables, "Cards", errors, "Card", "Line", "Text"))
                sb.Cards.Add(new CardLine { Card = r[0], Line = ToInt(r[1], errors, "Cards"), Text = r[2] });

            foreach (string[] r in Rows(tables, "Narration", errors, "ID", "Scene", "Visual", "Text"))
            {
                var line = new HiringLine { Id = r[0], Scene = ToInt(r[1], errors, "Narration"), Visual = r[2], Text = r[3] };
                ReadVisual(line, errors);
                sb.Lines.Add(line);
            }

            foreach (string[] r in Rows(tables, "Clips", errors, "Clip", "From", "To"))
            {
                if (sb.Clips.ContainsKey(r[0])) errors.Add("Clips: duplicate clip '" + r[0] + "'");
                sb.Clips[r[0]] = new ClipSpec { Name = r[0], From = r[1], To = r[2] };
            }

            foreach (string[] r in Rows(tables, "Diagrams", errors, "Diagram", "Step", "Kind", "Id", "Cell", "Text", "Target"))
            {
                DiagramElement el = ReadElement(r, errors);
                List<DiagramElement> list;
                if (!sb.Diagrams.TryGetValue(r[0], out list)) sb.Diagrams[r[0]] = list = new List<DiagramElement>();
                list.Add(el);
            }

            foreach (string[] r in Rows(tables, "Facts", errors, "Key", "Kind", "Source"))
                sb.Facts.Add(new FactRow { Key = r[0], Kind = r[1], Source = r[2] });

            sb.Validate(errors);
            if (errors.Count > 0) throw Invalid("Hiring storyboard is invalid:", errors);
            return sb;
        }

        /// <summary>Rows of the section's table; a missing, empty or wrongly headed table is an error (never a silent skip).</summary>
        private static List<string[]> Rows(List<MdTable> tables, string section, List<string> errors, params string[] headers)
        {
            var rows = new List<string[]>();
            List<MdTable> inSection = tables.Where(t => t.Section == section).ToList();
            List<MdTable> matching = inSection.Where(t => t.HeaderIs(headers)).ToList();
            if (inSection.Count == 0) errors.Add(section + ": table is missing");
            else if (matching.Count == 0) errors.Add(section + ": header must be | " + string.Join(" | ", headers) + " |");
            foreach (MdTable t in matching) rows.AddRange(t.Rows);
            if (matching.Count > 0 && rows.Count == 0) errors.Add(section + ": table is empty");
            return rows;
        }

        private static void ReadVisual(HiringLine line, List<string> errors)
        {
            Match m = Regex.Match(line.Visual ?? string.Empty, @"^(card|diagram|clip):(.+)$");
            if (!m.Success)
            {
                errors.Add("Narration " + line.Id + ": visual '" + line.Visual + "' must be card:<card>, diagram:<name>#<step> or clip:<clip>");
                return;
            }

            line.VisualKind = m.Groups[1].Value;
            string name = m.Groups[2].Value.Trim();
            if (line.VisualKind != "diagram")
            {
                line.VisualName = name;
                return;
            }

            Match d = Regex.Match(name, @"^([^#]+)#(\d+)$");
            int step;
            if (!d.Success || !int.TryParse(d.Groups[2].Value, out step) || step < 1)
            {
                errors.Add("Narration " + line.Id + ": visual '" + line.Visual + "' must be diagram:<name>#<step> with a step from 1");
                return;
            }

            line.VisualName = d.Groups[1].Value.Trim();
            line.DiagramStep = step;
        }

        private static DiagramElement ReadElement(string[] r, List<string> errors)
        {
            string where = "Diagrams " + r[0] + " " + (string.IsNullOrEmpty(r[3]) ? "(no id)" : r[3]);
            var el = new DiagramElement { Step = ToInt(r[1], errors, "Diagrams"), Kind = r[2], Id = r[3], Text = r[5], Target = r[6], Span = 1 };
            if (el.Step < 1) errors.Add(where + ": step must be 1 or more");
            if (!new[] { "heading", "box", "chip", "arrow" }.Contains(el.Kind))
            {
                errors.Add(where + ": kind '" + el.Kind + "' must be heading, box, chip or arrow");
                return el;
            }

            if (el.Kind == "arrow")
            {
                if (!string.IsNullOrEmpty(r[4])) errors.Add(where + ": an arrow has no cell (it goes from Id to Target)");
                return el;
            }

            Match m = CellFormat.Match(r[4]);
            if (!m.Success)
            {
                errors.Add(where + ": cell '" + r[4] + "' must be col,row or col,row,span");
                return el;
            }

            el.Col = int.Parse(m.Groups[1].Value);
            el.Row = int.Parse(m.Groups[2].Value);
            if (m.Groups[3].Success) el.Span = int.Parse(m.Groups[3].Value);
            if (!DiagramRenderer.CellInGrid(el.Col, el.Row, el.Span))
                errors.Add(where + ": cell " + r[4] + " is outside the " + GridColumns + " x " + GridRows + " grid (columns and rows start at 1)");
            return el;
        }

        // ---------------------------------------------------------------- validation

        private void Validate(List<string> errors)
        {
            foreach (string key in new[] { "brand", "band", "font" })
                if (!Look.ContainsKey(key)) errors.Add("Look: key '" + key + "' is missing");
            foreach (string key in new[] { "brand", "band" })
                if (Look.ContainsKey(key) && !Hex.IsMatch(Look[key])) errors.Add("Look: " + key + " must be #RRGGBB");

            ValidateScenes(errors);
            ValidateCards(errors);
            ValidateLines(errors);
            ValidateClips(errors);
            ValidateDiagrams(errors);
            ValidateFacts(errors);
        }

        private void ValidateScenes(List<string> errors)
        {
            foreach (var dup in Scenes.GroupBy(s => s.Scene).Where(g => g.Count() > 1))
                errors.Add("Scenes: duplicate scene " + dup.Key);
            if (Scenes.Count > 0)
                for (int sc = FirstScene; sc <= LastScene; sc++)
                    if (Scenes.All(x => x.Scene != sc)) errors.Add("Scenes: scene " + sc + " is missing");
            foreach (SceneInfo s in Scenes)
            {
                if (s.Scene < FirstScene || s.Scene > LastScene) errors.Add("Scenes: scene " + s.Scene + " is outside " + FirstScene + "-" + LastScene);
                if (s.Seconds <= 0) errors.Add("Scenes: scene " + s.Scene + " has no positive Target value");
            }
        }

        private void ValidateCards(List<string> errors)
        {
            foreach (CardLine c in Cards)
            {
                if (string.IsNullOrWhiteSpace(c.Card)) errors.Add("Cards: a row has no card name");
                if (string.IsNullOrWhiteSpace(c.Text)) errors.Add("Cards " + c.Card + " line " + c.Line + ": empty text");
            }
        }

        private void ValidateLines(List<string> errors)
        {
            foreach (var dup in Lines.GroupBy(n => n.Id).Where(g => g.Count() > 1))
                errors.Add("Narration: duplicate ID '" + dup.Key + "'");

            foreach (HiringLine n in Lines)
            {
                Match id = Regex.Match(n.Id, @"^h(\d+)-\d+$");
                if (!id.Success) errors.Add("Narration: ID '" + n.Id + "' is not of the form h<scene>-<nn>");
                else if (id.Groups[1].Value != n.Scene.ToString()) errors.Add("Narration " + n.Id + ": ID says scene " + id.Groups[1].Value + " but the Scene column says " + n.Scene);
                if (n.Scene < FirstScene || n.Scene > LastScene) errors.Add("Narration " + n.Id + ": scene " + n.Scene + " is outside " + FirstScene + "-" + LastScene);
                if (n.Text.Length > MaxTextLength) errors.Add("Narration " + n.Id + ": text is " + n.Text.Length + " characters (limit " + MaxTextLength + ")");
                if (string.IsNullOrWhiteSpace(n.Text)) errors.Add("Narration " + n.Id + ": empty text");
                ValidateVisualTarget(n, errors);
            }

            for (int sc = FirstScene; sc <= LastScene; sc++)
                if (Scenes.Any(s => s.Scene == sc) && Lines.All(l => l.Scene != sc)) errors.Add("Narration: scene " + sc + " has no line");
        }

        private void ValidateVisualTarget(HiringLine n, List<string> errors)
        {
            if (n.VisualKind == "card" && Cards.All(c => c.Card != n.VisualName))
                errors.Add("Narration " + n.Id + ": card '" + n.VisualName + "' is not in the Cards table");
            else if (n.VisualKind == "clip" && !Clips.ContainsKey(n.VisualName))
                errors.Add("Narration " + n.Id + ": clip '" + n.VisualName + "' is not in the Clips table");
            else if (n.VisualKind == "diagram")
            {
                List<DiagramElement> els;
                if (!Diagrams.TryGetValue(n.VisualName, out els)) errors.Add("Narration " + n.Id + ": diagram '" + n.VisualName + "' is not in the Diagrams table");
                else if (els.All(e => e.Step != n.DiagramStep)) errors.Add("Narration " + n.Id + ": diagram '" + n.VisualName + "' has no step " + n.DiagramStep);
            }
        }

        private void ValidateClips(List<string> errors)
        {
            foreach (ClipSpec c in Clips.Values)
            {
                if (!Anchor.IsMatch(c.From)) errors.Add("Clips " + c.Name + ": From '" + c.From + "' must be <demo line id>.start or .end, optionally +/- seconds (s8-01.start+1.4)");
                if (!Anchor.IsMatch(c.To)) errors.Add("Clips " + c.Name + ": To '" + c.To + "' must be <demo line id>.start or .end, optionally +/- seconds (s8-01.start+1.4)");
            }
        }

        private void ValidateDiagrams(List<string> errors)
        {
            foreach (KeyValuePair<string, List<DiagramElement>> d in Diagrams)
            {
                List<DiagramElement> shapes = d.Value.Where(e => e.Kind != "arrow").ToList();
                foreach (var dup in shapes.GroupBy(e => e.Id).Where(g => g.Count() > 1))
                    errors.Add("Diagrams " + d.Key + ": duplicate id '" + dup.Key + "'");
                foreach (DiagramElement e in shapes)
                {
                    if (string.IsNullOrWhiteSpace(e.Id)) errors.Add("Diagrams " + d.Key + ": a " + e.Kind + " has no id");
                    if (string.IsNullOrWhiteSpace(e.Text)) errors.Add("Diagrams " + d.Key + " " + e.Id + ": empty text");
                }

                foreach (DiagramElement a in d.Value.Where(e => e.Kind == "arrow"))
                {
                    if (shapes.All(e => e.Id != a.Id)) errors.Add("Diagrams " + d.Key + ": arrow starts at unknown id '" + a.Id + "'");
                    if (shapes.All(e => e.Id != a.Target)) errors.Add("Diagrams " + d.Key + ": arrow from '" + a.Id + "' points at unknown id '" + a.Target + "'");
                }

                int max = d.Value.Max(e => e.Step);
                for (int step = 1; step <= max; step++)
                    if (d.Value.All(e => e.Step != step)) errors.Add("Diagrams " + d.Key + ": step " + step + " has no element (steps must run 1.." + max + " without gaps)");
            }
        }

        private void ValidateFacts(List<string> errors)
        {
            foreach (var dup in Facts.GroupBy(f => f.Key).Where(g => g.Count() > 1))
                errors.Add("Facts: duplicate key '" + dup.Key + "'");
            foreach (FactRow f in Facts)
            {
                if (!Regex.IsMatch(f.Key, "^[A-Za-z0-9_]+$")) errors.Add("Facts: key '" + f.Key + "' may only use letters, digits and _");
                if (f.Kind != "measured" && f.Kind != "claim") errors.Add("Facts " + f.Key + ": kind '" + f.Kind + "' must be measured or claim");
                if (f.Kind == "claim" && string.IsNullOrWhiteSpace(f.Source)) errors.Add("Facts " + f.Key + ": a claim must name its source");
            }
        }

        // ---------------------------------------------------------------- placeholders

        /// <summary>
        /// A copy with every <c>{key}</c> in narration, cards and diagram text replaced by the measured value. Fails (one
        /// <see cref="UsageException"/>) for a placeholder without a value, a supplied key that the Facts table does not
        /// declare as measured, an empty value, or narration that grows past the text limit once filled.
        /// </summary>
        public HiringStoryboard Fill(IDictionary<string, string> facts)
        {
            var errors = new List<string>();
            foreach (KeyValuePair<string, string> kv in facts)
            {
                FactRow row = Facts.FirstOrDefault(f => f.Key == kv.Key);
                if (row == null) errors.Add("fact '" + kv.Key + "' is not declared in the Facts table");
                else if (row.Kind != "measured") errors.Add("fact '" + kv.Key + "' is a claim, not a measured fact, so it cannot be filled in");
                if (string.IsNullOrWhiteSpace(kv.Value)) errors.Add("fact '" + kv.Key + "' has no value (it could not be measured)");
                else if (kv.Value.Any(c => c > 126 || c < 32)) errors.Add("fact '" + kv.Key + "' has a non-ASCII value");
            }

            Func<string, string, string> fill = (where, text) => Placeholder.Replace(text, m =>
            {
                string v;
                if (facts.TryGetValue(m.Groups[1].Value, out v) && !string.IsNullOrWhiteSpace(v)) return v;
                errors.Add(where + ": placeholder {" + m.Groups[1].Value + "} has no measured value");
                return m.Value;
            });

            var copy = new HiringStoryboard
            {
                Look = new Dictionary<string, string>(Look),
                Scenes = Scenes.ToList(),
                Clips = new Dictionary<string, ClipSpec>(Clips),
                Facts = Facts.ToList(),
            };

            foreach (CardLine c in Cards)
                copy.Cards.Add(new CardLine { Card = c.Card, Line = c.Line, Text = fill("Cards " + c.Card + " line " + c.Line, c.Text) });

            foreach (HiringLine l in Lines)
            {
                string text = fill("Narration " + l.Id, l.Text);
                if (text.Length > MaxTextLength) errors.Add("Narration " + l.Id + ": text is " + text.Length + " characters once filled in (limit " + MaxTextLength + ")");
                copy.Lines.Add(new HiringLine
                {
                    Id = l.Id, Scene = l.Scene, Visual = l.Visual, Text = text,
                    VisualKind = l.VisualKind, VisualName = l.VisualName, DiagramStep = l.DiagramStep,
                });
            }

            foreach (KeyValuePair<string, List<DiagramElement>> d in Diagrams)
            {
                var els = new List<DiagramElement>();
                foreach (DiagramElement e in d.Value)
                    els.Add(new DiagramElement
                    {
                        Step = e.Step, Kind = e.Kind, Id = e.Id, Col = e.Col, Row = e.Row, Span = e.Span, Target = e.Target,
                        Text = fill("Diagrams " + d.Key + " " + e.Id, e.Text),
                    });
                copy.Diagrams[d.Key] = els;
            }

            if (errors.Count > 0) throw Invalid("Hiring storyboard cannot be filled in:", errors);
            return copy;
        }

        /// <summary>The narration in the shape the demo's voice and caption code already reads.</summary>
        public IEnumerable<NarrationLine> NarrationLines()
        {
            return Lines.Select(l => new NarrationLine { Id = l.Id, Scene = l.Scene, Text = l.Text });
        }

        // ---------------------------------------------------------------- helpers

        private static UsageException Invalid(string heading, List<string> errors)
        {
            return new UsageException(heading + "\r\n  - " + string.Join("\r\n  - ", errors.Take(30)) +
                                      (errors.Count > 30 ? "\r\n  ... and " + (errors.Count - 30) + " more" : string.Empty));
        }

        private static int ToInt(string s, List<string> errors, string section)
        {
            int v;
            if (!int.TryParse(s, out v)) { errors.Add(section + ": '" + s + "' is not a number"); return 0; }
            return v;
        }

        private static double ToDouble(string s, List<string> errors, string section)
        {
            double v;
            if (!double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                errors.Add(section + ": '" + s + "' is not a number");
                return 0;
            }
            return v;
        }
    }
}
