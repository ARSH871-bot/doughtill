using System;
using System.IO;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    /// <summary>
    /// The PIZZAEXPRESS_DATA_DIR environment variable redirects the database, backups and logs to
    /// another folder (training / demo mode). One method (Program.DefaultDataDirectory) owns the
    /// decision; the logger, crash log, repository default constructor and About text derive from it.
    /// Tests mutate process state, so they never run in parallel and always restore the variable.
    /// </summary>
    [DoNotParallelize]
    [TestClass]
    public class DataDirectoryOverrideTests
    {
        private const string EnvVar = "PIZZAEXPRESS_DATA_DIR";

        private static string NewTempDir()
            => Path.Combine(Path.GetTempPath(), "pe-datadir-" + Guid.NewGuid().ToString("N"));

        private static void WithEnv(string value, Action action)
        {
            string previous = Environment.GetEnvironmentVariable(EnvVar);
            try
            {
                Environment.SetEnvironmentVariable(EnvVar, value);
                Program.ResetDataDirectoryCache();
                action();
            }
            finally
            {
                Environment.SetEnvironmentVariable(EnvVar, previous);
                Program.ResetDataDirectoryCache();
            }
        }

        private static string AppDataDefault()
            => Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "PizzaExpress");

        private static string CallProgram(string method)
        {
            var mi = typeof(Program).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(mi, method + " not found via reflection.");
            return (string)mi.Invoke(null, null);
        }

        // ── DefaultDataDirectory ──────────────────────────────────────────────

        [TestMethod]
        public void DefaultDataDirectory_WithOverride_ReturnsExactlyThatPath()
        {
            string dir = NewTempDir();
            WithEnv(dir, () => Assert.AreEqual(Path.GetFullPath(dir), Program.DefaultDataDirectory()));
        }

        [TestMethod]
        public void DefaultDataDirectory_Unset_ReturnsAppDataPizzaExpress()
        {
            WithEnv(null, () => Assert.AreEqual(AppDataDefault(), Program.DefaultDataDirectory()));
        }

        [TestMethod]
        public void DefaultDataDirectory_EmptyOrWhitespace_ReturnsAppDataPizzaExpress()
        {
            WithEnv("", () => Assert.AreEqual(AppDataDefault(), Program.DefaultDataDirectory()));
            WithEnv("   ", () => Assert.AreEqual(AppDataDefault(), Program.DefaultDataDirectory()));
        }

        // ── Resolved once, to a full path ─────────────────────────────────────

        [TestMethod]
        public void DefaultDataDirectory_RelativeOverrideWithSpaces_ReturnsTrimmedFullPath()
        {
            WithEnv("  pe-relative-data  ", () =>
                Assert.AreEqual(Path.GetFullPath("pe-relative-data"), Program.DefaultDataDirectory()));
        }

        [TestMethod]
        public void DefaultDataDirectory_CurrentDirectoryChangesLater_DataFolderDoesNotMove()
        {
            string original = Environment.CurrentDirectory;
            try
            {
                WithEnv("pe-relative-data", () =>
                {
                    // Compare the folder each answer points at, not just the text returned.
                    string atStart = Path.GetFullPath(Program.DefaultDataDirectory());
                    Environment.CurrentDirectory = Path.GetTempPath();
                    Assert.AreEqual(atStart, Path.GetFullPath(Program.DefaultDataDirectory()));
                });
            }
            finally
            {
                Environment.CurrentDirectory = original;
            }
        }

        [TestMethod]
        public void DefaultDataDirectory_VariableChangesAfterStartup_KeepsTheFirstAnswer()
        {
            string first = NewTempDir();
            WithEnv(first, () =>
            {
                Program.DefaultDataDirectory();
                Environment.SetEnvironmentVariable(EnvVar, NewTempDir());
                Assert.AreEqual(Path.GetFullPath(first), Program.DefaultDataDirectory());
            });
        }

        // ── Real-data guard ───────────────────────────────────────────────────

        [TestMethod]
        public void RealDataGuard_RecognisesTheRealFolderAndAnythingUnderIt()
        {
            Assert.IsTrue(RealDataGuard.IsRealDataDirectory(AppDataDefault()));
            Assert.IsTrue(RealDataGuard.IsRealDataDirectory(AppDataDefault().ToUpperInvariant() + "\\"));
            Assert.IsTrue(RealDataGuard.IsRealDataDirectory(Path.Combine(AppDataDefault(), "Backups")));
            Assert.IsFalse(RealDataGuard.IsRealDataDirectory(AppDataDefault() + "-training"));
            Assert.IsFalse(RealDataGuard.IsRealDataDirectory(NewTempDir()));
        }

        // ── Everything derives from it ────────────────────────────────────────

        [TestMethod]
        public void CrashLogPath_WithOverride_IsLogsUnderOverride()
        {
            string dir = NewTempDir();
            WithEnv(dir, () => Assert.AreEqual(Path.Combine(Path.GetFullPath(dir), "Logs"), CallProgram("CrashLogPath")));
        }

        [TestMethod]
        public void WriteCrashLog_WithOverride_WritesUnderOverride()
        {
            string dir = NewTempDir();
            try
            {
                WithEnv(dir, () =>
                {
                    var mi = typeof(Program).GetMethod("WriteCrashLog",
                        BindingFlags.NonPublic | BindingFlags.Static);
                    Assert.IsNotNull(mi);
                    mi.Invoke(null, new object[] { new Exception("override crash") });

                    string logs = Path.Combine(dir, "Logs");
                    Assert.IsTrue(Directory.Exists(logs), "Crash log folder should be under the override.");
                    Assert.AreEqual(1, Directory.GetFiles(logs, "crash_*.log").Length);
                });
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [TestMethod]
        public void FileLogger_DefaultConstructor_WithOverride_WritesUnderOverride()
        {
            string dir = NewTempDir();
            try
            {
                WithEnv(dir, () =>
                {
                    new FileLogger().Info("override log line");

                    string logs = Path.Combine(dir, "Logs");
                    Assert.IsTrue(Directory.Exists(logs), "Log folder should be under the override.");
                    Assert.AreEqual(1, Directory.GetFiles(logs, "app_*.log").Length);
                });
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [TestMethod]
        public void OrderRepository_DefaultConstructor_WithOverride_CreatesDatabaseUnderOverride()
        {
            string dir = NewTempDir();
            try
            {
                WithEnv(dir, () =>
                {
                    new OrderRepository();
                    Assert.IsTrue(File.Exists(Path.Combine(dir, "orders.db")),
                        "orders.db should be created in the override folder.");
                });
            }
            finally
            {
                // SQLite pooled connections may hold the file; best-effort cleanup.
                try { System.Data.SQLite.SQLiteConnection.ClearAllPools(); } catch { }
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        [TestMethod]
        public void AboutDataLocation_WithOverride_ShowsOverrideFolder()
        {
            var mi = typeof(Form1).GetMethod("AboutDataLocation",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(mi, "Form1.AboutDataLocation not found via reflection.");

            string dir = NewTempDir();
            WithEnv(dir, () =>
            {
                string text = (string)mi.Invoke(null, null);
                StringAssert.Contains(text, Path.GetFullPath(dir));
            });
        }
    }
}
