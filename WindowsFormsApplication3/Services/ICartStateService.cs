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

        /// <summary>
        /// Adds a line, or merges it into an existing standalone line (no GroupId) with the same
        /// Kind, Name and UnitPrice when neither has notes. Returns the surviving line's id.
        /// </summary>
        Guid             AddOrMergeLine(CartLine line);
        void             RemoveLine(Guid lineId);
        void             DuplicateLine(Guid lineId);
        void             Clear();

        /// <summary>
        /// Adds saved lines (an unfinished order) keeping their Ids and GroupIds, and raises
        /// Mutated once. A line whose Id is already in the cart is skipped.
        /// </summary>
        void             RestoreLines(IEnumerable<CartLine> lines);
        void             Increment(Guid lineId);
        void             Decrement(Guid lineId);

        IReadOnlyList<CartLine> GetGroupLines(Guid groupId);
        void             RemoveGroup(Guid groupId);
        void             DuplicateGroup(Guid groupId);
        void             IncrementGroup(Guid groupId);
        void             DecrementGroup(Guid groupId);

        void             IncrementLineOrGroup(Guid lineId);
        void             DecrementLineOrGroup(Guid lineId);
        void             DuplicateLineOrGroup(Guid lineId);
        void             RemoveLineOrGroup(Guid lineId);
        bool             CanDecrementLineOrGroup(Guid lineId);

        /// <summary>The pizza a group represents (from its base line), or null if it is not a pizza.</summary>
        PizzaChoice      GetPizzaChoice(Guid groupId);

        /// <summary>Sum of the group's line totals (excluding GST).</summary>
        decimal          GroupTotal(Guid groupId);

        /// <summary>
        /// Replaces a whole pizza in place: same position and GroupId, the base line keeps its
        /// id and notes, toppings still present keep theirs, removed toppings drop theirs.
        /// Returns false and changes nothing when the group does not exist.
        /// </summary>
        bool             ReplaceGroup(Guid groupId, IReadOnlyList<CartLine> newLines);

        void             BeginEdit(Guid lineId);
        CartEditSession  SaveEdit(CartLine editedLine);
        void             CancelEdit();

        void             ToggleNoteChip(Guid lineId, string chip);
        void             SetNoteChips(Guid lineId, IEnumerable<string> chips);
        void             SetFreeTextNote(Guid lineId, string note);

        /// <summary>
        /// Computes totals via MoneyTruthService. If promoCode is not null/empty but is not
        /// a recognised code, no discount is applied and full-price totals are returned silently.
        /// Callers should validate the code via PromoEngine before passing it here if an error
        /// message is required.
        /// </summary>
        OrderTotals      GetTotals(string promoCode = null);

        event EventHandler Mutated;
    }
}
