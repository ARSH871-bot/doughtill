using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using Dapper;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>SQLite-backed store for the single unfinished order (migration 0008).</summary>
    public sealed class DraftRepository : IDraftRepository
    {
        private readonly string _connectionString;

        public DraftRepository(string dataDirectory)
        {
            _connectionString = $"Data Source={Path.Combine(dataDirectory, "orders.db")};Version=3;";
        }

        public DraftLoad Load()
        {
            using (var conn = Open())
            {
                // CAST: a damaged row can hold any type, and reading it must not throw.
                var row = conn.Query<Row>(
                    "SELECT CAST(CartJson AS TEXT) AS CartJson, CAST(SavedAtUtc AS TEXT) AS SavedAtUtc, " +
                    "CAST(AppVersion AS TEXT) AS AppVersion FROM DraftOrder WHERE Id = 1").FirstOrDefault();

                if (row == null) return new DraftLoad();

                string reason;
                List<CartLine> lines;
                DateTime savedAt = default(DateTime);
                if (DraftSerializer.TryDeserialize(row.CartJson, out lines, out reason)
                    && !DateTime.TryParseExact(row.SavedAtUtc, "o", CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind, out savedAt))
                {
                    reason = "The saved order is damaged: its date cannot be read.";
                }

                if (reason != null)
                {
                    MoveAside(conn, reason);
                    return new DraftLoad { WasRejected = true, RejectReason = reason };
                }

                if (lines.Count == 0)   // an empty cart means no draft
                {
                    Delete(conn);
                    return new DraftLoad();
                }

                return new DraftLoad
                {
                    Draft = new DraftOrder { Lines = lines, SavedAtUtc = savedAt, AppVersion = row.AppVersion },
                };
            }
        }

        public void Save(IReadOnlyList<CartLine> lines)
        {
            if (lines == null) throw new ArgumentNullException("lines");
            if (lines.Count == 0)
            {
                Clear();
                return;
            }

            using (var conn = Open())
            {
                conn.Execute(
                    "INSERT OR REPLACE INTO DraftOrder (Id, CartJson, SavedAtUtc, AppVersion) " +
                    "VALUES (1, @CartJson, @SavedAtUtc, @AppVersion)",
                    new
                    {
                        CartJson   = DraftSerializer.Serialize(lines),
                        SavedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                        AppVersion = typeof(DraftRepository).Assembly.GetName().Version.ToString(),
                    });
            }
        }

        public void Clear()
        {
            using (var conn = Open())
                Delete(conn);
        }

        private static void Delete(SQLiteConnection conn, SQLiteTransaction transaction = null)
            => conn.Execute("DELETE FROM DraftOrder", transaction: transaction);

        private static void MoveAside(SQLiteConnection conn, string reason)
        {
            using (var transaction = conn.BeginTransaction())
            {
                conn.Execute(
                    "INSERT INTO DraftOrderRejected (CartJson, Reason, RejectedAtUtc) " +
                    "SELECT CartJson, @Reason, @RejectedAtUtc FROM DraftOrder WHERE Id = 1",
                    new { Reason = reason, RejectedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) },
                    transaction);
                Delete(conn, transaction);
                transaction.Commit();
            }
        }

        private SQLiteConnection Open()
        {
            var conn = new SQLiteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        private sealed class Row
        {
            public string CartJson   { get; set; }
            public string SavedAtUtc { get; set; }
            public string AppVersion { get; set; }
        }
    }
}
