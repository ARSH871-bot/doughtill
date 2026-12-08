using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DemoDriver
{
    /// <summary>A rendered (or estimated) narration clip: how long it lasts and, for TTS, where its WAV file is.</summary>
    internal sealed class VoiceClip
    {
        public double Seconds;
        public string WavPath; // null when nothing was rendered (no-voice / dry run)
    }

    /// <summary>Plays one narration line. The task completes when the audio has finished.</summary>
    internal interface IVoice
    {
        /// <summary>Duration (and WAV path) of a line; rendering happens once, before the recorded pass.</summary>
        VoiceClip Clip(NarrationLine line);

        Task SpeakAsync(NarrationLine line, CancellationToken cancel);
    }

    /// <summary>
    /// No TTS: a line lasts words / EstimateWordsPerSecond + EstimateExtraSeconds. In a dry run nothing waits
    /// (the estimate is still recorded in the timeline); with --no-voice at full pace the estimate is waited out.
    /// </summary>
    internal sealed class EstimateVoice : IVoice
    {
        private readonly Pacing _pacing;
        private readonly bool _wait;

        public EstimateVoice(Pacing pacing, bool wait)
        {
            _pacing = pacing;
            _wait = wait;
        }

        public VoiceClip Clip(NarrationLine line)
        {
            int words = line.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
            return new VoiceClip { Seconds = words / _pacing.EstimateWordsPerSecond + _pacing.EstimateExtraSeconds };
        }

        public Task SpeakAsync(NarrationLine line, CancellationToken cancel)
        {
            if (!_wait) return Task.FromResult(0);
            return Task.Delay(TimeSpan.FromSeconds(Clip(line).Seconds), cancel);
        }
    }

    /// <summary>
    /// System.Speech narration: every line is rendered once to <c>&lt;out&gt;/narration/&lt;id&gt;.wav</c>; the duration comes from the
    /// WAV header. During the pass the line "plays" for exactly that long; the sound goes to the speakers only with --play-audio
    /// (the video's narration is mixed in afterwards from the WAVs and the timeline).
    /// </summary>
    internal sealed class SpeechVoice : IVoice
    {
        private readonly Dictionary<string, VoiceClip> _clips = new Dictionary<string, VoiceClip>();
        private readonly bool _playAudio;
        private readonly DriverLog _log;

        /// <summary>Preferred voice when --voice is not given; falls back to the system default when it is not installed.</summary>
        public const string DefaultVoice = "Microsoft Zira Desktop";

        public string VoiceName { get; private set; }

        public SpeechVoice(IEnumerable<NarrationLine> lines, string voiceName, int rate, string outDir, bool playAudio, DriverLog log)
        {
            _playAudio = playAudio;
            _log = log;
            string dir = Path.Combine(outDir, "narration");
            Directory.CreateDirectory(dir);
            string chosen = null;

            // System.Speech wants an STA thread.
            Exception error = null;
            var t = new Thread(() =>
            {
                try
                {
                    using (var synth = new SpeechSynthesizer())
                    {
                        if (!string.IsNullOrEmpty(voiceName))
                        {
                            try { synth.SelectVoice(voiceName); }
                            catch (Exception) when (voiceName == DefaultVoice) { /* not installed: keep the system default voice */ }
                            catch (Exception) { throw new UsageException("The voice '" + voiceName + "' is not installed. Installed: " + string.Join(", ", synth.GetInstalledVoices().Select(v => v.VoiceInfo.Name))); }
                        }
                        chosen = synth.Voice.Name;
                        synth.Rate = rate;
                        foreach (NarrationLine line in lines)
                        {
                            string path = Path.Combine(dir, line.Id + ".wav");
                            synth.SetOutputToWaveFile(path);
                            synth.Speak(line.Text);
                            synth.SetOutputToNull();
                            _clips[line.Id] = new VoiceClip { WavPath = path, Seconds = WavSeconds(path) };
                        }
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (error != null)
            {
                if (error is UsageException) throw error;
                throw new DriverFailure("Rendering the narration failed: " + error.GetType().Name + ": " + error.Message);
            }
            VoiceName = chosen;
            _log.Info("narration rendered: " + _clips.Count + " WAV files, voice '" + chosen + "', rate " + rate + ", total " +
                      _clips.Values.Sum(c => c.Seconds).ToString("0.0", CultureInfo.InvariantCulture) + " s");
        }

        public VoiceClip Clip(NarrationLine line)
        {
            VoiceClip c;
            if (!_clips.TryGetValue(line.Id, out c)) throw new DriverFailure("No rendered audio for narration line '" + line.Id + "'.");
            return c;
        }

        public Task SpeakAsync(NarrationLine line, CancellationToken cancel)
        {
            VoiceClip c = Clip(line);
            if (_playAudio)
            {
                return Task.Run(() =>
                {
                    using (var player = new SoundPlayer(c.WavPath)) player.PlaySync();
                }, cancel);
            }
            return Task.Delay(TimeSpan.FromSeconds(c.Seconds), cancel);
        }

        /// <summary>Duration of a PCM WAV file: data bytes / byte rate, read from the chunk headers.</summary>
        internal static double WavSeconds(string path)
        {
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                if (new string(r.ReadChars(4)) != "RIFF") throw new DriverFailure("Not a WAV file: " + path);
                r.ReadInt32();
                if (new string(r.ReadChars(4)) != "WAVE") throw new DriverFailure("Not a WAV file: " + path);
                int byteRate = 0;
                while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
                {
                    string id = new string(r.ReadChars(4));
                    int size = r.ReadInt32();
                    if (id == "fmt ")
                    {
                        r.ReadInt16(); r.ReadInt16(); r.ReadInt32();
                        byteRate = r.ReadInt32();
                        r.BaseStream.Seek(size - 12, SeekOrigin.Current);
                    }
                    else if (id == "data")
                    {
                        if (byteRate <= 0) throw new DriverFailure("WAV data before the format chunk: " + path);
                        long bytes = size;
                        long left = r.BaseStream.Length - r.BaseStream.Position;
                        if (bytes <= 0 || bytes > left) bytes = left; // streaming writers may leave the size unset
                        return (double)bytes / byteRate;
                    }
                    else
                    {
                        r.BaseStream.Seek(size + (size & 1), SeekOrigin.Current);
                    }
                }
            }
            throw new DriverFailure("No data chunk in " + path);
        }
    }

    internal sealed class LineEvent
    {
        public string Id;
        public int Scene;
        public string Text;
        public string Wav;
        public double Start;       // seconds since the recording start
        public double AudioEnd;    // Start + audio duration
        public double End;         // actions and audio both done (before the gap)
        public double Duration;    // audio seconds
    }

    internal sealed class SceneEvent
    {
        public int Scene;
        public string Title;
        public double Target;
        public double Start;
        public double End;
        public bool Done;
    }

    /// <summary>
    /// Scene, narration-line and motion intervals on one clock whose zero is the recording start (or the start of the
    /// pass when nothing is captured). Feeds the pacing summary and timeline.json.
    /// </summary>
    internal sealed class Timeline
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly DateTime _wallStartUtc = DateTime.UtcNow;
        private double _origin; // clock seconds that map to 0 in the output
        private readonly List<Tuple<double, double>> _covered = new List<Tuple<double, double>>(); // narration or motion
        private readonly List<SceneEvent> _scenes = new List<SceneEvent>();
        private readonly List<LineEvent> _lines = new List<LineEvent>();
        private readonly object _gate = new object();

        /// <summary>Seconds since the recording start (or since the timeline was created).</summary>
        public double Now { get { return _clock.Elapsed.TotalSeconds - _origin; } }

        public DateTime WallStartUtc { get { return _wallStartUtc; } }

        public bool HasRecordingStart { get; private set; }

        /// <summary>Timeline seconds at which the screen capture stopped (scenes 9 and 10 are cards composed afterwards); null when never stopped early.</summary>
        public double? CaptureEnd;

        /// <summary>Re-bases every time to the moment the recorder's first frame was captured.</summary>
        public void SetRecordingStart(DateTime startUtc)
        {
            lock (_gate)
            {
                double offset = (startUtc - _wallStartUtc).TotalSeconds;
                double shift = offset - _origin;
                _origin = offset;
                foreach (var s in _scenes) { s.Start -= shift; s.End -= shift; }
                foreach (var l in _lines) { l.Start -= shift; l.End -= shift; l.AudioEnd -= shift; }
                for (int i = 0; i < _covered.Count; i++) _covered[i] = Tuple.Create(_covered[i].Item1 - shift, _covered[i].Item2 - shift);
                HasRecordingStart = true;
            }
        }

        public void SceneStart(int scene, string title, double target)
        {
            lock (_gate) { _scenes.Add(new SceneEvent { Scene = scene, Title = title, Target = target, Start = Now }); }
        }

        public void SceneEnd(int scene)
        {
            lock (_gate)
            {
                SceneEvent s = _scenes.LastOrDefault(x => x.Scene == scene);
                if (s != null) { s.End = Now; s.Done = true; }
            }
        }

        public void AddLine(LineEvent e)
        {
            lock (_gate) { _lines.Add(e); }
        }

        public void Cover(double start, double end)
        {
            lock (_gate) { _covered.Add(Tuple.Create(start, end)); }
        }

        /// <summary>Marks an input action; motion is considered to last about half a second.</summary>
        public void Motion()
        {
            double t = Now;
            Cover(t, t + 0.5);
        }

        public double LongestDeadAir()
        {
            lock (_gate)
            {
                if (_covered.Count == 0) return Now;
                var sorted = _covered.OrderBy(c => c.Item1).ToList();
                double reach = sorted[0].Item2;
                double longest = Math.Max(0, sorted[0].Item1); // from the start of the pass to the first activity
                foreach (var c in sorted.Skip(1))
                {
                    if (c.Item1 > reach) longest = Math.Max(longest, c.Item1 - reach);
                    reach = Math.Max(reach, c.Item2);
                }
                longest = Math.Max(longest, Now - reach);
                return longest;
            }
        }

        public double SceneSeconds(int scene)
        {
            lock (_gate)
            {
                SceneEvent s = _scenes.LastOrDefault(x => x.Scene == scene && x.Done);
                return s == null ? 0 : s.End - s.Start;
            }
        }

        /// <summary>Writes per-scene actual vs target (+-30 %) and the longest dead air; returns true when everything is in range.</summary>
        public bool WriteSummary(DriverLog log, Storyboard sb, Pacing pacing, ResultGate gate = null)
        {
            bool ok = true;
            double actualTotal = 0, targetTotal = 0;
            log.Info("---- pacing summary ----");
            foreach (SceneInfo s in sb.Scenes)
            {
                SceneEvent ev;
                lock (_gate) { ev = _scenes.LastOrDefault(x => x.Scene == s.Scene && x.Done); }
                if (ev == null) { log.Info(string.Format("scene {0,2} {1,-28} target {2,4:F0} s  actual -", s.Scene, s.Title, s.Seconds)); continue; }
                double actual = ev.End - ev.Start;
                actualTotal += actual;
                targetTotal += s.Seconds;
                bool inRange = actual >= s.Seconds * 0.7 && actual <= s.Seconds * 1.3;
                if (!inRange) ok = false;
                log.Info(string.Format("scene {0,2} {1,-28} target {2,4:F0} s  actual {3,6:F1} s  {4,5:F2}x  {5}", s.Scene, s.Title, s.Seconds, actual,
                    actual / s.Seconds, inRange ? "ok" : "OUT OF RANGE (+-30%)"));
            }
            log.Info(string.Format("scenes total: actual {0:F1} s ({1}) vs target {2:F0} s ({3})", actualTotal, Clock(actualTotal), targetTotal, Clock(targetTotal)));
            double dead = LongestDeadAir();
            bool deadOk = dead <= pacing.MaxDeadAirSeconds;
            if (!deadOk) ok = false;
            log.Info(string.Format("longest dead air {0:F1} s (limit {1:F1} s) {2}", dead, pacing.MaxDeadAirSeconds, deadOk ? "ok" : "TOO LONG"));
            if (gate != null && gate.Results > 0)
            {
                bool holdOk = gate.ShortestHold >= pacing.HoldAfterResultSeconds - 0.05;
                if (!holdOk) ok = false;
                log.Info(string.Format("shortest hold after a visible result {0:F2} s over {1} results (minimum {2:F1} s) {3}", gate.ShortestHold, gate.Results,
                    pacing.HoldAfterResultSeconds, holdOk ? "ok" : "TOO SHORT"));
            }
            if (!ok) log.Warn("pacing summary: at least one scene is out of range or dead air is too long");
            return ok;
        }

        private static string Clock(double seconds)
        {
            int s = (int)Math.Round(seconds);
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        // ---------------------------------------------------------------- timeline.json

        internal static string Q(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? string.Empty)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        internal static string N(double v)
        {
            return v.ToString("0.000", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// timeline.json: {"aborted":..,"recordingStartUtc":..,"recorded":..,"voice":..,"scenes":[{scene,title,target,start,end,done}],
        /// "lines":[{id,scene,text,wav,start,audioEnd,end,duration}]}. All times in seconds since the recording start.
        /// </summary>
        public void WriteJson(string path, bool aborted, string voice, double rate, bool recorded, string rawVideo)
        {
            var sb = new StringBuilder();
            lock (_gate)
            {
                sb.AppendLine("{");
                sb.AppendLine("  \"aborted\": " + (aborted ? "true" : "false") + ",");
                sb.AppendLine("  \"recorded\": " + (recorded ? "true" : "false") + ",");
                sb.AppendLine("  \"recordingStartUtc\": " + Q(_wallStartUtc.AddSeconds(_origin).ToString("o", CultureInfo.InvariantCulture)) + ",");
                sb.AppendLine("  \"rawVideo\": " + Q(rawVideo) + ",");
                sb.AppendLine("  \"captureEnd\": " + (CaptureEnd.HasValue ? N(CaptureEnd.Value) : "null") + ",");
                sb.AppendLine("  \"voice\": " + Q(voice) + ",");
                sb.AppendLine("  \"rate\": " + rate.ToString(CultureInfo.InvariantCulture) + ",");
                sb.AppendLine("  \"scenes\": [");
                for (int i = 0; i < _scenes.Count; i++)
                {
                    SceneEvent s = _scenes[i];
                    sb.AppendLine("    {\"scene\": " + s.Scene + ", \"title\": " + Q(s.Title) + ", \"target\": " + N(s.Target) + ", \"start\": " + N(s.Start) +
                                  ", \"end\": " + N(s.Done ? s.End : Now) + ", \"done\": " + (s.Done ? "true" : "false") + "}" + (i < _scenes.Count - 1 ? "," : string.Empty));
                }
                sb.AppendLine("  ],");
                sb.AppendLine("  \"lines\": [");
                for (int i = 0; i < _lines.Count; i++)
                {
                    LineEvent l = _lines[i];
                    sb.AppendLine("    {\"id\": " + Q(l.Id) + ", \"scene\": " + l.Scene + ", \"text\": " + Q(l.Text) + ", \"wav\": " + Q(l.Wav) +
                                  ", \"start\": " + N(l.Start) + ", \"audioEnd\": " + N(l.AudioEnd) + ", \"end\": " + N(l.End) + ", \"duration\": " + N(l.Duration) + "}" +
                                  (i < _lines.Count - 1 ? "," : string.Empty));
                }
                sb.AppendLine("  ]");
                sb.AppendLine("}");
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
    }

    /// <summary>
    /// The scene API. <c>Line("s2-03", () => { ...actions... })</c> starts the narration audio, runs the actions
    /// attached to the line while it plays, and returns only when BOTH the audio (plus the pacing gap) and the
    /// actions have finished, so the next line starts after both.
    /// </summary>
    internal sealed class Narrator
    {
        private readonly Storyboard _storyboard;
        private readonly IVoice _voice;
        private readonly Pacing _pacing;
        private readonly DriverLog _log;
        private readonly Timeline _timeline;
        private readonly HashSet<string> _spoken = new HashSet<string>();
        private int _currentScene = -1;

        public Narrator(Storyboard storyboard, IVoice voice, Pacing pacing, DriverLog log, Timeline timeline)
        {
            _storyboard = storyboard;
            _voice = voice;
            _pacing = pacing;
            _log = log;
            _timeline = timeline;
        }

        public Timeline Timeline { get { return _timeline; } }

        public ICollection<string> Spoken { get { return _spoken; } }

        /// <summary>A scene; <paramref name="holdToTarget"/> (card scenes) pads the scene to its storyboard length.</summary>
        public void Scene(int scene, Action body, bool holdToTarget = false)
        {
            SceneInfo info = _storyboard.Scenes.FirstOrDefault(s => s.Scene == scene);
            if (info == null) throw new DriverFailure("Scene " + scene + " is not in the storyboard Scenes table.");
            _log.Info("=== scene " + scene + " (" + info.Title + ") ===");
            _currentScene = scene;
            _timeline.SceneStart(scene, info.Title, info.Seconds);
            double start = _timeline.Now;
            body();
            if (holdToTarget && !_pacing.IsFast)
            {
                double left = info.Seconds - (_timeline.Now - start);
                if (left > 0) Thread.Sleep(TimeSpan.FromSeconds(left));
            }
            _timeline.SceneEnd(scene);
        }

        /// <summary>One narration line with the actions that happen while it is spoken.</summary>
        public void Line(string id, Action actions)
        {
            NarrationLine line = _storyboard.Line(id);
            _log.Info("NARRATE " + id + ": " + line.Text);
            _spoken.Add(id);
            VoiceClip clip = _voice.Clip(line);

            double start = _timeline.Now;
            using (var cancel = new CancellationTokenSource())
            {
                Task audio = _voice.SpeakAsync(line, cancel.Token);
                try
                {
                    if (actions != null) actions();
                }
                catch (Exception)
                {
                    cancel.Cancel();
                    try { audio.Wait(); } catch (Exception) { /* cancelled */ }
                    throw;
                }

                // The audio wait has a timeout: a stuck player must not hang the run.
                double actionsDone = _timeline.Now - start;
                double allowed = Math.Max(0, clip.Seconds - actionsDone) + _pacing.AudioTimeoutSlackSeconds;
                if (!audio.Wait(TimeSpan.FromSeconds(allowed)))
                {
                    cancel.Cancel();
                    throw new DriverFailure("The audio of narration line " + id + " did not finish within " + allowed.ToString("0.#", CultureInfo.InvariantCulture) + " s.");
                }
            }

            double end = _timeline.Now;
            _timeline.Cover(start, start + clip.Seconds); // the voice; the actions mark their own motion (InputDriver.Busy)
            _timeline.AddLine(new LineEvent
            {
                Id = id, Scene = line.Scene, Text = line.Text, Wav = clip.WavPath,
                Start = start, AudioEnd = start + clip.Seconds, End = end, Duration = clip.Seconds,
            });
            if (_pacing.GapAfterLineSeconds > 0) Thread.Sleep(TimeSpan.FromSeconds(_pacing.GapAfterLineSeconds));
        }

        /// <summary>Narration line without actions (the screen holds still while it is spoken).</summary>
        public void Line(string id)
        {
            Line(id, null);
        }

        /// <summary>Hold after a visible result so a viewer can read it (>= 1.2 s at full pace).</summary>
        public void Hold()
        {
            Thread.Sleep(TimeSpan.FromSeconds(_pacing.HoldAfterResultSeconds));
        }
    }
}
