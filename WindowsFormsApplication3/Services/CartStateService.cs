using System;
using System.Collections.Generic;
using System.Linq;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    public sealed class CartStateService : ICartStateService
    {
        private readonly IMoneyTruthService _money;
        private readonly List<CartLine>     _lines = new List<CartLine>();

        public CartStateService(IMoneyTruthService money)
        {
            _money = money ?? throw new ArgumentNullException("money");
        }

        public CartStateService() : this(new MoneyTruthService()) { }

        public IReadOnlyList<CartLine> Lines          => _lines.AsReadOnly();
        public Guid?                   SelectedLineId { get; set; }
        public CartEditSession         CurrentEdit    { get; private set; }

        private const string PizzaKind = "pizza";

        public IReadOnlyList<CartLine> GetGroupLines(Guid groupId)
            => _lines.Where(l => l.GroupId == groupId).ToList();

        private CartLine BaseLineOfGroup(Guid groupId)
            => _lines.FirstOrDefault(l => l.GroupId == groupId && l.Kind == PizzaKind);

        public void RemoveGroup(Guid groupId)
        {
            int removed = _lines.RemoveAll(l => l.GroupId == groupId);
            if (removed == 0) return;
            if (SelectedLineId.HasValue && !_lines.Any(l => l.Id == SelectedLineId.Value))
                SelectedLineId = null;
            OnMutated();
        }

        public void DuplicateGroup(Guid groupId)
        {
            var members = _lines.Where(l => l.GroupId == groupId).ToList();
            if (members.Count == 0) return;
            var newGroupId = Guid.NewGuid();
            foreach (var src in members)
            {
                var dup       = CloneLine(src);
                dup.Id        = Guid.NewGuid();
                dup.GroupId   = newGroupId;
                dup.IsEditing = false;
                _lines.Add(dup);
            }
            OnMutated();
        }

        public void IncrementGroup(Guid groupId)
        {
            var baseLine = BaseLineOfGroup(groupId);
            if (baseLine == null) return;
            int newQty = baseLine.Quantity + 1;
            foreach (var member in _lines.Where(l => l.GroupId == groupId))
                member.Quantity = newQty;
            OnMutated();
        }

        public void DecrementGroup(Guid groupId)
        {
            var baseLine = BaseLineOfGroup(groupId);
            if (baseLine == null || baseLine.Quantity <= 1) return;
            int newQty = baseLine.Quantity - 1;
            foreach (var member in _lines.Where(l => l.GroupId == groupId))
                member.Quantity = newQty;
            OnMutated();
        }

        public void IncrementLineOrGroup(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            if (line.GroupId.HasValue) IncrementGroup(line.GroupId.Value);
            else                       Increment(lineId);
        }

        public void DecrementLineOrGroup(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            if (line.GroupId.HasValue) DecrementGroup(line.GroupId.Value);
            else                       Decrement(lineId);
        }

        public void DuplicateLineOrGroup(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            if (line.GroupId.HasValue) DuplicateGroup(line.GroupId.Value);
            else                       DuplicateLine(lineId);
        }

        public void RemoveLineOrGroup(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;   // unknown id is a no-op (do not raise Mutated)
            if (line.GroupId.HasValue) RemoveGroup(line.GroupId.Value);
            else                       RemoveLine(lineId);
        }

        public bool CanDecrementLineOrGroup(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return false;
            if (line.GroupId.HasValue)
            {
                var baseLine = BaseLineOfGroup(line.GroupId.Value);
                return baseLine != null && baseLine.Quantity > 1;
            }
            return line.Quantity > 1;
        }

        public event EventHandler Mutated;

        private void OnMutated() => Mutated?.Invoke(this, EventArgs.Empty);

        public Guid AddLine(CartLine line)
        {
            if (line == null) throw new ArgumentNullException("line");
            if (line.Id == Guid.Empty) line.Id = Guid.NewGuid();
            _lines.Add(line);
            OnMutated();
            return line.Id;
        }

        public void RemoveLine(Guid lineId)
        {
            _lines.RemoveAll(l => l.Id == lineId);
            if (SelectedLineId == lineId) SelectedLineId = null;
            OnMutated();
        }

        public void DuplicateLine(Guid lineId)
        {
            var src = _lines.FirstOrDefault(l => l.Id == lineId);
            if (src == null) return;
            var dup = new CartLine
            {
                Id           = Guid.NewGuid(),
                Kind         = src.Kind,
                Name         = src.Name,
                Size         = src.Size,
                Crust        = src.Crust,
                Toppings     = new List<string>(src.Toppings),
                Quantity     = src.Quantity,
                UnitPrice    = src.UnitPrice,
                NoteChips    = new List<string>(src.NoteChips),
                FreeTextNote = src.FreeTextNote,
            };
            _lines.Add(dup);
            OnMutated();
        }

        public void Clear()
        {
            _lines.Clear();
            CurrentEdit    = null;
            SelectedLineId = null;
            OnMutated();
        }

        public void Increment(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            line.Quantity++;
            OnMutated();
        }

        public void Decrement(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null || line.Quantity <= 1) return;
            line.Quantity--;
            OnMutated();
        }

        public void BeginEdit(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            var original = CloneLine(line);
            line.IsEditing = true;
            var draft    = CloneLine(line);
            CurrentEdit  = new CartEditSession
            {
                LineId            = lineId,
                Original          = original,
                Draft             = draft,
                OriginalLineTotal = line.LineTotal,
                DraftLineTotal    = line.LineTotal,
                PriceDifference   = 0m,
            };
            OnMutated();
        }

        public CartEditSession SaveEdit(CartLine editedLine)
        {
            if (CurrentEdit == null || editedLine == null) return null;
            var idx = _lines.FindIndex(l => l.Id == CurrentEdit.LineId);
            if (idx < 0) { CurrentEdit = null; return null; }

            var saved        = CloneLine(editedLine);
            saved.Id         = CurrentEdit.LineId; // preserve stable ID
            saved.IsEditing  = false;
            _lines[idx]      = saved;

            CurrentEdit.Draft           = CloneLine(saved);
            CurrentEdit.DraftLineTotal  = saved.LineTotal;
            CurrentEdit.PriceDifference = saved.LineTotal - CurrentEdit.OriginalLineTotal;

            var completed = CurrentEdit;
            CurrentEdit   = null;
            OnMutated();
            return completed;
        }

        public void CancelEdit()
        {
            if (CurrentEdit != null)
            {
                var line = _lines.FirstOrDefault(l => l.Id == CurrentEdit.LineId);
                if (line != null) line.IsEditing = false;
                CurrentEdit = null;
                OnMutated();
            }
        }

        public void ToggleNoteChip(Guid lineId, string chip)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null || string.IsNullOrEmpty(chip)) return;
            if (line.NoteChips.Contains(chip))
                line.NoteChips.Remove(chip);
            else
                line.NoteChips.Add(chip);
            OnMutated();
        }

        public void SetNoteChips(Guid lineId, IEnumerable<string> chips)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            line.NoteChips = (chips ?? Enumerable.Empty<string>())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .ToList();
            OnMutated();
        }

        public void SetFreeTextNote(Guid lineId, string note)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            line.FreeTextNote = note ?? string.Empty;
            OnMutated();
        }

        public OrderTotals GetTotals(string promoCode = null)
        {
            decimal subtotal     = _lines.Sum(l => l.LineTotal);
            decimal discountRate = 0m;
            if (!string.IsNullOrWhiteSpace(promoCode))
            {
                string key = promoCode.Trim().ToUpperInvariant();
                AppConfig.PromoCodes.TryGetValue(key, out discountRate);
            }
            decimal discountAmount = MoneyTruthService.RoundMoney(subtotal * discountRate);
            return _money.Calculate(subtotal, discountAmount);
        }

        private static CartLine CloneLine(CartLine src) => new CartLine
        {
            Id           = src.Id,
            Kind         = src.Kind,
            Name         = src.Name,
            Size         = src.Size,
            Crust        = src.Crust,
            Toppings     = new List<string>(src.Toppings),
            Quantity     = src.Quantity,
            UnitPrice    = src.UnitPrice,
            NoteChips    = new List<string>(src.NoteChips),
            FreeTextNote = src.FreeTextNote,
            IsEditing    = src.IsEditing,
            GroupId      = src.GroupId,
        };
    }
}
