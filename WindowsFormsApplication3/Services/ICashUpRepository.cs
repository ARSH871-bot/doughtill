using System;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>Stores end-of-day cash counts (table CashUps, migration 0007).</summary>
    public interface ICashUpRepository
    {
        /// <summary>Saves a cash count; several per day are allowed, the latest wins on reload.</summary>
        void Save(CashUp cashUp);

        /// <summary>The most recently closed cash count for <paramref name="day"/>, or null.</summary>
        CashUp GetLatestForDay(DateTime day);
    }
}
