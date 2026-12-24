using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3;

namespace PizzaExpress.Tests.Tests
{
    /// <summary>
    /// Stops the whole run before any test can open, migrate or write the owner's real data.
    /// scripts/Run-Tests.ps1 and CI set PIZZAEXPRESS_DATA_DIR to a fresh temp folder; any other
    /// runner has to do the same.
    /// </summary>
    [TestClass]
    public class RealDataGuard
    {
        [AssemblyInitialize]
        public static void FailIfTestsWouldUseRealData(TestContext context)
        {
            string dir = Program.DefaultDataDirectory();
            if (IsRealDataDirectory(dir))
                throw new InvalidOperationException(
                    "Tests would use the real data folder (" + dir + "). " +
                    "Run them with scripts\\Run-Tests.ps1, or set PIZZAEXPRESS_DATA_DIR to an empty temp folder.");
        }

        internal static bool IsRealDataDirectory(string directory)
        {
            string real = WithSeparator(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PizzaExpress"));
            return WithSeparator(directory).StartsWith(real, StringComparison.OrdinalIgnoreCase);
        }

        private static string WithSeparator(string path)
            => Path.GetFullPath(path).TrimEnd('\\', '/') + "\\";
    }
}
