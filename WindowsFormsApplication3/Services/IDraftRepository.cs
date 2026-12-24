using System.Collections.Generic;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>Store for the single unfinished order.</summary>
    public interface IDraftRepository
    {
        /// <summary>
        /// Reads the draft. A draft that cannot be read is moved to the rejected table and
        /// reported by this call only.
        /// </summary>
        DraftLoad Load();

        /// <summary>Replaces the draft with these cart lines; an empty cart removes it.</summary>
        void Save(IReadOnlyList<CartLine> lines);

        /// <summary>Removes the draft, if any.</summary>
        void Clear();
    }
}
