using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class DraftRepositoryTests
    {
        private string _tempDir;
        private DraftRepository _repo;

        public TestContext TestContext { get; set; }

        [TestInitialize]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "PizzaExpressDraftTests_" + Guid.NewGuid().ToString("N"));
            DatabaseMigrator.Run(_tempDir);
            _repo = new DraftRepository(_tempDir);
        }

        [TestCleanup]
        public void TearDown()
        {
            SQLiteConnection.ClearAllPools();
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        private static List<CartLine> SampleLines()
        {
            Guid group = Guid.NewGuid();
            return new List<CartLine>
            {
                new CartLine { Kind = "pizza", Name = "Large Pizza", Size = PizzaSize.Large, Crust = CrustType.Cheesy, Toppings = new List<string> { "Ham" }, UnitPrice = 10m, GroupId = group },
                new CartLine { Kind = "topping", Name = "Ham", UnitPrice = 0.75m, GroupId = group },
                new CartLine { Kind = "drink", Name = "Coke", Quantity = 2, UnitPrice = 1.45m, FreeTextNote = "cold" },
            };
        }

        [TestMethod]
        public void Load_NothingSaved_ReturnsNoDraft()
        {
            var load = _repo.Load();

            Assert.IsNull(load.Draft);
            Assert.IsFalse(load.WasRejected);
            Assert.IsNull(load.RejectReason);
        }

        [TestMethod]
        public void Save_ThenLoad_SameLines()
        {
            var lines = SampleLines();
            DateTime before = DateTime.UtcNow;

            _repo.Save(lines);
            var load = new DraftRepository(_tempDir).Load();   // a new process after a crash

            Assert.IsFalse(load.WasRejected);
            Assert.AreEqual(DraftSerializer.Serialize(lines), DraftSerializer.Serialize(load.Draft.Lines));
            Assert.AreEqual(DateTimeKind.Utc, load.Draft.SavedAtUtc.Kind);
            Assert.IsTrue(load.Draft.SavedAtUtc >= before && load.Draft.SavedAtUtc <= DateTime.UtcNow);
            Assert.AreEqual(typeof(DraftRepository).Assembly.GetName().Version.ToString(), load.Draft.AppVersion);
        }

        [TestMethod]
        public void Save_Twice_KeepsOneRow()
        {
            _repo.Save(SampleLines());
            _repo.Save(new[] { new CartLine { Name = "Water", UnitPrice = 1.25m } });

            Assert.AreEqual(1L, Scalar("SELECT COUNT(*) FROM DraftOrder"));
            var lines = _repo.Load().Draft.Lines;
            Assert.AreEqual(1, lines.Count);
            Assert.AreEqual("Water", lines[0].Name);
        }

        [TestMethod]
        public void Save_EmptyCart_RemovesDraft()
        {
            _repo.Save(SampleLines());

            _repo.Save(new List<CartLine>());

            Assert.AreEqual(0L, Scalar("SELECT COUNT(*) FROM DraftOrder"));
            Assert.IsNull(_repo.Load().Draft);
        }

        [TestMethod]
        public void Save_Null_Throws_AndKeepsTheDraft()
        {
            _repo.Save(SampleLines());

            Assert.ThrowsException<ArgumentNullException>(() => _repo.Save(null));

            Assert.IsNotNull(_repo.Load().Draft);
        }

        [TestMethod]
        public void Clear_RemovesDraft()
        {
            _repo.Save(SampleLines());

            _repo.Clear();
            _repo.Clear();   // nothing left to clear is fine

            var load = _repo.Load();
            Assert.IsNull(load.Draft);
            Assert.IsFalse(load.WasRejected);
        }

        [TestMethod]
        public void Load_CorruptRow_MovesAsideAndReportsOnce()
        {
            Execute("INSERT INTO DraftOrder (Id, CartJson, SavedAtUtc, AppVersion) " +
                    "VALUES (1, '{\"Version\":1,\"Lines\":[{', '2026-12-25T01:00:00.0000000Z', '2.83.0.0')");

            var first = _repo.Load();
            var second = _repo.Load();

            Assert.IsNull(first.Draft);
            Assert.IsTrue(first.WasRejected);
            Assert.IsFalse(string.IsNullOrWhiteSpace(first.RejectReason));
            Assert.IsNull(second.Draft);
            Assert.IsFalse(second.WasRejected, "The owner is told once.");
            Assert.AreEqual(0L, Scalar("SELECT COUNT(*) FROM DraftOrder"));
            Assert.AreEqual(1L, Scalar(
                "SELECT COUNT(*) FROM DraftOrderRejected WHERE CartJson = '{\"Version\":1,\"Lines\":[{' AND length(Reason) > 0"));
        }

        [DataTestMethod]
        [DataRow("x'00FF10'", "'2026-12-25T01:00:00.0000000Z'")]
        [DataRow("'{\"Version\":1,\"Lines\":[{\"Quantity\":1,\"UnitPrice\":1}]}'", "'yesterday'")]
        public void Load_UnreadableColumns_MovesAsideInsteadOfThrowing(string cartJson, string savedAt)
        {
            Execute("INSERT INTO DraftOrder (Id, CartJson, SavedAtUtc, AppVersion) VALUES (1, " +
                    cartJson + ", " + savedAt + ", '2.83.0.0')");

            var load = _repo.Load();

            Assert.IsNull(load.Draft);
            Assert.IsTrue(load.WasRejected);
            Assert.AreEqual(1L, Scalar("SELECT COUNT(*) FROM DraftOrderRejected"));
            Assert.IsFalse(_repo.Load().WasRejected);
        }

        [TestMethod]
        public void Save_OneHundredChanges_UnderBudget()
        {
            var lines = SampleLines();
            var watch = Stopwatch.StartNew();

            for (int i = 1; i <= 100; i++)
            {
                lines[2].Quantity = i;
                _repo.Save(lines);
            }

            watch.Stop();
            TestContext.WriteLine("100 draft saves: " + watch.ElapsedMilliseconds + " ms");
            Assert.AreEqual(100, _repo.Load().Draft.Lines[2].Quantity);
            Assert.IsTrue(watch.ElapsedMilliseconds < 2000, "100 saves took " + watch.ElapsedMilliseconds + " ms");
        }

        private void Execute(string sql)
        {
            using (var conn = Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.ExecuteNonQuery();
            }
        }

        private long Scalar(string sql)
        {
            using (var conn = Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                return (long)cmd.ExecuteScalar();
            }
        }

        private SQLiteConnection Open()
        {
            var conn = new SQLiteConnection($"Data Source={Path.Combine(_tempDir, "orders.db")};Version=3;");
            conn.Open();
            return conn;
        }
    }
}
