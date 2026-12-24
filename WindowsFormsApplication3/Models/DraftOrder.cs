using System;
using System.Collections.Generic;

namespace WindowsFormsApplication3.Models
{
    /// <summary>
    /// The unfinished order kept so it survives a crash. Only the cart: never customer details,
    /// payment method, amounts, references or promo codes.
    /// </summary>
    public sealed class DraftOrder
    {
        public IReadOnlyList<CartLine> Lines      { get; set; } = new List<CartLine>();
        public DateTime                SavedAtUtc { get; set; }
        public string                  AppVersion { get; set; } = string.Empty;
    }

    /// <summary>Result of reading the draft store.</summary>
    public sealed class DraftLoad
    {
        /// <summary>The saved draft, or null when there is none (or it could not be read).</summary>
        public DraftOrder Draft        { get; set; }

        /// <summary>True the one time an unreadable draft is moved aside.</summary>
        public bool       WasRejected  { get; set; }

        public string     RejectReason { get; set; }
    }
}
