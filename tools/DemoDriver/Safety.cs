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

        /// <summary>Test hook only: DEMODRIVER_TEST_REALDB points the guard at a scratch file so the "changed" path can be proven safely.</summary>
        public const string TestRealDbEnvVar = "DEMODRIVER_TEST_REALDB";

        public static string RealDbPath
        {
            get
            {
                string hook = Environment.GetEnvironmentVariable(TestRealDbEnvVar);
                return string.IsNullOrWhiteSpace(hook) ? Path.Combine(RealDataDir, "orders.db") : hook;
            }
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
            if (d.IndexOf("pizzaexpressdemo", StringComparison.Ordinal) < 0)
                throw new RefusedException("The data folder '" + dataDir + "' is not under a folder named PizzaExpressDemo; it is deleted at the start of every run, so the driver refuses it.");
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

        public RealDbGuard(DriverLog log)
        {
            _log = log;
        }

        private static string Snapshot()
        {
            var fi = new FileInfo(DemoPaths.RealDbPath);
            if (!fi.Exists) return "missing";
            return fi.Length + " bytes, last-write " + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
        }

        public void Begin()
        {
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DemoPaths.TestRealDbEnvVar)))
                _log.Warn("TEST HOOK: the real-DB guard watches '" + DemoPaths.RealDbPath + "' instead of the real database.");
            _baseline = Snapshot();
            _log.Info("REAL DB baseline (" + DemoPaths.RealDbPath + "): " + _baseline);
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
}
