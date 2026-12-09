using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace DemoDriver
{
    /// <summary>
    /// The demo run's <c>timeline.json</c> reduced to the anchors the hiring storyboard's Clips table points at:
    /// <c>&lt;line id&gt;.start</c> and <c>&lt;line id&gt;.end</c> are the <c>start</c> and <c>end</c> fields of that line.
    /// Read-only: nothing is ever written next to it.
    /// </summary>
    internal sealed class DemoTimeline
    {
        private readonly Dictionary<string, double> _anchors = new Dictionary<string, double>(StringComparer.Ordinal);

        public static DemoTimeline Load(string path)
        {
            if (!File.Exists(path)) throw new UsageException("Demo timeline not found: " + path);
            try
            {
                return Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (UsageException ex)
            {
                throw new UsageException(ex.Message + " (" + path + ")");
            }
        }

        public static DemoTimeline Parse(string json)
        {
            object root;
            try
            {
                root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
            }
            catch (Exception ex)
            {
                throw new UsageException("Demo timeline is not valid JSON: " + ex.Message);
            }

            var dict = root as Dictionary<string, object>;
            object[] lines = dict != null && dict.ContainsKey("lines") ? dict["lines"] as object[] : null;
            if (lines == null) throw new UsageException("Demo timeline has no 'lines' array.");
            if (dict.ContainsKey("aborted") && dict["aborted"] is bool && (bool)dict["aborted"])
                throw new UsageException("Demo timeline is from an aborted run; its anchors cannot be trusted.");

            var t = new DemoTimeline();
            foreach (object o in lines)
            {
                var l = o as Dictionary<string, object>;
                if (l == null || !l.ContainsKey("id") || !l.ContainsKey("start") || !l.ContainsKey("end"))
                    throw new UsageException("Demo timeline has a line without id, start and end.");
                string id = Convert.ToString(l["id"], CultureInfo.InvariantCulture);
                t._anchors[id + ".start"] = Convert.ToDouble(l["start"], CultureInfo.InvariantCulture);
                t._anchors[id + ".end"] = Convert.ToDouble(l["end"], CultureInfo.InvariantCulture);
            }

            return t;
        }

        private static readonly Regex AnchorParts = new Regex(@"^(.+\.(?:start|end))(?:([+-])(\d+(?:\.\d+)?))?$", RegexOptions.Compiled);

        /// <summary>
        /// Seconds into the demo footage of <c>s3-02.start</c> / <c>s3-02.end</c>, optionally shifted by seconds
        /// (<c>s8-01.start+1.4</c>, <c>s8-04.start-0.3</c>) to cut on a clean moment between two narration lines.
        /// </summary>
        public double Anchor(string anchor)
        {
            Match m = anchor == null ? Match.Empty : AnchorParts.Match(anchor);
            double v;
            if (!m.Success || !_anchors.TryGetValue(m.Groups[1].Value, out v))
                throw new UsageException("Demo timeline has no anchor '" + anchor + "'.");
            if (m.Groups[3].Success)
            {
                double shift = double.Parse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                v += m.Groups[2].Value == "-" ? -shift : shift;
            }

            if (v < 0) throw new UsageException("Anchor '" + anchor + "' is before the start of the demo footage.");
            return v;
        }
    }

    internal sealed class PlanLine
    {
        public string Id;
        public int Scene;
        public string Text;
        public string Wav;
        public double Start;
        public double AudioEnd;
        public double End;       // == AudioEnd
        public double Duration;  // audio seconds
    }

    internal sealed class PlanScene
    {
        public int Scene;
        public string Title;
        public double Target;
        public double Start;
        public double End;
    }

    /// <summary>One continuous picture of the video. Clip segments carry SrcStart/Play/Hold; diagram segments carry Png.</summary>
    internal sealed class PlanSegment
    {
        public string Kind;      // card, diagram or clip
        public string Name;
        public int Step;         // diagram step (1-based); 0 otherwise
        public string Png;       // diagram only
        public double Start;
        public double End;
        public double SrcStart;  // clip only: seconds into the demo footage
        public double Play;      // clip only: seconds played at real speed
        public double Hold;      // clip only: seconds the last frame is held after Play
    }

    /// <summary>
    /// The computed timeline of the hiring video: line times from the narration lengths, scenes from their first line,
    /// segments from the lines' visuals. Nothing here depends on a recording, so it needs no app, stage or input.
    /// </summary>
    internal sealed class HiringPlan
    {
        public const double LeadIn = 0.6;   // the first line starts here
        public const double LineGap = 0.5;  // between one line's audioEnd and the next line's start
        public const double TailOut = 1.5;  // after the last audioEnd

        public double Total;
        public List<PlanLine> Lines = new List<PlanLine>();
        public List<PlanScene> Scenes = new List<PlanScene>();
        public List<PlanSegment> Segments = new List<PlanSegment>();

        /// <param name="sb">The filled storyboard.</param>
        /// <param name="lineSeconds">Narration seconds per line ID.</param>
        /// <param name="demo">The demo run's anchors, for the clips.</param>
        /// <param name="wavPaths">Optional WAV path per line ID (written to timeline.json).</param>
        /// <param name="diagramPngs">Optional rendered PNGs per diagram name, in step order (written to segments.json).</param>
        public static HiringPlan Build(HiringStoryboard sb, IDictionary<string, double> lineSeconds, DemoTimeline demo,
            IDictionary<string, string> wavPaths = null, IDictionary<string, IList<string>> diagramPngs = null)
        {
            var errors = new List<string>();
            var plan = new HiringPlan();

            // ---- lines
            double t = LeadIn;
            int previousScene = int.MinValue;
            foreach (HiringLine l in sb.Lines)
            {
                double seconds;
                if (!lineSeconds.TryGetValue(l.Id, out seconds) || seconds <= 0)
                {
                    errors.Add("line '" + l.Id + "' has no narration length");
                    continue;
                }

                if (l.Scene < previousScene) errors.Add("line '" + l.Id + "' is in scene " + l.Scene + " after scene " + previousScene + " (narration must be in scene order)");
                previousScene = l.Scene;
                string wav = null;
                if (wavPaths != null) wavPaths.TryGetValue(l.Id, out wav);
                plan.Lines.Add(new PlanLine { Id = l.Id, Scene = l.Scene, Text = l.Text, Wav = wav, Start = t, AudioEnd = t + seconds, End = t + seconds, Duration = seconds });
                t = t + seconds + LineGap;
            }

            if (errors.Count > 0) throw new UsageException("Hiring plan cannot be built:\r\n  - " + string.Join("\r\n  - ", errors));
            if (plan.Lines.Count == 0) throw new UsageException("Hiring plan cannot be built: the storyboard has no narration.");
            plan.Total = plan.Lines[plan.Lines.Count - 1].AudioEnd + TailOut;

            // ---- scenes: scene 0 at 0, the others at their first line; each ends where the next starts
            var order = sb.Scenes.OrderBy(s => s.Scene).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                PlanLine first = plan.Lines.FirstOrDefault(l => l.Scene == order[i].Scene);
                if (first == null)
                {
                    errors.Add("scene " + order[i].Scene + " has no narration line");
                    continue;
                }

                plan.Scenes.Add(new PlanScene { Scene = order[i].Scene, Title = order[i].Title, Target = order[i].Seconds, Start = i == 0 ? 0 : first.Start });
            }

            if (errors.Count > 0) throw new UsageException("Hiring plan cannot be built:\r\n  - " + string.Join("\r\n  - ", errors));
            for (int i = 0; i < plan.Scenes.Count; i++)
                plan.Scenes[i].End = i + 1 < plan.Scenes.Count ? plan.Scenes[i + 1].Start : plan.Total;

            // ---- segments: one per run of lines with the same Visual
            int n = 0;
            while (n < plan.Lines.Count)
            {
                HiringLine first = sb.Lines[n];
                int last = n;
                while (last + 1 < plan.Lines.Count && sb.Lines[last + 1].Visual == first.Visual) last++;
                var seg = new PlanSegment
                {
                    Kind = first.VisualKind,
                    Name = first.VisualName,
                    Step = first.VisualKind == "diagram" ? first.DiagramStep : 0,
                    Start = n == 0 ? 0 : plan.Lines[n].Start,
                    End = last + 1 < plan.Lines.Count ? plan.Lines[last + 1].Start : plan.Total,
                };

                if (seg.Kind == "diagram" && diagramPngs != null)
                {
                    IList<string> pngs;
                    if (!diagramPngs.TryGetValue(seg.Name, out pngs) || seg.Step < 1 || seg.Step > pngs.Count)
                        errors.Add("line '" + first.Id + "' shows diagram '" + seg.Name + "' step " + seg.Step + ", which was not rendered");
                    else seg.Png = pngs[seg.Step - 1];
                }
                else if (seg.Kind == "clip")
                {
                    ClipSpec clip;
                    if (!sb.Clips.TryGetValue(seg.Name, out clip))
                    {
                        errors.Add("line '" + first.Id + "' shows clip '" + seg.Name + "', which is not in the Clips table");
                    }
                    else
                    {
                        double from = demo.Anchor(clip.From);
                        double srcLen = demo.Anchor(clip.To) - from;
                        if (srcLen <= 0)
                        {
                            errors.Add("clip '" + clip.Name + "': '" + clip.To + "' is not after '" + clip.From + "' in the demo timeline");
                        }
                        else
                        {
                            double duration = seg.End - seg.Start;
                            seg.SrcStart = from;
                            seg.Play = Math.Min(duration, srcLen);
                            seg.Hold = duration - seg.Play;
                        }
                    }
                }

                plan.Segments.Add(seg);
                n = last + 1;
            }

            if (errors.Count > 0) throw new UsageException("Hiring plan cannot be built:\r\n  - " + string.Join("\r\n  - ", errors));
            return plan;
        }

        /// <summary>
        /// timeline.json in the demo's shape: {"aborted":false,"recorded":false,"voice":..,"rate":..,"total":..,
        /// "scenes":[{scene,title,target,start,end,done}],"lines":[{id,scene,text,wav,start,audioEnd,end,duration}]}.
        /// </summary>
        public void WriteTimeline(string path, string voice, int rate)
        {
            string Q(string s) { return Timeline.Q(s); }
            string N(double v) { return Timeline.N(v); }
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"aborted\": false,");
            sb.AppendLine("  \"recorded\": false,");
            sb.AppendLine("  \"voice\": " + Q(voice) + ",");
            sb.AppendLine("  \"rate\": " + rate.ToString(CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"total\": " + N(Total) + ",");
            sb.AppendLine("  \"scenes\": [");
            for (int i = 0; i < Scenes.Count; i++)
            {
                PlanScene s = Scenes[i];
                sb.AppendLine("    {\"scene\": " + s.Scene + ", \"title\": " + Q(s.Title) + ", \"target\": " + N(s.Target) + ", \"start\": " + N(s.Start) +
                              ", \"end\": " + N(s.End) + ", \"done\": true}" + (i < Scenes.Count - 1 ? "," : string.Empty));
            }

            sb.AppendLine("  ],");
            sb.AppendLine("  \"lines\": [");
            for (int i = 0; i < Lines.Count; i++)
            {
                PlanLine l = Lines[i];
                sb.AppendLine("    {\"id\": " + Q(l.Id) + ", \"scene\": " + l.Scene + ", \"text\": " + Q(l.Text) + ", \"wav\": " + Q(l.Wav) +
                              ", \"start\": " + N(l.Start) + ", \"audioEnd\": " + N(l.AudioEnd) + ", \"end\": " + N(l.End) + ", \"duration\": " + N(l.Duration) + "}" +
                              (i < Lines.Count - 1 ? "," : string.Empty));
            }

            sb.AppendLine("  ]");
            sb.AppendLine("}");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        /// <summary>
        /// segments.json: [{kind,name,step,png,start,end,srcStart,play,hold}]. png is null except for diagrams;
        /// srcStart, play and hold are null except for clips.
        /// </summary>
        public void WriteSegments(string path)
        {
            string N(double v) { return Timeline.N(v); }
            var sb = new StringBuilder();
            sb.AppendLine("[");
            for (int i = 0; i < Segments.Count; i++)
            {
                PlanSegment s = Segments[i];
                bool clip = s.Kind == "clip";
                sb.AppendLine("  {\"kind\": " + Timeline.Q(s.Kind) + ", \"name\": " + Timeline.Q(s.Name) + ", \"step\": " + s.Step +
                              ", \"png\": " + (s.Png == null ? "null" : Timeline.Q(s.Png)) +
                              ", \"start\": " + N(s.Start) + ", \"end\": " + N(s.End) +
                              ", \"srcStart\": " + (clip ? N(s.SrcStart) : "null") +
                              ", \"play\": " + (clip ? N(s.Play) : "null") +
                              ", \"hold\": " + (clip ? N(s.Hold) : "null") + "}" +
                              (i < Segments.Count - 1 ? "," : string.Empty));
            }

            sb.AppendLine("]");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
    }

    /// <summary>
    /// <c>--mode hiring</c>: fill the storyboard, render the narration WAVs and the diagram PNGs, compute the plan and write
    /// timeline.json + segments.json. Never touches the app, the stage window, the recorder or any input.
    /// </summary>
    internal static class HiringMode
    {
        public static int Run(Options opts, DriverLog log)
        {
            try
            {
                HiringStoryboard raw = HiringStoryboard.Load(opts.StoryboardPath);
                Dictionary<string, string> facts = ReadFacts(opts.FactsPath);
                HiringStoryboard sb = raw.Fill(facts);
                log.Info("hiring storyboard: " + sb.Lines.Count + " lines, " + sb.Scenes.Count + " scenes, " + sb.Diagrams.Count + " diagram(s), " + facts.Count + " fact(s)");
                DemoTimeline demo = DemoTimeline.Load(opts.DemoTimelinePath);

                // narration: WAVs (rendered here) or a word-count estimate
                Pacing pacing = Pacing.Full();
                if (opts.Rate.HasValue) pacing.TtsRate = opts.Rate.Value;
                IVoice voice;
                string voiceName = null;
                if (opts.NoVoice)
                {
                    voice = new EstimateVoice(pacing, wait: false);
                    log.Info("narration: no TTS; durations estimated as words / " + pacing.EstimateWordsPerSecond + " + " + pacing.EstimateExtraSeconds + " s");
                }
                else
                {
                    var speech = new SpeechVoice(sb.NarrationLines().ToList(), string.IsNullOrEmpty(opts.Voice) ? SpeechVoice.DefaultVoice : opts.Voice,
                        pacing.TtsRate, opts.OutDir, false, log);
                    voice = speech;
                    voiceName = speech.VoiceName;
                }

                var seconds = new Dictionary<string, double>();
                var wavs = new Dictionary<string, string>();
                foreach (NarrationLine line in sb.NarrationLines())
                {
                    VoiceClip clip = voice.Clip(line);
                    seconds[line.Id] = clip.Seconds;
                    if (clip.WavPath != null) wavs[line.Id] = clip.WavPath;
                }

                var pngs = new Dictionary<string, IList<string>>();
                foreach (KeyValuePair<string, List<DiagramElement>> d in sb.Diagrams)
                {
                    pngs[d.Key] = DiagramRenderer.Render(d.Key, d.Value, sb.Look, opts.OutDir);
                    log.Info("diagram '" + d.Key + "': " + pngs[d.Key].Count + " step image(s)");
                }

                HiringPlan plan = HiringPlan.Build(sb, seconds, demo, wavs, pngs);
                plan.WriteTimeline(Path.Combine(opts.OutDir, "timeline.json"), voiceName, pacing.TtsRate);
                plan.WriteSegments(Path.Combine(opts.OutDir, "segments.json"));

                foreach (PlanScene s in plan.Scenes)
                {
                    double actual = s.End - s.Start;
                    log.Info("scene " + s.Scene + " '" + s.Title + "': " + actual.ToString("0.0", CultureInfo.InvariantCulture) + " s, target " +
                             s.Target.ToString("0", CultureInfo.InvariantCulture) + " s (" + (actual / s.Target * 100).ToString("0", CultureInfo.InvariantCulture) + "%)");
                }

                log.Info("hiring plan: " + plan.Lines.Count + " lines, " + plan.Segments.Count + " segments, total " +
                         plan.Total.ToString("0.0", CultureInfo.InvariantCulture) + " s; timeline.json and segments.json written");
                return ExitCodes.Ok;
            }
            catch (UsageException ex)
            {
                log.Error(ex.Message);
                return ExitCodes.BadArguments;
            }
            catch (DriverFailure ex)
            {
                log.Error(ex.Message);
                return ExitCodes.Failure;
            }
        }

        /// <summary>The facts file: one JSON object of key to value (strings or numbers).</summary>
        internal static Dictionary<string, string> ReadFacts(string path)
        {
            if (!File.Exists(path)) throw new UsageException("Facts file not found: " + path);
            object root;
            try
            {
                root = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                throw new UsageException("Facts file is not valid JSON: " + ex.Message);
            }

            var dict = root as Dictionary<string, object>;
            if (dict == null) throw new UsageException("Facts file must hold one JSON object of key/value pairs.");
            var facts = new Dictionary<string, string>();
            foreach (KeyValuePair<string, object> kv in dict)
                facts[kv.Key] = kv.Value == null ? null : Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
            return facts;
        }
    }
}
