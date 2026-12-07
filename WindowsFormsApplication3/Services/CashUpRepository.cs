using System;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using Dapper;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>SQLite-backed store for end-of-day cash counts.</summary>
    public sealed class CashUpRepository : ICashUpRepository
    {
        private const string DayFormat  = "yyyy-MM-dd";
        private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

        private readonly string _connectionString;

        public CashUpRepository(string dataDirectory)
        {
            _connectionString = $"Data Source={Path.Combine(dataDirectory, "orders.db")};Version=3;";
        }

        public void Save(CashUp cashUp)
        {
            if (cashUp == null) throw new ArgumentNullException("cashUp");

            using (var conn = Open())
            {
                conn.Execute(@"
                    INSERT INTO CashUps (Day, OpeningFloat, CashSales, ExpectedCash, CountedCash, Variance, Note, ClosedAt)
                    VALUES (@Day, @OpeningFloat, @CashSales, @ExpectedCash, @CountedCash, @Variance, @Note, @ClosedAt)",
                    new
                    {
                        Day          = cashUp.Day.ToString(DayFormat, CultureInfo.InvariantCulture),
                        cashUp.OpeningFloat,
                        cashUp.CashSales,
                        cashUp.ExpectedCash,
                        cashUp.CountedCash,
                        cashUp.Variance,
                        Note         = string.IsNullOrWhiteSpace(cashUp.Note) ? null : cashUp.Note.Trim(),
                        ClosedAt     = cashUp.ClosedAt.ToString(TimeFormat, CultureInfo.InvariantCulture),
                    });
            }
        }

        public CashUp GetLatestForDay(DateTime day)
        {
            using (var conn = Open())
            {
                var row = conn.Query<Row>(
                    "SELECT Day, OpeningFloat, CashSales, CountedCash, Note, ClosedAt FROM CashUps " +
                    "WHERE Day = @Day ORDER BY ClosedAt DESC, Id DESC LIMIT 1",
                    new { Day = day.ToString(DayFormat, CultureInfo.InvariantCulture) }).FirstOrDefault();

                if (row == null) return null;
                return new CashUp
                {
                    Day          = DateTime.ParseExact(row.Day, DayFormat, CultureInfo.InvariantCulture),
                    OpeningFloat = MoneyTruthService.RoundMoney((decimal)row.OpeningFloat),
                    CashSales    = MoneyTruthService.RoundMoney((decimal)row.CashSales),
                    CountedCash  = MoneyTruthService.RoundMoney((decimal)row.CountedCash),
                    Note         = row.Note,
                    ClosedAt     = DateTime.ParseExact(row.ClosedAt, TimeFormat, CultureInfo.InvariantCulture),
                };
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
            public string Day          { get; set; }
            public double OpeningFloat { get; set; }
            public double CashSales    { get; set; }
            public double CountedCash  { get; set; }
            public string Note         { get; set; }
            public string ClosedAt     { get; set; }
        }
    }
}
