using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class CartStateServiceTests
    {
        private static CartLine MakeLine(string name = "Large Pizza", decimal unit = 10.00m, int qty = 1)
            => new CartLine { Kind = "pizza", Name = name, UnitPrice = unit, Quantity = qty };

        // ── v2.79: AddOrMergeLine (repeat drinks/sides merge) ──────────────────

        private static CartLine Drink(string name, int qty, decimal unit = 1.45m)
            => new CartLine { Kind = "drink", Name = name, Quantity = qty, UnitPrice = unit };

        [TestMethod]
        public void AddOrMergeLine_SameStandaloneDrink_AddsQuantity()
        {
            var svc = new CartStateService();
            Guid first = svc.AddOrMergeLine(Drink("Coke - Can", 2));

            Guid second = svc.AddOrMergeLine(Drink("Coke - Can", 1));

            Assert.AreEqual(first, second, "The repeat drink merges into the existing line.");
            Assert.AreEqual(1, svc.Lines.Count);
            Assert.AreEqual(3, svc.Lines[0].Quantity);
        }

        [TestMethod]
        public void AddOrMergeLine_ExistingHasNotes_AddsNewLine()
        {
            var svc = new CartStateService();
            Guid noted = svc.AddOrMergeLine(Drink("Coke - Can", 1));
            svc.SetFreeTextNote(noted, "no ice");

            svc.AddOrMergeLine(Drink("Coke - Can", 1));

            Assert.AreEqual(2, svc.Lines.Count, "A noted line keeps its own quantity and note.");
            Assert.AreEqual(1, svc.Lines[0].Quantity);
        }

        [TestMethod]
        public void AddOrMergeLine_DifferentPrice_AddsNewLine()
        {
            var svc = new CartStateService();
            svc.AddOrMergeLine(Drink("Coke - Can", 1, 1.45m));

            svc.AddOrMergeLine(Drink("Coke - Can", 1, 1.95m));

            Assert.AreEqual(2, svc.Lines.Count);
        }

        [TestMethod]
        public void AddOrMergeLine_GroupedLine_NeverMerges()
        {
            var svc = new CartStateService();
            var g = Guid.NewGuid();
            svc.AddLine(new CartLine { Kind = "pizza", Name = "Normal Crust Large Pizza", Quantity = 1, UnitPrice = 10m, GroupId = g });

            svc.AddOrMergeLine(new CartLine { Kind = "pizza", Name = "Normal Crust Large Pizza", Quantity = 1, UnitPrice = 10m, GroupId = Guid.NewGuid() });

            Assert.AreEqual(2, svc.Lines.Count, "Pizzas stay separate groups.");
        }

        [TestMethod]
        public void AddOrMergeLine_RaisesMutatedOnce()
        {
            var svc = new CartStateService();
            svc.AddOrMergeLine(Drink("Sprite - Can", 1));
            int events = 0;
            svc.Mutated += (s, e) => events++;

            svc.AddOrMergeLine(Drink("Sprite - Can", 2));

            Assert.AreEqual(1, events);
        }

        // ── v2.78: whole-pizza operations (edit pizza) ─────────────────────────

        private static readonly PizzaGroupBuilder Pizzas = new PizzaGroupBuilder(new CartService());

        private static PizzaChoice Choice(PizzaSize size, CrustType crust, int qty, params string[] toppings)
            => new PizzaChoice { Size = size, Crust = crust, Quantity = qty, Toppings = toppings };

        private static Guid AddPizza(CartStateService svc, PizzaChoice choice)
        {
            var groupId = Guid.NewGuid();
            foreach (var line in Pizzas.Build(choice, groupId)) svc.AddLine(line);
            return groupId;
        }

        [TestMethod]
        public void GetPizzaChoice_ReturnsBaseLineChoice()
        {
            var svc = new CartStateService();
            var g = AddPizza(svc, Choice(PizzaSize.Medium, CrustType.Sausage, 3, "Ham", "Bacon"));

            var choice = svc.GetPizzaChoice(g);

            Assert.AreEqual(PizzaSize.Medium, choice.Size);
            Assert.AreEqual(CrustType.Sausage, choice.Crust);
            Assert.AreEqual(3, choice.Quantity);
            CollectionAssert.AreEqual(new[] { "Ham", "Bacon" }, choice.Toppings.ToArray());
        }

        [TestMethod]
        public void GetPizzaChoice_UnknownGroup_ReturnsNull()
            => Assert.IsNull(new CartStateService().GetPizzaChoice(Guid.NewGuid()));

        [TestMethod]
        public void GroupTotal_SumsGroupLines()
        {
            var svc = new CartStateService();
            svc.AddLine(new CartLine { Kind = "drink", Name = "Coke - Can", Quantity = 2, UnitPrice = 1.45m });
            var g = AddPizza(svc, Choice(PizzaSize.Large, CrustType.Normal, 2, "Pepperoni"));

            Assert.AreEqual(21.50m, svc.GroupTotal(g));
        }

        [TestMethod]
        public void ReplaceGroup_KeepsPositionGroupIdAndBaseId()
        {
            var svc = new CartStateService();
            svc.AddLine(new CartLine { Kind = "drink", Name = "Coke - Can", Quantity = 1, UnitPrice = 1.45m });
            var g = AddPizza(svc, Choice(PizzaSize.Large, CrustType.Normal, 1, "Ham"));
            svc.AddLine(new CartLine { Kind = "side", Name = "Poutine", Quantity = 1, UnitPrice = 3m });
            Guid oldBaseId = svc.Lines[1].Id;

            bool replaced = svc.ReplaceGroup(g, Pizzas.Build(Choice(PizzaSize.Small, CrustType.Cheesy, 2), Guid.NewGuid()));

            Assert.IsTrue(replaced);
            Assert.AreEqual(3, svc.Lines.Count, "drink + new base (no toppings) + side");
            Assert.AreEqual("Cheesy Crust Small Pizza", svc.Lines[1].Name, "The edited pizza stays where it was.");
            Assert.AreEqual(oldBaseId, svc.Lines[1].Id, "The base line keeps its identity.");
            Assert.AreEqual(g, svc.Lines[1].GroupId, "The pizza keeps its group.");
            Assert.AreEqual("Poutine", svc.Lines[2].Name);
        }

        [TestMethod]
        public void ReplaceGroup_KeepsBaseNotesAndRemainingToppingNotes_DropsRemovedToppingNotes()
        {
            var svc = new CartStateService();
            var g = AddPizza(svc, Choice(PizzaSize.Large, CrustType.Normal, 1, "Ham", "Bacon"));
            svc.SetNoteChips(svc.Lines[0].Id, new[] { "Well done" });
            svc.SetFreeTextNote(svc.Lines[0].Id, "ring bell");
            svc.SetFreeTextNote(svc.Lines[1].Id, "lots of ham");      // Ham stays
            svc.SetFreeTextNote(svc.Lines[2].Id, "crispy bacon");     // Bacon removed

            svc.ReplaceGroup(g, Pizzas.Build(Choice(PizzaSize.Large, CrustType.Normal, 1, "Ham", "Mushroom"), g));

            CollectionAssert.AreEqual(new[] { "Well done" }, svc.Lines[0].NoteChips.ToArray());
            Assert.AreEqual("ring bell", svc.Lines[0].FreeTextNote);
            Assert.AreEqual("lots of ham", svc.Lines.Single(l => l.Name == "  Ham Toppings").FreeTextNote);
            Assert.AreEqual(string.Empty, svc.Lines.Single(l => l.Name == "  Mushroom Toppings").FreeTextNote);
            Assert.IsFalse(svc.Lines.Any(l => l.FreeTextNote == "crispy bacon"), "A removed topping's note goes with it.");
        }

        [TestMethod]
        public void ReplaceGroup_DuplicatedPizza_OtherCopyUntouched()
        {
            var svc = new CartStateService();
            var g = AddPizza(svc, Choice(PizzaSize.Large, CrustType.Normal, 1, "Ham"));
            svc.DuplicateGroup(g);
            Guid copy = svc.Lines.Select(l => l.GroupId.Value).First(id => id != g);

            svc.ReplaceGroup(g, Pizzas.Build(Choice(PizzaSize.Small, CrustType.Normal, 1), g));

            var copyLines = svc.GetGroupLines(copy);
            Assert.AreEqual(2, copyLines.Count, "The duplicate keeps its base and topping.");
            Assert.AreEqual("Normal Crust Large Pizza", copyLines[0].Name);
        }

        [TestMethod]
        public void ReplaceGroup_AllToppingsRemoved_LeavesNoOrphans()
        {
            var svc = new CartStateService();
            var g = AddPizza(svc, Choice(PizzaSize.Large, CrustType.Normal, 2, "Ham", "Bacon", "Spinach"));

            svc.ReplaceGroup(g, Pizzas.Build(Choice(PizzaSize.Large, CrustType.Normal, 2), g));

            Assert.AreEqual(1, svc.Lines.Count);
            Assert.IsFalse(svc.Lines.Any(l => l.Kind == "topping"));
            Assert.AreEqual(20.00m, svc.GetTotals().Subtotal);
        }

        [TestMethod]
        public void ReplaceGroup_UnknownGroup_ReturnsFalseAndRaisesNoEvent()
        {
            var svc = new CartStateService();
            AddPizza(svc, Choice(PizzaSize.Large, CrustType.Normal, 1));
            int events = 0;
            svc.Mutated += (s, e) => events++;

            bool replaced = svc.ReplaceGroup(Guid.NewGuid(), Pizzas.Build(Choice(PizzaSize.Small, CrustType.Normal, 1), Guid.NewGuid()));

            Assert.IsFalse(replaced);
            Assert.AreEqual(0, events);
            Assert.AreEqual("Normal Crust Large Pizza", svc.Lines[0].Name);
        }

        [TestMethod]
        public void ReplaceGroup_RaisesMutatedOnce()
        {
            var svc = new CartStateService();
            var g = AddPizza(svc, Choice(PizzaSize.Large, CrustType.Normal, 1, "Ham"));
            int events = 0;
            svc.Mutated += (s, e) => events++;

            svc.ReplaceGroup(g, Pizzas.Build(Choice(PizzaSize.Large, CrustType.Cheesy, 1, "Ham", "Bacon"), g));

            Assert.AreEqual(1, events);
        }

        [TestMethod]
        public void SetNoteChips_ReplacesList_TrimsAndDropsEmpties_PreservesOrder_RaisesMutated()
        {
            var svc = new CartStateService();
            var id  = svc.AddLine(new CartLine { Kind = "pizza", Name = "Large Pizza", UnitPrice = 10m });
            svc.ToggleNoteChip(id, "Old chip");

            bool mutated = false;
            svc.Mutated += (s, e) => mutated = true;

            svc.SetNoteChips(id, new[] { "  Extra hot ", "", "  ", "No onion" });

            CollectionAssert.AreEqual(new[] { "Extra hot", "No onion" }, svc.Lines[0].NoteChips.ToArray());
            Assert.IsTrue(mutated, "SetNoteChips should raise Mutated.");
        }

        // ── Phase 3B-2a: pizza group seam ─────────────────────────────────────────

        private static (CartStateService svc, Guid gid, Guid baseId, Guid topId) MakeGroup()
        {
            var svc = new CartStateService();
            var gid = Guid.NewGuid();
            var baseId = svc.AddLine(new CartLine { Kind = "pizza",   Name = "Large Pizza",            UnitPrice = 10m,   Quantity = 1, GroupId = gid });
            var topId  = svc.AddLine(new CartLine { Kind = "topping", Name = "  Extra Cheese Toppings", UnitPrice = 0.75m, Quantity = 1, GroupId = gid });
            return (svc, gid, baseId, topId);
        }

        [TestMethod]
        public void GetGroupLines_ReturnsOnlyMembersSharingGroupId_InOrder()
        {
            var svc = new CartStateService();
            var gid = Guid.NewGuid();
            var baseId = svc.AddLine(new CartLine { Kind = "pizza",   Name = "Large Pizza",            UnitPrice = 10m,   Quantity = 1, GroupId = gid });
            var topId  = svc.AddLine(new CartLine { Kind = "topping", Name = "  Extra Cheese Toppings", UnitPrice = 0.75m, Quantity = 0, GroupId = gid });
            svc.AddLine(new CartLine { Kind = "drink", Name = "Coke - Can", UnitPrice = 2.90m, Quantity = 1 }); // GroupId null

            var members = svc.GetGroupLines(gid);

            CollectionAssert.AreEqual(new[] { baseId, topId }, members.Select(m => m.Id).ToArray());
        }

        [TestMethod]
        public void RemoveGroup_RemovesAllMembers_NoOrphan()
        {
            var (svc, gid, _, _) = MakeGroup();
            svc.RemoveGroup(gid);
            Assert.AreEqual(0, svc.Lines.Count);
        }

        [TestMethod]
        public void DuplicateGroup_ClonesBaseAndToppings_FreshIds_OneNewSharedGroupId_Appended()
        {
            var (svc, gid, baseId, topId) = MakeGroup();

            svc.DuplicateGroup(gid);

            Assert.AreEqual(4, svc.Lines.Count);
            var clones = svc.Lines.Where(l => l.GroupId != gid && l.GroupId != null).ToList();
            Assert.AreEqual(2, clones.Count);
            Assert.AreEqual(1, clones.Select(c => c.GroupId.Value).Distinct().Count(), "clones share ONE new GroupId");
            Assert.AreNotEqual(gid, clones[0].GroupId.Value, "new GroupId differs from source");
            CollectionAssert.AreEquivalent(
                new[] { "Large Pizza", "  Extra Cheese Toppings" },
                clones.Select(c => c.Name).ToArray());
            Assert.IsFalse(clones.Any(c => c.Id == baseId || c.Id == topId), "clones have fresh Ids");
            Assert.AreEqual("Large Pizza", svc.Lines[2].Name);
            Assert.AreEqual("  Extra Cheese Toppings", svc.Lines[3].Name);
        }

        [TestMethod]
        public void IncrementGroup_ScalesAllGroupMembersTogether()
        {
            var (svc, gid, baseId, topId) = MakeGroup();
            svc.IncrementGroup(gid);
            Assert.AreEqual(2, svc.Lines.First(l => l.Id == baseId).Quantity);
            Assert.AreEqual(2, svc.Lines.First(l => l.Id == topId).Quantity, "topping scales WITH the base");
        }

        [TestMethod]
        public void DecrementGroup_ScalesAllMembersTogether_FloorsAtOne()
        {
            var (svc, gid, baseId, topId) = MakeGroup();
            svc.DecrementGroup(gid); // base at 1 -> floored, no change
            Assert.AreEqual(1, svc.Lines.First(l => l.Id == baseId).Quantity);
            Assert.AreEqual(1, svc.Lines.First(l => l.Id == topId).Quantity);
            svc.IncrementGroup(gid); // all -> 2
            svc.DecrementGroup(gid); // all -> 1
            Assert.AreEqual(1, svc.Lines.First(l => l.Id == baseId).Quantity);
            Assert.AreEqual(1, svc.Lines.First(l => l.Id == topId).Quantity);
        }

        [TestMethod]
        public void DuplicateGroup_PreservesMoneyRule_ToppingChargedOncePerGroup()
        {
            var (svc, gid, _, _) = MakeGroup();
            var before = svc.GetTotals();
            Assert.AreEqual(10.75m, before.Subtotal, "one group: base 10 + topping 0.75 (topping once)");

            svc.DuplicateGroup(gid);
            var after = svc.GetTotals();

            Assert.AreEqual(21.50m, after.Subtotal, "two groups, each topping once");
            Assert.AreEqual(new MoneyTruthService().Calculate(21.50m, 0m).Total, after.Total,
                "total follows canonical aggregate GST rounding, not before.Total * 2");
        }

        [TestMethod]
        public void DispatchOps_RouteToGroup_WhenLineHasGroupId_FromBaseOrToppingRow()
        {
            // Remove via topping row removes whole group
            var (svc1, _, _, topId1) = MakeGroup();
            svc1.RemoveLineOrGroup(topId1);
            Assert.AreEqual(0, svc1.Lines.Count);

            // Duplicate via topping row duplicates whole group
            var (svc2, _, _, topId2) = MakeGroup();
            svc2.DuplicateLineOrGroup(topId2);
            Assert.AreEqual(4, svc2.Lines.Count);

            // Increment via base row scales the whole group (base AND toppings)
            var (svc3, _, baseId3, topId3) = MakeGroup();
            svc3.IncrementLineOrGroup(baseId3);
            Assert.AreEqual(2, svc3.Lines.First(l => l.Id == baseId3).Quantity);
            Assert.AreEqual(2, svc3.Lines.First(l => l.Id == topId3).Quantity);
        }

        [TestMethod]
        public void DispatchOps_RouteToLinePrimitive_WhenGroupIdNull()
        {
            var svc = new CartStateService();
            var drinkId = svc.AddLine(new CartLine { Kind = "drink", Name = "Coke - Can", UnitPrice = 2.90m, Quantity = 1 });
            svc.IncrementLineOrGroup(drinkId);
            Assert.AreEqual(2, svc.Lines.First(l => l.Id == drinkId).Quantity);
            svc.DuplicateLineOrGroup(drinkId);
            Assert.AreEqual(2, svc.Lines.Count(l => l.Name == "Coke - Can"));
            svc.RemoveLineOrGroup(drinkId);
            Assert.AreEqual(1, svc.Lines.Count(l => l.Name == "Coke - Can"));
        }

        [TestMethod]
        public void CanDecrementLineOrGroup_ReflectsBaseQuantity_AndLineQuantity()
        {
            var (svc, gid, baseId, topId) = MakeGroup();
            Assert.IsFalse(svc.CanDecrementLineOrGroup(baseId), "base qty 1 -> false");
            Assert.IsFalse(svc.CanDecrementLineOrGroup(topId),  "topping mirrors base qty 1 -> false");
            svc.IncrementGroup(gid); // base -> 2
            Assert.IsTrue(svc.CanDecrementLineOrGroup(baseId));
            Assert.IsTrue(svc.CanDecrementLineOrGroup(topId));

            var drinkId = svc.AddLine(new CartLine { Kind = "drink", Name = "Coke - Can", UnitPrice = 2.90m, Quantity = 1 });
            Assert.IsFalse(svc.CanDecrementLineOrGroup(drinkId));
            svc.Increment(drinkId);
            Assert.IsTrue(svc.CanDecrementLineOrGroup(drinkId));
            Assert.IsFalse(svc.CanDecrementLineOrGroup(Guid.NewGuid()), "unknown id -> false");
        }

        [TestMethod]
        public void Primitives_AreGroupSafe_OnGroupedLines()
        {
            // Increment primitive on a grouped base line scales the whole group
            var (s1, _, b1, t1) = MakeGroup();
            s1.Increment(b1);
            Assert.AreEqual(2, s1.Lines.First(l => l.Id == b1).Quantity);
            Assert.AreEqual(2, s1.Lines.First(l => l.Id == t1).Quantity);

            // Decrement primitive on a grouped topping line scales the whole group (floor 1)
            var (s2, _, b2, t2) = MakeGroup();
            s2.IncrementGroup(s2.Lines.First(l => l.Id == b2).GroupId.Value); // -> 2
            s2.Decrement(t2); // via topping row -> all back to 1
            Assert.AreEqual(1, s2.Lines.First(l => l.Id == b2).Quantity);
            Assert.AreEqual(1, s2.Lines.First(l => l.Id == t2).Quantity);

            // DuplicateLine primitive on a grouped line duplicates the whole group
            var (s3, _, _, t3) = MakeGroup();
            s3.DuplicateLine(t3);
            Assert.AreEqual(4, s3.Lines.Count);

            // RemoveLine primitive on a grouped line removes the whole group
            var (s4, _, b4, _) = MakeGroup();
            s4.RemoveLine(b4);
            Assert.AreEqual(0, s4.Lines.Count);
        }

        [TestMethod]
        public void Primitives_OnUngroupedLine_DoSingleLineBehavior_AndNoOpUnknownId()
        {
            var svc = new CartStateService();
            var drinkId = svc.AddLine(new CartLine { Kind = "drink", Name = "Coke - Can", UnitPrice = 2.90m, Quantity = 1 });
            svc.Increment(drinkId);
            Assert.AreEqual(2, svc.Lines.First(l => l.Id == drinkId).Quantity);

            bool mutated = false;
            svc.Mutated += (s, e) => mutated = true;
            svc.RemoveLine(Guid.NewGuid());   // unknown id
            Assert.IsFalse(mutated, "unknown-id RemoveLine is a no-op and does not raise Mutated");
            Assert.AreEqual(1, svc.Lines.Count, "only the drink line exists; nothing was duplicated");
            Assert.AreEqual(2, svc.Lines.First(l => l.Id == drinkId).Quantity);
        }

        // 1. AddLine returns a stable non-empty Guid; Lines.Count == 1
        [TestMethod]
        public void AddLine_ReturnsStableId()
        {
            var svc = new CartStateService();
            var id  = svc.AddLine(MakeLine());

            Assert.AreNotEqual(Guid.Empty, id);
            Assert.AreEqual(1, svc.Lines.Count);
            Assert.AreEqual(id, svc.Lines[0].Id);
        }

        // 2. Duplicate creates a second line with a different Id
        [TestMethod]
        public void DuplicateLine_CreatesSecondLineWithDifferentId()
        {
            var svc  = new CartStateService();
            var id   = svc.AddLine(MakeLine());
            svc.DuplicateLine(id);

            Assert.AreEqual(2, svc.Lines.Count);
            Assert.AreNotEqual(svc.Lines[0].Id, svc.Lines[1].Id);
        }

        // 3. RemoveLine removes only the targeted line
        [TestMethod]
        public void RemoveLine_RemovesOnlyTargetLine()
        {
            var svc  = new CartStateService();
            var id1  = svc.AddLine(MakeLine("First"));
            var id2  = svc.AddLine(MakeLine("Second"));
            svc.RemoveLine(id1);

            Assert.AreEqual(1, svc.Lines.Count);
            Assert.AreEqual(id2, svc.Lines[0].Id);
        }

        // 4. RemoveLine with a nonexistent Id must not throw and count must not change
        [TestMethod]
        public void RemoveLine_NonexistentId_DoesNotThrow()
        {
            var svc = new CartStateService();
            svc.AddLine(MakeLine());

            svc.RemoveLine(Guid.NewGuid()); // should not throw

            Assert.AreEqual(1, svc.Lines.Count);
        }

        // 5. Increment updates quantity and LineTotal
        [TestMethod]
        public void Increment_UpdatesQuantityAndLineTotal()
        {
            var svc  = new CartStateService();
            var line = new CartLine { Kind = "pizza", Name = "Test", UnitPrice = 5.00m, Quantity = 1 };
            var id   = svc.AddLine(line);
            svc.Increment(id);

            Assert.AreEqual(2,      svc.Lines[0].Quantity);
            Assert.AreEqual(10.00m, svc.Lines[0].LineTotal);
        }

        // 6. Decrement updates quantity and LineTotal
        [TestMethod]
        public void Decrement_UpdatesQuantity()
        {
            var svc  = new CartStateService();
            var line = new CartLine { Kind = "pizza", Name = "Test", UnitPrice = 5.00m, Quantity = 2 };
            var id   = svc.AddLine(line);
            svc.Decrement(id);

            Assert.AreEqual(1,     svc.Lines[0].Quantity);
            Assert.AreEqual(5.00m, svc.Lines[0].LineTotal);
        }

        // 7. Decrement at qty=1 must not go below 1
        [TestMethod]
        public void Decrement_AtQuantityOne_DoesNotGoBelowOne()
        {
            var svc  = new CartStateService();
            var line = new CartLine { Kind = "pizza", Name = "Test", UnitPrice = 5.00m, Quantity = 1 };
            var id   = svc.AddLine(line);
            svc.Decrement(id);

            Assert.AreEqual(1, svc.Lines[0].Quantity);
        }

        // 8. Clear empties cart and cancels edit
        [TestMethod]
        public void Clear_EmptiesCartAndCancelsEdit()
        {
            var svc  = new CartStateService();
            var id   = svc.AddLine(MakeLine());
            svc.AddLine(MakeLine("Second"));
            svc.BeginEdit(id);
            Assert.IsNotNull(svc.CurrentEdit);

            svc.Clear();

            Assert.AreEqual(0, svc.Lines.Count);
            Assert.IsNull(svc.CurrentEdit);
        }

        // 9. BeginEdit creates a draft from the original
        [TestMethod]
        public void BeginEdit_CreatesDraftFromOriginal()
        {
            var svc  = new CartStateService();
            var line = MakeLine("My Pizza", 12.50m);
            var id   = svc.AddLine(line);
            svc.BeginEdit(id);

            Assert.IsNotNull(svc.CurrentEdit);
            Assert.AreEqual("My Pizza", svc.CurrentEdit.Original.Name);
            Assert.AreEqual(line.LineTotal, svc.CurrentEdit.OriginalLineTotal);
        }

        // 10. SaveEdit replaces the line but does not append a new one
        [TestMethod]
        public void SaveEdit_ReplacesLineDoesNotAppend()
        {
            var svc     = new CartStateService();
            var id      = svc.AddLine(MakeLine("Old Name"));
            svc.BeginEdit(id);
            svc.SaveEdit(new CartLine { Kind = "pizza", Name = "New Name", UnitPrice = 10.00m, Quantity = 1 });

            Assert.AreEqual(1,          svc.Lines.Count);
            Assert.AreEqual("New Name", svc.Lines[0].Name);
        }

        // 11. SaveEdit preserves the stable Id
        [TestMethod]
        public void SaveEdit_PreservesStableId()
        {
            var svc        = new CartStateService();
            var id         = svc.AddLine(MakeLine());
            svc.BeginEdit(id);
            svc.SaveEdit(new CartLine { Kind = "pizza", Name = "Updated", UnitPrice = 10.00m, Quantity = 1 });

            Assert.AreEqual(id, svc.Lines[0].Id);
        }

        // 12. CancelEdit preserves original line; CurrentEdit is null after
        [TestMethod]
        public void CancelEdit_PreservesOriginalLine()
        {
            var svc  = new CartStateService();
            var id   = svc.AddLine(MakeLine("Original"));
            svc.BeginEdit(id);
            svc.CancelEdit();

            Assert.AreEqual("Original", svc.Lines[0].Name);
            Assert.IsNull(svc.CurrentEdit);
        }

        // 13. Canonical edit example: price difference is correct
        [TestMethod]
        public void PriceDifference_CorrectForCanonicalEditExample()
        {
            // Medium Margherita: qty=2, unit=7.75 (Medium $7 + 1 topping $0.75)
            var orig = new CartLine { Kind = "pizza", Name = "Medium Margherita", Size = PizzaSize.Medium,
                Quantity = 2, UnitPrice = 7.75m };
            Assert.AreEqual(15.50m, orig.LineTotal);

            var svc = new CartStateService();
            svc.AddLine(orig);
            svc.BeginEdit(orig.Id);

            // Edit to Large, 3 toppings: qty=2, unit=12.25 (Large $10 + 3x$0.75)
            var edited = new CartLine { Kind = "pizza", Name = "Large Margherita", Size = PizzaSize.Large,
                Quantity = 2, UnitPrice = 12.25m };
            Assert.AreEqual(24.50m, edited.LineTotal);

            var session = svc.SaveEdit(edited);

            Assert.AreEqual(24.50m, session.DraftLineTotal);
            Assert.AreEqual(15.50m, session.OriginalLineTotal);
            Assert.AreEqual(9.00m,  session.PriceDifference);
        }

        // 14. ToggleNoteChip adds a chip
        [TestMethod]
        public void ToggleNoteChip_AddsChip()
        {
            var svc = new CartStateService();
            var id  = svc.AddLine(MakeLine());
            svc.ToggleNoteChip(id, "Extra Cheese");

            CollectionAssert.Contains(svc.Lines[0].NoteChips, "Extra Cheese");
        }

        // 15. Toggle same chip twice removes it
        [TestMethod]
        public void ToggleNoteChip_RemovesChipOnSecondToggle()
        {
            var svc = new CartStateService();
            var id  = svc.AddLine(MakeLine());
            svc.ToggleNoteChip(id, "Extra Cheese");
            svc.ToggleNoteChip(id, "Extra Cheese");

            Assert.AreEqual(0, svc.Lines[0].NoteChips.Count);
        }

        // 16. Mutated fires on AddLine
        [TestMethod]
        public void Mutated_FiresOnAdd()
        {
            var svc   = new CartStateService();
            int count = 0;
            svc.Mutated += (s, e) => count++;

            svc.AddLine(MakeLine());

            Assert.AreEqual(1, count);
        }

        // 17. Mutated fires on RemoveLine
        [TestMethod]
        public void Mutated_FiresOnRemove()
        {
            var svc   = new CartStateService();
            var id    = svc.AddLine(MakeLine());
            int count = 0;
            svc.Mutated += (s, e) => count++;

            svc.RemoveLine(id);

            Assert.AreEqual(1, count);
        }

        // 18. Mutated fires on DuplicateLine
        [TestMethod]
        public void Mutated_FiresOnDuplicate()
        {
            var svc   = new CartStateService();
            var id    = svc.AddLine(MakeLine());
            int count = 0;
            svc.Mutated += (s, e) => count++;

            svc.DuplicateLine(id);

            Assert.AreEqual(1, count);
        }

        // 19. Mutated fires on quantity change (Increment)
        [TestMethod]
        public void Mutated_FiresOnQuantityChange()
        {
            var svc   = new CartStateService();
            var id    = svc.AddLine(MakeLine());
            int count = 0;
            svc.Mutated += (s, e) => count++;

            svc.Increment(id);

            Assert.AreEqual(1, count);
        }

        // 20. Mutated fires on BeginEdit
        [TestMethod]
        public void Mutated_FiresOnBeginEdit()
        {
            var svc   = new CartStateService();
            var id    = svc.AddLine(MakeLine());
            int count = 0;
            svc.Mutated += (s, e) => count++;

            svc.BeginEdit(id);

            Assert.AreEqual(1, count);
        }

        // 21. Mutated fires on ToggleNoteChip
        [TestMethod]
        public void Mutated_FiresOnNoteChange()
        {
            var svc   = new CartStateService();
            var id    = svc.AddLine(MakeLine());
            int count = 0;
            svc.Mutated += (s, e) => count++;

            svc.ToggleNoteChip(id, "No Olives");

            Assert.AreEqual(1, count);
        }

        // 22. GetTotals with no promo delegates to MoneyTruthService correctly
        [TestMethod]
        public void GetTotals_NoPromo_UsesMoneyTruthService()
        {
            var svc = new CartStateService();
            svc.AddLine(new CartLine { Kind = "pizza", Name = "A", UnitPrice = 10.00m, Quantity = 1 });
            svc.AddLine(new CartLine { Kind = "pizza", Name = "B", UnitPrice = 7.00m,  Quantity = 1 });
            // subtotal = 17.00, no discount, gst = RoundMoney(17.00 * 0.15) = 2.55, total = 19.55

            var totals = svc.GetTotals();

            Assert.AreEqual(17.00m, totals.Subtotal);
            Assert.AreEqual(0m,     totals.Discount);
            Assert.AreEqual(17.00m, totals.Net);
            Assert.AreEqual(MoneyTruthService.RoundMoney(17.00m * 0.15m), totals.Gst);
            Assert.AreEqual(17.00m + totals.Gst, totals.Total);
        }

        // 23. GetTotals with PIZZA10 applies 10% discount and canonical numbers match
        [TestMethod]
        public void GetTotals_WithPIZZA10_AppliesDiscountOnSubtotal()
        {
            var svc = new CartStateService();
            // Build lines summing to 32.90
            // Large(10) + ExtraLarge(13) + Medium(7) + 2 toppings(1.50) + side(3) - 1.60 adjustment
            // Simplest: one line at 32.90
            svc.AddLine(new CartLine { Kind = "combo", Name = "Combo", UnitPrice = 32.90m, Quantity = 1 });

            var totals = svc.GetTotals("PIZZA10");

            // discount = RoundMoney(32.90 * 0.10) = 3.29
            // net      = 32.90 - 3.29 = 29.61
            // gst      = RoundMoney(29.61 * 0.15) = 4.44
            // total    = 29.61 + 4.44 = 34.05
            Assert.AreEqual(32.90m, totals.Subtotal, "Subtotal");
            Assert.AreEqual(3.29m,  totals.Discount, "Discount");
            Assert.AreEqual(29.61m, totals.Net,      "Net");
            Assert.AreEqual(4.44m,  totals.Gst,      "GST");
            Assert.AreEqual(34.05m, totals.Total,    "Total");
        }

        // 24a. RemoveLine clears SelectedLineId when the removed line was selected
        [TestMethod]
        public void RemoveLine_ClearsSelectedLineId_WhenRemovedLineWasSelected()
        {
            var svc = new CartStateService();
            var id  = svc.AddLine(MakeLine());
            svc.SelectedLineId = id;

            svc.RemoveLine(id);

            Assert.IsNull(svc.SelectedLineId);
        }

        // 24. CurrentEdit is null when not editing
        [TestMethod]
        public void CurrentEdit_IsNull_WhenNotEditing()
        {
            var svc = new CartStateService();
            Assert.IsNull(svc.CurrentEdit);
        }

        // 25. CurrentEdit is not null during edit; null after SaveEdit or CancelEdit
        [TestMethod]
        public void CurrentEdit_IsNotNull_DuringEdit()
        {
            var svc = new CartStateService();
            var id  = svc.AddLine(MakeLine());

            svc.BeginEdit(id);
            Assert.IsNotNull(svc.CurrentEdit, "CurrentEdit must not be null during edit");

            svc.CancelEdit();
            Assert.IsNull(svc.CurrentEdit, "CurrentEdit must be null after CancelEdit");

            svc.BeginEdit(id);
            Assert.IsNotNull(svc.CurrentEdit, "CurrentEdit must not be null during second edit");

            svc.SaveEdit(new CartLine { Kind = "pizza", Name = "Saved", UnitPrice = 10.00m, Quantity = 1 });
            Assert.IsNull(svc.CurrentEdit, "CurrentEdit must be null after SaveEdit");
        }
    }
}
