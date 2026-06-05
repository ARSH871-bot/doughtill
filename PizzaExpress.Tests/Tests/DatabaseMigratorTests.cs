using System;
using System.Data.SQLite;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class DatabaseMigratorTests
    {
        private string _tempDir;

        [TestInitialize]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "PizzaExpressMigratorTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TestCleanup]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [TestMethod]
        public void Run_FreshDirectory_CreatesDatabaseAndSeedsSettings()
        {
            DatabaseMigrator.Run(_tempDir);

            var settings = new SettingsRepository(_tempDir);

            Assert.IsTrue(File.Exists(Path.Combine(_tempDir, "orders.db")));
            Assert.AreEqual("30", settings.Get("DeliveryMinutes"));
            Assert.AreEqual(string.Empty, settings.Get("StaffPin"));
        }

        [TestMethod]
        public void Run_CanBeCalledRepeatedly_WithoutBreakingRepositoryUsage()
        {
            DatabaseMigrator.Run(_tempDir);
            DatabaseMigrator.Run(_tempDir);

            var repo = new OrderRepository(_tempDir);
            var record = new OrderRecord
            {
                Id = "MIGRATE1",
                OrderDate = new DateTime(2026, 3, 30, 9, 0, 0),
                CustomerName = "Repeat Safe",
                PaymentMethod = "Cash",
                Subtotal = 10.00m,
                Tax = 1.50m,
                Total = 9.50m,
                Discount = 2.00m,
                DiscountDescription = "PROMO",
            };
            record.Lines.Add(new OrderLineRecord
            {
                Item = "Large Pizza",
                Quantity = 1,
                Price = 10.00m,
            });

            repo.Save(record);
            var loaded = repo.LoadAll();

            Assert.AreEqual(1, loaded.Count);
            Assert.AreEqual(2.00m, loaded[0].Discount);
            Assert.AreEqual("PROMO", loaded[0].DiscountDescription);
        }

        [TestMethod]
        public void Run_ExistingDbWithoutNotesColumn_AddsNotesColumn_AndLoadsLegacyRowAsEmpty()
        {
            string dbPath = Path.Combine(_tempDir, "orders.db");
            string cs = $"Data Source={dbPath};Version=3;DateTimeFormat=ISO8601;";

            // Simulate a pre-0005 database: OrderLines without a Notes column, with a legacy row.
            using (var conn = new SQLiteConnection(cs))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText =
                        "CREATE TABLE Orders (Id TEXT PRIMARY KEY NOT NULL, OrderDate TEXT NOT NULL, CustomerName TEXT, " +
                        "Address TEXT, City TEXT, Region TEXT, PostalCode TEXT, PaymentMethod TEXT, " +
                        "Subtotal REAL NOT NULL DEFAULT 0, Tax REAL NOT NULL DEFAULT 0, Total REAL NOT NULL DEFAULT 0, " +
                        "Status TEXT NOT NULL DEFAULT 'Active', Discount REAL NOT NULL DEFAULT 0, DiscountDescription TEXT, " +
                        "PaymentReference TEXT);" +
                        "CREATE TABLE OrderLines (RowId INTEGER PRIMARY KEY AUTOINCREMENT, OrderId TEXT NOT NULL, " +
                        "Item TEXT, Quantity INTEGER NOT NULL DEFAULT 0, Price REAL NOT NULL DEFAULT 0);" +
                        "INSERT INTO Orders (Id, OrderDate, CustomerName) VALUES ('OLD0001', '2026-01-01T10:00:00', 'Legacy');" +
                        "INSERT INTO OrderLines (OrderId, Item, Quantity, Price) VALUES ('OLD0001', 'Large Pizza', 1, 10.0);";
                    cmd.ExecuteNonQuery();
                }
            }

            // Apply migrations -> 0005 adds the Notes column to the existing table.
            DatabaseMigrator.Run(_tempDir);

            var repo = new OrderRepository(_tempDir);
            var loaded = repo.LoadAll();

            Assert.AreEqual(1, loaded.Count);
            Assert.AreEqual("Large Pizza", loaded[0].Lines[0].Item);
            Assert.AreEqual(string.Empty, loaded[0].Lines[0].Notes ?? string.Empty);
        }
    }
}
