using System;
using System.IO;
using System.Threading;
using System.Windows.Automation;

namespace DemoDriver
{
    internal static class Program
    {
        [MTAThread]
        private static int Main(string[] args)
        {
            Native.SetProcessDPIAware(); // belt and braces; app.manifest already declares DPI awareness

            Options opts;
            try
            {
                opts = Options.Parse(args);
            }
            catch (UsageException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return ExitCodes.BadArguments;
            }

            Directory.CreateDirectory(opts.OutDir);
            if (opts.Mode == RunMode.SelfTest)
            {
                // Pure data checks: no real-DB guard, no stage, no app, no recorder, no input.
                using (var testLog = new DriverLog(Path.Combine(opts.OutDir, "driver.log")))
                {
                    testLog.Info("DemoDriver selftest");
                    int failures = HiringSelfTest.Run(testLog);
                    return failures == 0 ? ExitCodes.Ok : ExitCodes.Failure;
                }
            }

            if (opts.Mode == RunMode.Hiring)
            {
                // Plan only: no real-DB guard, no stage, no app, no recorder, no input.
                using (var hiringLog = new DriverLog(Path.Combine(opts.OutDir, "driver.log")))
                {
                    hiringLog.Info("DemoDriver hiring plan");
                    return HiringMode.Run(opts, hiringLog);
                }
            }

            using (var log = new DriverLog(Path.Combine(opts.OutDir, "driver.log")))
            {
                return new Runner(opts, log).Run();
            }
        }
    }

    /// <summary>One driver run: safety checks, stage, launch, the requested pass(es), real-DB guard, exit code.</summary>
    internal sealed class Runner
    {
        private readonly Options _opts;
        private readonly DriverLog _log;
        private readonly RealDbGuard _dbGuard;
        private readonly FailureReporter _reporter;
        private readonly StageWindow _stage = new StageWindow();
        private readonly Timeline _timeline = new Timeline();
        private AppSession _app;
        private ScreenRecorder _recorder;
        private SpeechVoice _speech;
        private bool _recordPassStarted;
        private bool _recordPassFinished;
        private Pacing _recordPacing;
        private ResultGate _recordGate;
        private int _wound;           // 1 once the real-DB guard, recorder, timeline and stage have been wound up
        private bool _dbUnchanged = true;
        private readonly ManualResetEvent _windDownDone = new ManualResetEvent(false); // set when the first wind-down has finished

        public Runner(Options opts, DriverLog log)
        {
            _opts = opts;
            _log = log;
            _dbGuard = new RealDbGuard(log, opts.Mode == RunMode.GuardTest && opts.TestRealDb != null ? opts.TestRealDb : DemoPaths.RealDbPath);
            _reporter = new FailureReporter(opts.OutDir, log);
        }

        public int Run()
        {
            _log.Info("DemoDriver start: mode=" + _opts.Mode + (_opts.DryRun ? " (dry run)" : string.Empty));
            _log.Info("out folder: " + _opts.OutDir);
            _dbGuard.Begin();

            // Ctrl+C or a closed console must not leave ffmpeg capturing: wind everything down from the handler too.
            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                _log.Error("INTERRUPTED (Ctrl+C): winding down");
                WindDown(true);
                _log.Info("DemoDriver exit code 130");
                Environment.Exit(130);
            };
            AppDomain.CurrentDomain.ProcessExit += (sender, e) =>
            {
                if (Volatile.Read(ref _wound) == 0)
                {
                    _log.Error("PROCESS EXIT before the run finished: winding down");
                    WindDown(true);
                }
            };

