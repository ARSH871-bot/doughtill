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
            using (var log = new DriverLog(Path.Combine(opts.OutDir, "driver.log")))
            {
                return new Runner(opts, log).Run();
            }
        }
    }

    /// <summary>One driver run: safety checks, stage, launch, the requested pass, real-DB guard, exit code.</summary>
    internal sealed class Runner
    {
        private readonly Options _opts;
        private readonly DriverLog _log;
        private readonly RealDbGuard _dbGuard;
        private readonly FailureReporter _reporter;
        private readonly StageWindow _stage = new StageWindow();
        private AppSession _app;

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

            int code;
            try
            {
                code = RunPasses();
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
                _stage.Dispose();
            }

            // The real-DB guard runs on every exit path, including aborts.
            if (!_dbGuard.End()) code = ExitCodes.RealDbChanged;

            _log.Info("DemoDriver exit code " + code);
            return code;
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
            DemoPaths.StopStaleApp(_opts.ExePath, _log);
            DemoPaths.RecreateDataDir(dataDir);
            _log.Info("demo data folder re-created (fresh)");

            bool fast = _opts.DryRun || _opts.Mode == RunMode.Seed || _opts.Mode == RunMode.Dump;
            Pacing pacing = fast ? Pacing.Fast() : Pacing.Full();
            if (_opts.Rate.HasValue) pacing.TtsRate = _opts.Rate.Value;

            var guard = new InputGuard(pacing, _log);
            guard.LastDriverPosition = Native.CursorPosition();
            var input = new InputDriver(pacing, guard, _log);

            _stage.Start(storyboard.Brand);
            _log.Info("stage window up over work area " + _stage.WorkArea);

            if (_opts.Mode == RunMode.Dump)
                return DumpMode(dataDir, pacing, guard, input);

            if (_opts.Mode == RunMode.Seed || _opts.Mode == RunMode.All)
            {
                var seed = new SeedPass(storyboard, pacing, guard, input, _log, _stage, _reporter, _opts, dataDir);
                seed.Run();
            }

            if (_opts.Mode == RunMode.Record || _opts.Mode == RunMode.All)
            {
                _log.Warn("The recorded pass is Task 5; nothing recorded.");
                if (_opts.Mode == RunMode.Record) return ExitCodes.BadArguments;
            }

            return ExitCodes.Ok;
        }

        private int DumpMode(string dataDir, Pacing pacing, InputGuard guard, InputDriver input)
        {
            _app = AppSession.Launch(_opts.ExePath, dataDir, pacing, guard, input, _log, _stage);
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
