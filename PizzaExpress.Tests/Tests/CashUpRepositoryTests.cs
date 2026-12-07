using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class CashUpRepositoryTests
    {
        private string _tempDir;

        [TestInitialize]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "PxCashUp_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            DatabaseMigrator.Run(_tempDir);
        }

        [TestCleanup]
        public void TearDown()
        {
            System.Data.SQLite.SQLiteConnection.ClearAllPools();
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
        }

        private static CashUp Make(DateTime day, decimal counted, DateTime closedAt, string note = null)
            => new CashUp
            {
                Day = day, OpeningFloat = 100m, CashSales = 312.50m, CountedCash = counted,
                Note = note, ClosedAt = closedAt,
            };

        [TestMethod]
        public void CashUp_ComputesExpectedAndVariance()
        {
            var cashUp = Make(new DateTime(2026, 12, 7), 410.50m, DateTime.Now);

            Assert.AreEqual(412.50m, cashUp.ExpectedCash, "Float + cash sales.");
            Assert.AreEqual(-2.00m, cashUp.Variance, "Counted - expected (short by $2).");
        }

        [TestMethod]
        public void Save_ThenGetLatestForDay_RoundTrips()
        {
            var repo = new CashUpRepository(_tempDir);
            var day = new DateTime(2026, 12, 7);
            repo.Save(Make(day, 410.50m, new DateTime(2026, 12, 7, 22, 15, 0), "coins miscounted"));

            var loaded = repo.GetLatestForDay(day);

            Assert.IsNotNull(loaded);
            Assert.AreEqual(day, loaded.Day);
            Assert.AreEqual(100m, loaded.OpeningFloat);
            Assert.AreEqual(312.50m, loaded.CashSales);
            Assert.AreEqual(410.50m, loaded.CountedCash);
            Assert.AreEqual(-2.00m, loaded.Variance);
            Assert.AreEqual("coins miscounted", loaded.Note);
        }

        [TestMethod]
        public void GetLatestForDay_ReturnsMostRecentClose()
        {
            var repo = new CashUpRepository(_tempDir);
            var day = new DateTime(2026, 12, 7);
            repo.Save(Make(day, 400m, new DateTime(2026, 12, 7, 21, 0, 0)));
            repo.Save(Make(day, 412.50m, new DateTime(2026, 12, 7, 22, 0, 0)));

            Assert.AreEqual(412.50m, repo.GetLatestForDay(day).CountedCash);
        }

        [TestMethod]
        public void GetLatestForDay_OtherDay_ReturnsNull()
        {
            var repo = new CashUpRepository(_tempDir);
            repo.Save(Make(new DateTime(2026, 12, 6), 400m, new DateTime(2026, 12, 6, 22, 0, 0)));

            Assert.IsNull(repo.GetLatestForDay(new DateTime(2026, 12, 7)));
        }
    }
}