            int code;
            bool aborted = true;
            try
            {
                code = RunPasses();
                aborted = code != ExitCodes.Ok;
            }
            catch (UsageException ex)
            {
                _log.Error("USAGE/STORYBOARD: " + ex.Message);
                code = ExitCodes.BadArguments;
            }
            catch (RefusedException ex)
            {
                _log.Error("REFUSED: " + ex.Message);
                code = ExitCodes.Refused;
            }
            catch (GuardAbortException ex)
            {
                _log.Error("ABORTED BY INPUT GUARD: " + ex.Message);
                _reporter.Capture(ex.Message);
                code = ExitCodes.InputGuardAbort;
            }
            catch (DriverFailure ex)
            {
                _log.Error("FAILED: " + ex.Message);
                _reporter.Capture(ex.Message);
                code = ExitCodes.Failure;
            }
            catch (Exception ex)
            {
                _log.Error("UNEXPECTED " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace);
                _reporter.Capture(ex.GetType().Name + ": " + ex.Message);
                code = ExitCodes.Failure;
            }
            finally
            {
                // The real-DB guard runs first on every exit path (success, failure, abort, exception, Ctrl+C); only then the
                // recorder, the timeline and the stage are wound up, and a failure in one of them cannot skip the others.
                WindDown(aborted);
            }

            if (!_dbUnchanged) code = ExitCodes.RealDbChanged;

            _log.Info("DemoDriver exit code " + code);
            return code;
        }

        /// <summary>Real-DB guard, then recorder stop, timeline, stage; runs once (normal end, failure, Ctrl+C or process exit).</summary>
        private void WindDown(bool aborted)
        {
            if (Interlocked.Exchange(ref _wound, 1) != 0)
            {
                // Someone else is already winding down (main thread, Ctrl+C handler or ProcessExit): wait for it to finish, so
                // the process cannot end while the timeline or the guard report is still being written.
                _windDownDone.WaitOne(TimeSpan.FromSeconds(Pacing.Full().RecorderStopSeconds + 30));
                return;
            }

            try
            {
                try
                {
                    _dbUnchanged = _dbGuard.End();
                }
                finally
                {
                    try { FinishRecorderAndTimeline(aborted); }
                    finally { _stage.Dispose(); }
                }
            }
            finally
            {
                _windDownDone.Set();
            }
        }

        /// <summary>The app has exited (end of scene 8): stop the capture; the cards of scenes 9 and 10 are composed from the timeline.</summary>
        private void StopCaptureAfterApp()
        {
            _timeline.CaptureEnd = _timeline.Now;
            _log.Info("capture ends here (scenes 9 and 10 are cards, composed from timeline.json)");
            if (_recorder != null) _recorder.Stop();
        }

        private void FinishRecorderAndTimeline(bool aborted)
        {
            try
            {
                if (_recorder != null)
                {
                    // Whatever ended the run (failure, input guard, Ctrl+C), the last captured frames show only the stage.
                    _stage.CoverAll("capture stopping", noWait: true);
                    _recorder.Stop();
                }
            }
            catch (Exception ex)
            {
                _log.Error("recorder stop failed: " + ex.Message);
            }

            if (_recordPassStarted)
            {
                try
                {
                    bool abortedRun = aborted || !_recordPassFinished;
                    string path = Path.Combine(_opts.OutDir, "timeline.json");
                    _timeline.WriteJson(path, abortedRun, _speech != null ? _speech.VoiceName : null, _recordPacing != null ? _recordPacing.TtsRate : 0,
                        _recorder != null, _recorder != null ? Path.GetFileName(_recorder.OutPath) : null);
                    _log.Info("timeline written: timeline.json" + (abortedRun ? " (aborted: true)" : string.Empty));
                }
                catch (Exception ex)
                {
                    _log.Error("timeline write failed: " + ex.Message);
                }
            }
        }

