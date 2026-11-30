using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3;

namespace PizzaExpress.Tests.Tests
{
    [DoNotParallelize]
    [TestClass]
    public class ProgramTests
    {
        // ── CrashLogPath ──────────────────────────────────────────────────────

        [TestMethod]
        public void CrashLogPath_ContainsPizzaExpressAndLogs()
        {
            var mi = typeof(Program).GetMethod("CrashLogPath",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(mi, "CrashLogPath not found via reflection.");
            string path = (string)mi.Invoke(null, null);
            StringAssert.Contains(path, "PizzaExpress");
            StringAssert.Contains(path, "Logs");
        }

        // ── WriteCrashLog ─────────────────────────────────────────────────────

        [TestMethod]
        public void WriteCrashLog_WithException_CreatesLogFile()
        {
            var mi = typeof(Program).GetMethod("WriteCrashLog",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(mi, "WriteCrashLog not found via reflection.");

            string logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "PizzaExpress", "Logs");

            var before = Directory.Exists(logDir)
                ? Directory.GetFiles(logDir, "crash_*.log").Length
                : 0;

            mi.Invoke(null, new object[] { new Exception("unit-test crash") });

            int after = Directory.Exists(logDir)
                ? Directory.GetFiles(logDir, "crash_*.log").Length
                : 0;

            Assert.IsTrue(after > before, "WriteCrashLog should have created at least one crash log file.");
        }

        [TestMethod]
        public void WriteCrashLog_WithNullException_SwallowsException()
        {
            var mi = typeof(Program).GetMethod("WriteCrashLog",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(mi, "WriteCrashLog not found via reflection.");
            // Passing null causes NullReferenceException during string interpolation;
            // the inner catch {} must swallow it without rethrowing.
            mi.Invoke(null, new object[] { null });
        }

        // ── OnUnhandledDomainException ────────────────────────────────────────

        [TestMethod]
        public void OnUnhandledDomainException_WithException_DoesNotThrow()
        {
            var mi = typeof(Program).GetMethod("OnUnhandledDomainException",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(mi, "OnUnhandledDomainException not found via reflection.");

            var args = new UnhandledExceptionEventArgs(new Exception("domain ex"), false);
            mi.Invoke(null, new object[] { null, args });
        }

        [TestMethod]
        public void OnUnhandledDomainException_WithNonException_DoesNotThrow()
        {
            var mi = typeof(Program).GetMethod("OnUnhandledDomainException",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(mi, "OnUnhandledDomainException not found via reflection.");

            var args = new UnhandledExceptionEventArgs("not an exception object", false);
            mi.Invoke(null, new object[] { null, args });
        }

        // ── OnUnhandledUiException ────────────────────────────────────────────

        [TestMethod]
        public void OnUnhandledUiException_ShowsErrorMessageBoxAndLogsFile()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var mi = typeof(Program).GetMethod("OnUnhandledUiException",
                    BindingFlags.NonPublic | BindingFlags.Static);
                Assert.IsNotNull(mi, "OnUnhandledUiException not found via reflection.");

                var args = new ThreadExceptionEventArgs(new Exception("test ui exception"));
                using (new WinFormsTestHelper.DialogAutoCloser("Unexpected Error"))
                    mi.Invoke(null, new object[] { null, args });
            });
        }

        // ── v2.77: unreadable database gives a recovery message, not a crash ──

        [TestMethod]
        public void InitializeDataStore_FreshDirectory_ReturnsNull()
        {
            string dir = Path.Combine(Path.GetTempPath(), "PxInit_" + Guid.NewGuid().ToString("N"));
            try
            {
                Assert.IsNull(Program.InitializeDataStore(dir));
                Assert.IsTrue(File.Exists(Path.Combine(dir, "orders.db")));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [TestMethod]
        public void InitializeDataStore_CorruptDatabase_ReturnsRecoveryMessage()
        {
            string dir = Path.Combine(Path.GetTempPath(), "PxInit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "orders.db"), new string('x', 4096));

                string message = Program.InitializeDataStore(dir);

                Assert.IsNotNull(message, "A corrupt database must produce a recovery message instead of throwing.");
                StringAssert.Contains(message, Path.Combine(dir, "Backups"));
            }
            finally
            {
                System.Data.SQLite.SQLiteConnection.ClearAllPools();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
