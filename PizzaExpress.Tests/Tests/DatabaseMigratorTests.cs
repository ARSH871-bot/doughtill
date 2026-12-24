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
        public void Run_FreshDatabase_HasStatusAuditColumnsAndShopSettings()
        {
            DatabaseMigrator.Run(_tempDir);

            Assert.IsTrue(OrdersHasColumn("StatusReason"));
            Assert.IsTrue(OrdersHasColumn("StatusChangedAt"));
            var settings = new SettingsRepository(_tempDir);
            Assert.AreEqual("Pizza Express New Zealand", settings.Get("ShopName"));
            Assert.AreEqual(string.Empty, settings.Get("GstNumber"));
            Assert.AreEqual(string.Empty, settings.Get("ShopAddress"));
            Assert.AreEqual(string.Empty, settings.Get("ShopPhone"));
        }

        [TestMethod]
        public void Run_Pre0006Database_AddsStatusAuditColumnsAndShopSettings()
        {
            string cs = $"Data Source={Path.Combine(_tempDir, "orders.db")};Version=3;DateTimeFormat=ISO8601;";
            using (var conn = new SQLiteConnection(cs))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    // A v2.79-shaped Orders table (no StatusReason/StatusChangedAt) with a legacy voided order.
                    cmd.CommandText =
                        "CREATE TABLE Orders (Id TEXT PRIMARY KEY NOT NULL, OrderDate TEXT NOT NULL, CustomerName TEXT, " +
                        "Address TEXT, City TEXT, Region TEXT, PostalCode TEXT, PaymentMethod TEXT, " +
                        "Subtotal REAL NOT NULL DEFAULT 0, Tax REAL NOT NULL DEFAULT 0, Total REAL NOT NULL DEFAULT 0, " +
                        "Status TEXT NOT NULL DEFAULT 'Active', Discount REAL NOT NULL DEFAULT 0, DiscountDescription TEXT, " +
                        "PaymentReference TEXT);" +
                        "INSERT INTO Orders (Id, OrderDate, CustomerName, Status) VALUES ('OLDVOID1', '2026-01-01T10:00:00', 'Legacy', 'Voided');";
                    cmd.ExecuteNonQuery();
                }
            }

            DatabaseMigrator.Run(_tempDir);
            DatabaseMigrator.Run(_tempDir);   // idempotent

            Assert.IsTrue(OrdersHasColumn("StatusReason"));
            Assert.IsTrue(OrdersHasColumn("StatusChangedAt"));
            var legacy = new OrderRepository(_tempDir).LoadAll();
            Assert.AreEqual(1, legacy.Count);
            Assert.AreEqual("Voided", legacy[0].Status);
            Assert.IsNull(legacy[0].StatusReason, "Old voids have no recorded reason.");
            Assert.AreEqual("Pizza Express New Zealand", new SettingsRepository(_tempDir).Get("ShopName"));
        }

        [TestMethod]
        public void Run_FreshDatabase_HasCashUpsTableAndCashFloat()
        {
            DatabaseMigrator.Run(_tempDir);
            DatabaseMigrator.Run(_tempDir);   // idempotent

            string cs = $"Data Source={Path.Combine(_tempDir, "orders.db")};Version=3;";
            using (var conn = new SQLiteConnection(cs))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'CashUps'";
                    Assert.AreEqual(1L, (long)cmd.ExecuteScalar());
                }
            }
            Assert.AreEqual("0.00", new SettingsRepository(_tempDir).Get("CashFloat"));
        }

        [TestMethod]
        public void Migration0008_FreshDatabase()
        {
            DatabaseMigrator.Run(_tempDir);
            DatabaseMigrator.Run(_tempDir);   // idempotent

            CollectionAssert.AreEqual(
                new[] { "Id", "CartJson", "SavedAtUtc", "AppVersion" }, Columns("DraftOrder"));
            CollectionAssert.AreEqual(
                new[] { "Id", "CartJson", "Reason", "RejectedAtUtc" }, Columns("DraftOrderRejected"));
            Assert.AreEqual(1L, Scalar("SELECT COUNT(*) FROM SchemaHistory WHERE Script = '0008_AddDraftOrder'"));
            Assert.ThrowsException<SQLiteException>(() => Execute(
                "INSERT INTO DraftOrder (Id, CartJson, SavedAtUtc, AppVersion) VALUES (2, '{}', 'x', 'x')"),
                "Only one draft row is allowed.");
        }

        [TestMethod]
        public void Migration0008_UpgradeFrom0007_KeepsData()
        {
            // A v2.82 database: everything up to 0007, with an order and a cash count in it.
            DatabaseMigrator.Run(_tempDir);
            Execute("DROP TABLE IF EXISTS DraftOrder; DROP TABLE IF EXISTS DraftOrderRejected; " +
                    "DELETE FROM SchemaHistory WHERE Script = '0008_AddDraftOrder';");
            Execute("INSERT INTO Orders (Id, OrderDate, CustomerName, Total) VALUES ('KEEP0001', '2026-12-01T10:00:00', 'Kept', 12.5); " +
                    "INSERT INTO OrderLines (OrderId, Item, Quantity, Price) VALUES ('KEEP0001', 'Large Pizza', 1, 10.0); " +
                    "INSERT INTO CashUps (Day, ClosedAt) VALUES ('2026-12-01', '2026-12-01 22:00:00'); " +
                    "INSERT OR REPLACE INTO Settings (Key, Value) VALUES ('CashFloat', '150.00');");

            DatabaseMigrator.Run(_tempDir);

            Assert.AreEqual(4, Columns("DraftOrder").Length);
            Assert.AreEqual(4, Columns("DraftOrderRejected").Length);
            var orders = new OrderRepository(_tempDir).LoadAll();
            Assert.AreEqual(1, orders.Count);
            Assert.AreEqual("Kept", orders[0].CustomerName);
            Assert.AreEqual("Large Pizza", orders[0].Lines[0].Item);
            Assert.AreEqual(1L, Scalar("SELECT COUNT(*) FROM CashUps"));
            Assert.AreEqual("150.00", new SettingsRepository(_tempDir).Get("CashFloat"));
        }

        private SQLiteConnection OpenDatabase()
        {
            var conn = new SQLiteConnection($"Data Source={Path.Combine(_tempDir, "orders.db")};Version=3;");
            conn.Open();
            return conn;
        }

        private void Execute(string sql)
        {
            using (var conn = OpenDatabase())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.ExecuteNonQuery();
            }
        }

        private long Scalar(string sql)
        {
            using (var conn = OpenDatabase())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                return (long)cmd.ExecuteScalar();
            }
        }

        private string[] Columns(string table)
        {
            var names = new System.Collections.Generic.List<string>();
            using (var conn = OpenDatabase())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = cmd.ExecuteReader())
                    while (reader.Read())
                        names.Add((string)reader["name"]);
            }
            return names.ToArray();
        }

        private bool OrdersHasColumn(string column)
        {
            string cs = $"Data Source={Path.Combine(_tempDir, "orders.db")};Version=3;";
            using (var conn = new SQLiteConnection(cs))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "PRAGMA table_info(Orders)";
                    using (var reader = cmd.ExecuteReader())
                        while (reader.Read())
                            if (string.Equals(reader["name"] as string, column, StringComparison.OrdinalIgnoreCase))
                                return true;
                }
            }
            return false;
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