        private int RunPasses()
        {
            if (_opts.Mode == RunMode.GuardTest)
            {
                GuardSelfTest.Run(_log, _opts.TestRealDb);
                return ExitCodes.Ok;
            }

            if (!File.Exists(_opts.ExePath)) throw new RefusedException("The app exe was not found: " + _opts.ExePath + " (build Release first).");
            DemoPaths.EnsureDollarCurrency();

            Storyboard storyboard = Storyboard.Load(_opts.StoryboardPath);
            _log.Info("storyboard loaded: " + storyboard.Narration.Count + " narration lines, " + storyboard.SeedOrders.Count +
                      " seed orders, " + storyboard.MainOrder.Count + " main-order steps, " + storyboard.Expected.Count + " expected values");

            string dataDir = string.IsNullOrEmpty(_opts.DataDir) ? DemoPaths.ResolveDefaultDataDir() : _opts.DataDir;
            DemoPaths.EnsureSafeDemoDataDir(dataDir);
            var dataCheck = new DemoDataCheck(dataDir, _dbGuard, _log);
            DemoPaths.StopStaleApp(_opts.ExePath, _log);
            if (_opts.KeepData)
            {
                if (!Directory.Exists(dataDir)) throw new RefusedException("--keep-data needs an existing demo data folder (" + dataDir + ").");
                _log.Warn("--keep-data: the demo data folder is NOT re-created (development run).");
            }
            else if (_opts.Mode != RunMode.RecorderTest)
            {
                DemoPaths.RecreateDataDir(dataDir);
                _log.Info("demo data folder re-created (fresh)");
            }

            _stage.Start(storyboard.Brand, _log);
            _log.Info("stage window up over work area " + _stage.WorkArea);

            if (_opts.Mode == RunMode.RecorderTest)
                return RecorderSelfTest();

            // The seed pass always runs at fast pacing; only the recorded pass runs at full pace (unless --dry-run).
            if (_opts.Mode == RunMode.Dump)
            {
                Pacing dumpPacing = Pacing.Fast();
                var dumpGuard = new InputGuard(dumpPacing, _log);
                dumpGuard.LastDriverPosition = Native.CursorPosition();
                return DumpMode(dataDir, dumpPacing, dumpGuard, new InputDriver(dumpPacing, dumpGuard, _log), dataCheck);
            }

            if (_opts.Mode == RunMode.Seed || _opts.Mode == RunMode.All)
            {
                Pacing fast = Pacing.Fast();
                var guard = new InputGuard(fast, _log);
                guard.LastDriverPosition = Native.CursorPosition();
                var input = new InputDriver(fast, guard, _log);
                new SeedPass(storyboard, fast, guard, input, _log, _stage, _reporter, _opts, dataDir, dataCheck).Run();
            }

            if (_opts.Mode == RunMode.Record || _opts.Mode == RunMode.All)
                RunRecordPass(storyboard, dataDir, dataCheck);

            return ExitCodes.Ok;
        }

        private void RunRecordPass(Storyboard storyboard, string dataDir, DemoDataCheck dataCheck)
        {
            Pacing pacing = _opts.DryRun ? Pacing.Fast() : Pacing.Full();
            if (_opts.Rate.HasValue) pacing.TtsRate = _opts.Rate.Value;
            _recordPacing = pacing;

            // Narration is rendered before anything is captured, so TTS time never shows up in the video.
            IVoice voice;
            if (_opts.DryRun || _opts.NoVoice)
            {
                voice = new EstimateVoice(pacing, wait: !_opts.DryRun);
                _log.Info("narration: no TTS; durations estimated as words / " + pacing.EstimateWordsPerSecond + " + " + pacing.EstimateExtraSeconds + " s" +
                          (_opts.DryRun ? " (dry run: nothing waits)" : string.Empty));
            }
            else
            {
                _speech = new SpeechVoice(storyboard.Narration, string.IsNullOrEmpty(_opts.Voice) ? SpeechVoice.DefaultVoice : _opts.Voice, pacing.TtsRate, _opts.OutDir, _opts.PlayAudio, _log);
                voice = _speech;
            }

            var guard = new InputGuard(pacing, _log);
            var input = new InputDriver(pacing, guard, _log);
            input.Busy += seconds => { double end = _timeline.Now; _timeline.Cover(end - seconds, end); };
            _recordGate = input.Gate;

            _recordPassStarted = true;
            // Review C1: from here until the capture stops only the stage or the app may be on screen. No app window exists
            // yet, so the stage goes topmost (a background process cannot raise a window above the foreground one otherwise).
            _stage.CoverAll("recorded pass: no app window yet");
            StageCoverage.Check("before-capture", _stage, 0, _log);
            if (!string.IsNullOrEmpty(_opts.RecordPath))
            {
                _recorder = new ScreenRecorder(ScreenRecorder.FindFfmpeg(_opts.FfmpegPath), _opts.RecordPath,
                    Path.Combine(_opts.OutDir, "ffmpeg.log"), _stage.WorkArea, pacing, _log);
                _recorder.Start();
                _timeline.SetRecordingStart(_recorder.StartUtc);
            }
            else
            {
                _timeline.SetRecordingStart(DateTime.UtcNow); // no capture: time zero is the start of the recorded pass
                _log.Info("recorder: no --record path, nothing is captured (timeline starts with the pass)");
            }

            if (_opts.TestExitAfter > 0)
            {
                // Development proof of the wind-down: end the process abruptly in the middle of the pass.
                var killer = new Thread(() =>
                {
                    Thread.Sleep(_opts.TestExitAfter * 1000);
                    _log.Warn("self-test: ending the process abruptly now");
                    Environment.Exit(7);
                });
                killer.IsBackground = true;
                killer.Start();
            }

            guard.LastDriverPosition = Native.CursorPosition();
            var narrator = new Narrator(storyboard, voice, pacing, _log, _timeline);
            var pass = new RecordPass(storyboard, pacing, guard, input, _log, _stage, _reporter, _opts, dataDir, narrator, dataCheck);
            pass.AppExited = StopCaptureAfterApp;
            pass.Run();
            _recordPassFinished = true;

            if (pacing.IsFast) _log.Info("dry run: the pacing summary below only shows the fast pace (it is meaningful at full pace)");
            _timeline.WriteSummary(_log, storyboard, pacing, _recordGate);
            _log.Info("assertions so far: " + _log.Passed + " PASS, " + _log.Failed + " FAIL");
            _log.Info("stage coverage checks: " + _log.StagePassed + " PASS (nothing but the stage or the app on screen at each)");
        }

