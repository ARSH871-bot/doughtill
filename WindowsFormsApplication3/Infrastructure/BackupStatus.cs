using System;

namespace WindowsFormsApplication3.Infrastructure
{
    /// <summary>
    /// The automatic-backup picture shown to the owner (Settings and the main status bar).
    /// Stale means there is no backup, or the newest one is older than yesterday.
    /// </summary>
    public sealed class BackupStatus
    {
        internal BackupStatus(DateTime? lastBackupDate, int count, string folder, DateTime today)
        {
            LastBackupDate = lastBackupDate;
            Count          = count;
            Folder         = folder;
            IsStale        = !lastBackupDate.HasValue || lastBackupDate.Value.Date < today.Date.AddDays(-1);
        }

        public DateTime? LastBackupDate { get; }
        public int       Count          { get; }
        public string    Folder         { get; }
        public bool      IsStale        { get; }

        /// <summary>One plain line, e.g. "Last backup: today - 7 kept" or "WARNING: last backup 3 days ago - 1 kept".</summary>
        public string Describe(DateTime today)
        {
            if (!LastBackupDate.HasValue)
                return "WARNING: no backups yet - one is made each day the app starts";

            int days = Math.Max(0, (int)(today.Date - LastBackupDate.Value.Date).TotalDays);
            string when = days == 0 ? "today" : days == 1 ? "yesterday" : days + " days ago";
            return IsStale
                ? $"WARNING: last backup {when} - {Count} kept"
                : $"Last backup: {when} - {Count} kept";
        }
    }
}
