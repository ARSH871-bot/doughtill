using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DemoDriver
{
    /// <summary>The real shop data location and the demo data folder rules.</summary>
    internal static class DemoPaths
    {
        public static string RealDataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PizzaExpress"); }
        }

        public static string RealDbPath
        {
            get { return Path.Combine(RealDataDir, "orders.db"); }
        }

        /// <summary>C:\PizzaExpressDemo\data if creatable without admin rights, else %LOCALAPPDATA%\PizzaExpressDemo\data.</summary>
        public static string ResolveDefaultDataDir()
        {
            string primary = @"C:\PizzaExpressDemo\data";
            try
            {
                Directory.CreateDirectory(primary);
                string probe = Path.Combine(primary, ".write-probe");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return primary;
            }
            catch (Exception)
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PizzaExpressDemo", "data");
            }
        }

        private static string Norm(string p)
        {
            return Path.GetFullPath(p).TrimEnd('\\', '/').ToLowerInvariant();
        }

        /// <summary>Refuses a data folder that is, contains or sits inside the real shop data, or is not clearly a demo folder.</summary>
        public static void EnsureSafeDemoDataDir(string dataDir)
        {
            string d = Norm(dataDir);
            string real = Norm(RealDataDir);
            string appData = Norm(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            string root = Norm(Path.GetPathRoot(dataDir));

            if (d == real || d.StartsWith(real + "\\", StringComparison.Ordinal))
                throw new RefusedException("The data folder resolves to the real shop data (" + RealDataDir + "). Refusing to run.");
            if (real.StartsWith(d + "\\", StringComparison.Ordinal) || d == appData || d == root)
                throw new RefusedException("The data folder '" + dataDir + "' contains the real shop data. Refusing to run.");
            // The folder is deleted recursively every run: a path segment must be named exactly PizzaExpressDemo
            // (a substring such as "MyPizzaExpressDemoBackup" is not enough) and nothing on the way may be a reparse point.
            string full = Path.GetFullPath(dataDir).TrimEnd('\\', '/');
            string[] segments = full.Split('\\', '/');
            int demoIndex = Array.FindIndex(segments, sg => string.Equals(sg, "PizzaExpressDemo", StringComparison.OrdinalIgnoreCase));
            if (demoIndex < 0)
                throw new RefusedException("The data folder '" + dataDir + "' is not under a folder named PizzaExpressDemo; it is deleted at the start of every run, so the driver refuses it.");

            int depth = segments.Length - demoIndex - 1; // how many levels below the PizzaExpressDemo folder the data folder sits
            DirectoryInfo di = new DirectoryInfo(full);
            for (int level = 0; level <= depth && di != null; level++, di = di.Parent)
            {
                if (di.Exists && (di.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new RefusedException("The data folder path passes through a reparse point (junction or symbolic link) at '" + di.FullName + "'. Refusing to delete through it.");
            }
        }

        public static void RecreateDataDir(string dataDir)
        {
            if (Directory.Exists(dataDir))
            {
                // A SQLite file may be held for a moment by a process that was just stopped; retry briefly.
                for (int attempt = 1; ; attempt++)
                {
                    try { Directory.Delete(dataDir, true); break; }
                    catch (IOException) { if (attempt >= 10) throw; System.Threading.Thread.Sleep(500); }
                    catch (UnauthorizedAccessException) { if (attempt >= 10) throw; System.Threading.Thread.Sleep(500); }
                }
            }
            Directory.CreateDirectory(dataDir);
        }

        /// <summary>The machine currency symbol must be "$": status bar, totals and History use the machine culture.</summary>
        public static void EnsureDollarCurrency()
        {
            string symbol = CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol;
            if (symbol != "$")
                throw new RefusedException("The machine currency symbol is '" + symbol + "' (culture " + CultureInfo.CurrentCulture.Name +
                                           "), not '$'. The storyboard expects dollar amounts; refusing to run.");
        }

        /// <summary>Stops leftover instances of the demo exe (matched by full path) from an earlier aborted run.</summary>
        public static int StopStaleApp(string exePath, DriverLog log)
        {
            string target = Path.GetFullPath(exePath);
            string name = Path.GetFileNameWithoutExtension(target);
            int stopped = 0;
            foreach (Process p in Process.GetProcessesByName(name))
            {
                try
                {
                    string path = p.MainModule.FileName;
                    if (string.Equals(Path.GetFullPath(path), target, StringComparison.OrdinalIgnoreCase))
                    {
                        log.Warn("Stopping a leftover instance of the demo app (pid " + p.Id + ") from an earlier run.");
                        p.Kill();
                        p.WaitForExit(5000);
                        stopped++;
                    }
                }
                catch (Exception ex)
                {
                    log.Warn("Could not inspect process " + p.Id + ": " + ex.Message);
                }
            }
            return stopped;
        }
    }

    /// <summary>
    /// Spec D3: records size and last-write time of the real database at start and at exit, on every run.
    /// A difference is reported loudly and turns into a distinct exit code.
    /// </summary>
    internal sealed class RealDbGuard
    {
        private readonly DriverLog _log;
        private string _baseline;

        private readonly string _path;

        /// <param name="path">The database to watch: always the real one, except in --mode guardtest with --test-realdb.</param>
        public RealDbGuard(DriverLog log, string path)
        {
            _log = log;
            _path = path;
        }

        private string Snapshot()
        {
            var fi = new FileInfo(_path);
            if (!fi.Exists) return "missing";
            return fi.Length + " bytes, last-write " + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
        }

        public void Begin()
        {
            if (!string.Equals(Path.GetFullPath(_path), Path.GetFullPath(DemoPaths.RealDbPath), StringComparison.OrdinalIgnoreCase))
            {
                _log.Warn("GUARD SELF-TEST: the real-DB guard watches the scratch file '" + _path + "', not the real database.");
                Console.Error.WriteLine("*** GUARD SELF-TEST: watching a scratch file instead of the real database ***");
            }
            _baseline = Snapshot();
            _log.Info("REAL DB baseline (" + _path + "): " + _baseline);
        }

        /// <summary>Compares the real database with the baseline without reporting (the pre-input check reports itself).</summary>
        public bool Unchanged(out string now)
        {
            now = Snapshot();
            return string.Equals(now, _baseline, StringComparison.Ordinal);
        }

        /// <summary>Returns true when the real database is unchanged.</summary>
        public bool End()
        {
            string now = Snapshot();
            if (string.Equals(now, _baseline, StringComparison.Ordinal))
            {
                _log.Info("REAL DB unchanged: " + now);
                return true;
            }

            _log.Error("REAL DB CHANGED !!! before: " + _baseline + " | after: " + now);
            Console.Error.WriteLine("*** REAL DB CHANGED *** before: " + _baseline + " | after: " + now);
            return false;
        }
    }

    /// <summary>
    /// Review I2: before the driver types or clicks anything in a freshly launched app (the seed pass writes the PIN, the
    /// shop details and orders), the app must be proven to use the demo data folder: its orders.db exists there (the app
    /// creates it on start, before its first window) and the real database is still as it was at the start of the run.
    /// Otherwise the app the driver started is stopped and the run is refused before any input.
    /// </summary>
    internal sealed class DemoDataCheck
    {
        private const double FileGraceSeconds = 3;

        private readonly string _dataDir;
        private readonly RealDbGuard _guard;
        private readonly DriverLog _log;

        public DemoDataCheck(string dataDir, RealDbGuard guard, DriverLog log)
        {
            _dataDir = dataDir;
            _guard = guard;
            _log = log;
        }

        private string DemoDb
        {
            get { return Path.Combine(_dataDir, "orders.db"); }
        }

        /// <summary>Whether the demo orders.db exists already (before a launch: false on a fresh folder, true after the seed pass).</summary>
        public bool DemoDbExists()
        {
            return File.Exists(DemoDb);
        }

        /// <summary>Call once the launched app shows its first window and before any input reaches it.</summary>
        public void Verify(AppSession app, bool demoDbExistedBeforeLaunch)
        {
            var sw = Stopwatch.StartNew();
            bool exists = File.Exists(DemoDb);
            while (!exists && sw.Elapsed.TotalSeconds < FileGraceSeconds)
            {
                System.Threading.Thread.Sleep(100);
                exists = File.Exists(DemoDb);
            }

            string now;
            bool realUnchanged = _guard.Unchanged(out now);
            if (exists && realUnchanged)
            {
                _log.Info("DEMO DATA pre-check PASS: orders.db is in the demo data folder (" +
                          (demoDbExistedBeforeLaunch ? "already there before this launch, from the seed pass" : "created by this launch: the app honours PIZZAEXPRESS_DATA_DIR") +
                          ") and the REAL DB is unchanged since the start (" + now + "); input may start");
                return;
            }

            app.KillIfRunning();
            string why = !exists
                ? "the app did not create orders.db in the demo data folder " + _dataDir + ", so the exe given with --exe does not honour PIZZAEXPRESS_DATA_DIR (an old build or the installed app?)"
                : "the real database changed after the app started (now " + now + ")";
            _log.Error("DEMO DATA pre-check FAILED: " + why + ". Nothing was typed or clicked; the app the driver started was stopped.");
            throw new RefusedException("Demo data pre-check failed: " + why + ". Nothing was typed or clicked; the app was stopped. Rebuild the Release app or check --exe.");
        }
    }
}