        /// <summary>--mode recorder: capture the stage for a few seconds, stop with q, report the recording start reference.</summary>
        private int RecorderSelfTest()
        {
            Pacing pacing = Pacing.Full();
            string raw = string.IsNullOrEmpty(_opts.RecordPath) ? Path.Combine(_opts.OutDir, "recorder-test.mkv") : _opts.RecordPath;
            var rec = new ScreenRecorder(ScreenRecorder.FindFfmpeg(_opts.FfmpegPath), raw, Path.Combine(_opts.OutDir, "ffmpeg.log"), _stage.WorkArea, pacing, _log);
            _recorder = rec;
            _stage.CoverAll("recorder self-test");
            StageCoverage.Check("recorder-self-test", _stage, 0, _log);
            DateTime launched = DateTime.UtcNow;
            rec.Start();
            double lag = (rec.StartUtc - launched).TotalSeconds;
            _log.Info("recorder self-test: first frame " + lag.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s after ffmpeg was launched");
            DateTime t0 = DateTime.UtcNow;
            if (_opts.TestExitAfter > 0)
            {
                Thread.Sleep(_opts.TestExitAfter * 1000);
                _log.Warn("self-test: ending the process abruptly now (the ProcessExit handler must stop ffmpeg with q)");
                Environment.Exit(7);
            }
            Thread.Sleep(8000);
            double captured = (DateTime.UtcNow - rec.StartUtc).TotalSeconds;
            rec.Stop();
            _log.Info("recorder self-test: expected video duration about " + captured.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s (start reference to the q)");
            return File.Exists(raw) ? ExitCodes.Ok : ExitCodes.Failure;
        }

        private int DumpMode(string dataDir, Pacing pacing, InputGuard guard, InputDriver input, DemoDataCheck dataCheck)
        {
            _app = AppSession.Launch(_opts.ExePath, dataDir, pacing, guard, input, _log, _stage, dataCheck);
            _reporter.Ui = _app.Ui;
            try
            {
                string path = Path.Combine(_opts.OutDir, "dump-main.txt");
                File.WriteAllText(path, Ui.DumpTree(_app.Main, 20, 4000));
                _log.Info("dumped the main window UIA tree to dump-main.txt");
                AutomationElement grp = _app.Ui.TryFindId(_app.Main, "grpPizzaSize");
                if (grp != null) File.WriteAllText(Path.Combine(_opts.OutDir, "dump-pizzasize-raw.txt"), Ui.DumpTree(grp, 6, 200, true));
            }
            finally
            {
                _app.KillIfRunning();
            }
            return ExitCodes.Ok;
        }
    }
}
