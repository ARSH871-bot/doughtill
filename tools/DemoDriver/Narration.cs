using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DemoDriver
{
    /// <summary>Plays one narration line. The task completes when the audio has finished.</summary>
    internal interface IVoice
    {
        Task SpeakAsync(NarrationLine line, CancellationToken cancel);
    }

    /// <summary>
    /// Narration stub (no TTS yet): pretends the line takes StubMsPerChar per character. The recorded pass
    /// (Task 5) swaps in a System.Speech voice behind the same interface.
    /// </summary>
    internal sealed class StubVoice : IVoice
    {
        private readonly Pacing _pacing;

        public StubVoice(Pacing pacing)
        {
            _pacing = pacing;
        }

        public Task SpeakAsync(NarrationLine line, CancellationToken cancel)
        {
            int ms = (int)(line.Text.Length * _pacing.StubMsPerChar);
            return Task.Delay(Math.Max(0, ms), cancel);
        }
    }

    /// <summary>Scene/line/motion intervals, for the pacing summary (per-scene actual vs target, longest dead air).</summary>
    internal sealed class Timeline
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<Tuple<double, double>> _covered = new List<Tuple<double, double>>(); // narration or motion
        private readonly Dictionary<int, double> _sceneStart = new Dictionary<int, double>();
        private readonly Dictionary<int, double> _sceneEnd = new Dictionary<int, double>();
        private readonly object _gate = new object();

        public double Now { get { return _clock.Elapsed.TotalSeconds; } }

        public void SceneStart(int scene) { lock (_gate) { _sceneStart[scene] = Now; } }

        public void SceneEnd(int scene) { lock (_gate) { _sceneEnd[scene] = Now; } }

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
                double longest = sorted[0].Item1; // from the start of the run to the first activity
                foreach (var c in sorted.Skip(1))
                {
                    if (c.Item1 > reach) longest = Math.Max(longest, c.Item1 - reach);
                    reach = Math.Max(reach, c.Item2);
                }
                longest = Math.Max(longest, Now - reach);
                return longest;
            }
        }

        /// <summary>Writes per-scene actual vs target (+-30 %) and the longest dead air; returns true when everything is in range.</summary>
        public bool WriteSummary(DriverLog log, Storyboard sb, Pacing pacing)
        {
            bool ok = true;
            log.Info("---- pacing summary ----");
            foreach (SceneInfo s in sb.Scenes)
            {
                double a = 0, b = 0;
                bool has;
                lock (_gate) { has = _sceneStart.TryGetValue(s.Scene, out a) && _sceneEnd.TryGetValue(s.Scene, out b); }
                if (!has) { log.Info(string.Format("scene {0,2} {1,-28} target {2,4:F0} s  actual -", s.Scene, s.Title, s.Seconds)); continue; }
                double actual = b - a;
                bool inRange = actual >= s.Seconds * 0.7 && actual <= s.Seconds * 1.3;
                if (!inRange) ok = false;
                log.Info(string.Format("scene {0,2} {1,-28} target {2,4:F0} s  actual {3,6:F1} s  {4}", s.Scene, s.Title, s.Seconds, actual, inRange ? "ok" : "OUT OF RANGE (+-30%)"));
            }
            double dead = LongestDeadAir();
            bool deadOk = dead <= pacing.MaxDeadAirSeconds;
            if (!deadOk) ok = false;
            log.Info(string.Format("longest dead air {0:F1} s (limit {1:F1} s) {2}", dead, pacing.MaxDeadAirSeconds, deadOk ? "ok" : "TOO LONG"));
            return ok;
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

        public Narrator(Storyboard storyboard, IVoice voice, Pacing pacing, DriverLog log, Timeline timeline)
        {
            _storyboard = storyboard;
            _voice = voice;
            _pacing = pacing;
            _log = log;
            _timeline = timeline;
        }

        public Timeline Timeline { get { return _timeline; } }

        public void Scene(int scene, Action body)
        {
            _log.Info("=== scene " + scene + " ===");
            _timeline.SceneStart(scene);
            try { body(); }
            finally { _timeline.SceneEnd(scene); }
        }

        /// <summary>One narration line with the actions that happen while it is spoken.</summary>
        public void Line(string id, Action actions)
        {
            NarrationLine line = _storyboard.Line(id);
            _log.Info("NARRATE " + id + ": " + line.Text);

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

                audio.Wait();
                _timeline.Cover(start, _timeline.Now);
            }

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
