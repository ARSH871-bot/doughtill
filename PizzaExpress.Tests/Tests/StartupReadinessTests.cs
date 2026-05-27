using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class StartupReadinessTests
    {
        [TestMethod]
        public void FreshDataDirectory_FullStartupChain_ReturnsExpectedDefaults()
        {
            string tempDir = Path.Combine(
                Path.GetTempPath(),
                "PizzaExpressFirstRunTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 1. Migrations: creates orders.db and seeds default settings
                DatabaseMigrator.Run(tempDir);
                Assert.IsTrue(File.Exists(Path.Combine(tempDir, "orders.db")));

                // 2. Default settings: SettingsRepository reads seeded values
                var settings = new SettingsRepository(tempDir);

                // 3. PIN not configured on first run: no login gate
                Assert.IsFalse(PinLoginForm.PinRequired(settings));

                // 4. Cart default prices: non-zero after seeding
                var cart = new CartService(settings);
                Assert.IsTrue(cart.GetDrinkCanPrice() > 0m);
                Assert.IsTrue(cart.GetWaterPrice()    > 0m);
                Assert.IsTrue(cart.GetSidePrice()     > 0m);

                // 5. Auto-backup on fresh directory: must not throw
                DatabaseBackupService.RunAutoBackup(tempDir);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
