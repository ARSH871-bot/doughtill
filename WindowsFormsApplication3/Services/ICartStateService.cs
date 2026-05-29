using System;
using System.Collections.Generic;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    public interface ICartStateService
    {
        IReadOnlyList<CartLine> Lines          { get; }
        Guid?                   SelectedLineId { get; set; }
        CartEditSession         CurrentEdit    { get; }

        Guid             AddLine(CartLine line);
        void             RemoveLine(Guid lineId);
        void             DuplicateLine(Guid lineId);
        void             Clear();
        void             Increment(Guid lineId);
        void             Decrement(Guid lineId);

        void             BeginEdit(Guid lineId);
        CartEditSession  SaveEdit(CartLine editedLine);
        void             CancelEdit();

        void             ToggleNoteChip(Guid lineId, string chip);
        void             SetFreeTextNote(Guid lineId, string note);

        OrderTotals      GetTotals(string promoCode = null);

        event EventHandler Mutated;
    }
}
