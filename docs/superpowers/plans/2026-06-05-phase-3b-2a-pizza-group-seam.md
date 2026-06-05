# Phase 3B-2a -- Pizza Group Seam Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add an in-memory `Guid? GroupId` to `CartLine` and make the cart's duplicate / quantity / remove actions operate on a whole pizza group (base line + topping siblings), fixing the orphan/drop bugs, with no persistence, receipt, history, reporting, or pricing-rule change.

**Architecture:** A pizza group = `CartLine`s sharing a non-null `GroupId`; the base is the member with `Kind == "pizza"`. `CartStateService` gains group primitives (`RemoveGroup`/`DuplicateGroup`/`IncrementGroup`/`DecrementGroup`), four `...LineOrGroup` dispatch methods (route group-vs-line by `GroupId`), and a `CanDecrementLineOrGroup` query. Form1 calls only the dispatch methods + the query, so no grouping logic lives in the UI.

**Tech Stack:** C# WinForms (.NET Framework 4.8), SQLite + Dapper, MSTest + NSubstitute. Runner: `.\scripts\Run-Tests.ps1`.

**Reference spec:** `docs/superpowers/specs/2026-06-05-phase-3b-2a-pizza-group-seam-design.md`

**Hard constraints:**
- Run tests ONLY via `.\scripts\Run-Tests.ps1 -Configuration Debug`. `Run-Tests.ps1` does NOT build -- run `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug` first to get the TDD red, then `Run-Tests.ps1` for green. `pwsh` is NOT installed; use Windows PowerShell. Run the FULL suite before claiming done.
- No Co-Authored-By trailers. New C# stays ASCII. Commit locally only (push is user-gated).
- Money rule unchanged; no persistence/receipt/history/reporting change (guardrail test in Task 5).

---

## File Structure

- Modify: `WindowsFormsApplication3/Models/CartLine.cs` -- add `GroupId`.
- Modify: `WindowsFormsApplication3/Services/ICartStateService.cs` -- new group/dispatch/query API.
- Modify: `WindowsFormsApplication3/Services/CartStateService.cs` -- implement group ops, dispatch, query; `CloneLine` copies `GroupId`.
- Modify: `WindowsFormsApplication3/Form1.cs` -- assign `GroupId` in `BuildCurrentPizzaCartLines`; menu handlers call `...LineOrGroup`; `Opening` uses `CanDecrementLineOrGroup`.
- Test: `PizzaExpress.Tests/Tests/CartStateServiceTests.cs` (projection, primitives, dispatch, query, money).
- Test: `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs` (topped-pizza duplicate/remove via the cart menu).
- Test: `PizzaExpress.Tests/Tests/OrderRepositoryTests.cs` (persistence guardrail round-trip).
- Modify: `CHANGELOG.md` -- `[Unreleased]` entry.

---

## Task 1: CartLine.GroupId + GetGroupLines projection

**Files:**
- Modify: `WindowsFormsApplication3/Models/CartLine.cs`
- Modify: `WindowsFormsApplication3/Services/ICartStateService.cs`, `Services/CartStateService.cs`
- Test: `PizzaExpress.Tests/Tests/CartStateServiceTests.cs`

- [ ] **Step 1: Write the failing test**

Add to `CartStateServiceTests.cs` (after the `MakeLine` helper):

```csharp
        [TestMethod]
        public void GetGroupLines_ReturnsOnlyMembersSharingGroupId_InOrder()
        {
            var svc = new CartStateService();
            var gid = Guid.NewGuid();
            var baseId = svc.AddLine(new CartLine { Kind = "pizza",   Name = "Large Pizza",          UnitPrice = 10m,   Quantity = 1, GroupId = gid });
            var topId  = svc.AddLine(new CartLine { Kind = "topping", Name = "  Extra Cheese Toppings", UnitPrice = 0.75m, Quantity = 0, GroupId = gid });
            svc.AddLine(new CartLine { Kind = "drink", Name = "Coke - Can", UnitPrice = 2.90m, Quantity = 1 }); // GroupId null

            var members = svc.GetGroupLines(gid);

            CollectionAssert.AreEqual(new[] { baseId, topId }, members.Select(m => m.Id).ToArray());
        }
```

Ensure `using System.Linq;` is present in the test file (it is).

- [ ] **Step 2: Build to verify it FAILS**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo`
Expected: FAIL -- `CartLine` has no `GroupId`; `CartStateService` has no `GetGroupLines`.

- [ ] **Step 3: Add the field + projection**

In `WindowsFormsApplication3/Models/CartLine.cs`, add the property (after `IsEditing`):

```csharp
        public Guid?       GroupId      { get; set; }   // null for standalone/non-pizza lines (in-memory only)
```

In `WindowsFormsApplication3/Services/ICartStateService.cs`, add under the cart-action methods (after `Decrement`):

```csharp
        IReadOnlyList<CartLine> GetGroupLines(Guid groupId);
```

In `WindowsFormsApplication3/Services/CartStateService.cs`, add a constant + the projection + a base-line helper (place near the top of the class, after the fields), and make `CloneLine` copy `GroupId`:

```csharp
        private const string PizzaKind = "pizza";

        public IReadOnlyList<CartLine> GetGroupLines(Guid groupId)
            => _lines.Where(l => l.GroupId == groupId).ToList();

        private CartLine BaseLineOfGroup(Guid groupId)
            => _lines.FirstOrDefault(l => l.GroupId == groupId && l.Kind == PizzaKind);
```

In `CloneLine`, add `GroupId` to the initializer:

```csharp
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
```

- [ ] **Step 4: Build + run to verify PASS**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo` then
`.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: PASS (existing + the new test).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Models/CartLine.cs" "WindowsFormsApplication3/Services/ICartStateService.cs" "WindowsFormsApplication3/Services/CartStateService.cs" "PizzaExpress.Tests/Tests/CartStateServiceTests.cs"
git commit -m "feat: CartLine.GroupId + GetGroupLines projection (Phase 3B-2a)"
```

---

## Task 2: Group primitives (Remove / Duplicate / Increment / Decrement)

**Files:**
- Modify: `WindowsFormsApplication3/Services/ICartStateService.cs`, `Services/CartStateService.cs`
- Test: `PizzaExpress.Tests/Tests/CartStateServiceTests.cs`

- [ ] **Step 1: Write the failing tests**

Add to `CartStateServiceTests.cs`. A small local builder keeps these readable:

```csharp
        private static (CartStateService svc, Guid gid, Guid baseId, Guid topId) MakeGroup()
        {
            var svc = new CartStateService();
            var gid = Guid.NewGuid();
            var baseId = svc.AddLine(new CartLine { Kind = "pizza",   Name = "Large Pizza",          UnitPrice = 10m,   Quantity = 1, GroupId = gid });
            var topId  = svc.AddLine(new CartLine { Kind = "topping", Name = "  Extra Cheese Toppings", UnitPrice = 0.75m, Quantity = 0, GroupId = gid });
            return (svc, gid, baseId, topId);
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
            // appended at end, base before topping
            Assert.AreEqual("Large Pizza", svc.Lines[2].Name);
            Assert.AreEqual("  Extra Cheese Toppings", svc.Lines[3].Name);
        }

        [TestMethod]
        public void IncrementGroup_ScalesBaseOnly_ToppingStaysZero()
        {
            var (svc, gid, baseId, topId) = MakeGroup();
            svc.IncrementGroup(gid);
            Assert.AreEqual(2, svc.Lines.First(l => l.Id == baseId).Quantity);
            Assert.AreEqual(0, svc.Lines.First(l => l.Id == topId).Quantity);
        }

        [TestMethod]
        public void DecrementGroup_ScalesBaseOnly_FloorsAtOne()
        {
            var (svc, gid, baseId, topId) = MakeGroup();
            svc.DecrementGroup(gid); // base qty 1 -> floored, no change
            Assert.AreEqual(1, svc.Lines.First(l => l.Id == baseId).Quantity);
            svc.IncrementGroup(gid); // base -> 2
            svc.DecrementGroup(gid); // base -> 1
            Assert.AreEqual(1, svc.Lines.First(l => l.Id == baseId).Quantity);
            Assert.AreEqual(0, svc.Lines.First(l => l.Id == topId).Quantity);
        }

        [TestMethod]
        public void DuplicateGroup_PreservesMoneyRule_ToppingChargedOncePerGroup()
        {
            var (svc, gid, _, _) = MakeGroup();
            var before = svc.GetTotals();
            Assert.AreEqual(10.75m, before.Subtotal, "one group: base 10 + topping 0.75 (topping once)");

            svc.DuplicateGroup(gid);
            var after = svc.GetTotals();

            // Subtotals scale linearly (each group charges its topping once); GST is rounded
            // on the AGGREGATE subtotal via MoneyTruthService, not doubled per group.
            Assert.AreEqual(21.50m, after.Subtotal, "two groups, each topping once");
            Assert.AreEqual(new MoneyTruthService().Calculate(21.50m, 0m).Total, after.Total,
                "total follows canonical aggregate GST rounding, not before.Total * 2");
        }
```

- [ ] **Step 2: Build to verify FAIL**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo`
Expected: FAIL -- `RemoveGroup`/`DuplicateGroup`/`IncrementGroup`/`DecrementGroup` not defined.

- [ ] **Step 3: Implement the group primitives**

In `WindowsFormsApplication3/Services/ICartStateService.cs`, add (after `GetGroupLines`):

```csharp
        void             RemoveGroup(Guid groupId);
        void             DuplicateGroup(Guid groupId);
        void             IncrementGroup(Guid groupId);
        void             DecrementGroup(Guid groupId);
```

In `WindowsFormsApplication3/Services/CartStateService.cs`, add (near the line primitives):

```csharp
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
                var dup     = CloneLine(src);
                dup.Id      = Guid.NewGuid();
                dup.GroupId = newGroupId;
                dup.IsEditing = false;
                _lines.Add(dup);
            }
            OnMutated();
        }

        public void IncrementGroup(Guid groupId)
        {
            var baseLine = BaseLineOfGroup(groupId);
            if (baseLine == null) return;
            baseLine.Quantity++;
            OnMutated();
        }

        public void DecrementGroup(Guid groupId)
        {
            var baseLine = BaseLineOfGroup(groupId);
            if (baseLine == null || baseLine.Quantity <= 1) return;
            baseLine.Quantity--;
            OnMutated();
        }
```

- [ ] **Step 4: Build + run to verify PASS**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo` then
`.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/ICartStateService.cs" "WindowsFormsApplication3/Services/CartStateService.cs" "PizzaExpress.Tests/Tests/CartStateServiceTests.cs"
git commit -m "feat: pizza group primitives -- Remove/Duplicate/Increment/Decrement (Phase 3B-2a)"
```

---

## Task 3: Dispatch methods + CanDecrementLineOrGroup

**Files:**
- Modify: `WindowsFormsApplication3/Services/ICartStateService.cs`, `Services/CartStateService.cs`
- Test: `PizzaExpress.Tests/Tests/CartStateServiceTests.cs`

- [ ] **Step 1: Write the failing tests**

Add to `CartStateServiceTests.cs`:

```csharp
        [TestMethod]
        public void DispatchOps_RouteToGroup_WhenLineHasGroupId_FromBaseOrToppingRow()
        {
            // Remove via topping row removes whole group
            var (svc1, _, _, topId1) = MakeGroup();
            svc1.RemoveLineOrGroup(topId1);
            Assert.AreEqual(0, svc1.Lines.Count);

            // Duplicate via topping row duplicates whole group
            var (svc2, gid2, _, topId2) = MakeGroup();
            svc2.DuplicateLineOrGroup(topId2);
            Assert.AreEqual(4, svc2.Lines.Count);

            // Increment via base row scales base only
            var (svc3, _, baseId3, topId3) = MakeGroup();
            svc3.IncrementLineOrGroup(baseId3);
            Assert.AreEqual(2, svc3.Lines.First(l => l.Id == baseId3).Quantity);
            Assert.AreEqual(0, svc3.Lines.First(l => l.Id == topId3).Quantity);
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
```

- [ ] **Step 2: Build to verify FAIL**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo`
Expected: FAIL -- dispatch methods + `CanDecrementLineOrGroup` not defined.

- [ ] **Step 3: Implement dispatch + query**

In `WindowsFormsApplication3/Services/ICartStateService.cs`, add (after the group primitives):

```csharp
        void             IncrementLineOrGroup(Guid lineId);
        void             DecrementLineOrGroup(Guid lineId);
        void             DuplicateLineOrGroup(Guid lineId);
        void             RemoveLineOrGroup(Guid lineId);
        bool             CanDecrementLineOrGroup(Guid lineId);
```

In `WindowsFormsApplication3/Services/CartStateService.cs`, add:

```csharp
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
```

- [ ] **Step 4: Build + run to verify PASS**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo` then
`.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/ICartStateService.cs" "WindowsFormsApplication3/Services/CartStateService.cs" "PizzaExpress.Tests/Tests/CartStateServiceTests.cs"
git commit -m "feat: ...LineOrGroup dispatch + CanDecrementLineOrGroup query (Phase 3B-2a)"
```

---

## Task 4: Form1 wiring -- assign GroupId, route menu to dispatch, grey-out via query

**Files:**
- Modify: `WindowsFormsApplication3/Form1.cs`
- Test: `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs`

- [ ] **Step 1: Write the failing tests**

Add to `Form1CartWiringTests.cs` (before the `// Helpers` region):

```csharp
        [TestMethod]
        public void ContextMenuDuplicate_OnToppedPizza_DuplicatesWholeGroup()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<CheckBox>(form, "cbExtraCheese").Checked     = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        // One pizza group: base + 1 topping, sharing a GroupId.
                        Assert.AreEqual(2, cartState.Lines.Count);
                        Assert.IsTrue(cartState.Lines.All(l => l.GroupId != null));
                        var gid = cartState.Lines[0].GroupId;
                        Assert.IsTrue(cartState.Lines.All(l => l.GroupId == gid));

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true; // base row

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var dup = (ToolStripMenuItem)ctxMenu.Items.Find("menuDuplicateLine", false)[0];
                        typeof(ToolStripItem).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(dup, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(4, cartState.Lines.Count, "duplicating a topped pizza duplicates base + topping");
                        var cloneGroupIds = cartState.Lines.Where(l => l.GroupId != gid)
                                                           .Select(l => l.GroupId).Distinct().ToList();
                        Assert.AreEqual(1, cloneGroupIds.Count, "the two clones share exactly one new GroupId");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        [TestMethod]
        public void ContextMenuRemove_OnToppedPizza_FromToppingRow_RemovesWholeGroup()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<CheckBox>(form, "cbExtraCheese").Checked     = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();
                        Assert.AreEqual(2, cartState.Lines.Count);

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        // Select the topping row (the line whose Tag is the topping CartLine).
                        Guid topId = cartState.Lines.First(l => l.Kind == "topping").Id;
                        foreach (ListViewItem it in lvOrder.Items)
                            if (it.Tag is Guid g && g == topId) { it.Selected = true; break; }

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var rem = (ToolStripMenuItem)ctxMenu.Items.Find("menuRemoveItem", false)[0];
                        typeof(ToolStripItem).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(rem, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(0, cartState.Lines.Count, "removing via the topping row removes the whole pizza group");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }
```

- [ ] **Step 2: Build + run to verify FAIL**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo` then
`.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~Form1CartWiringTests"`
Expected: FAIL -- pizza lines have no `GroupId` yet (cart still uses line-scoped duplicate/remove), so duplicate yields 3 lines and topping-row remove yields 1 leftover.

- [ ] **Step 3a: Assign a shared GroupId per pizza in `BuildCurrentPizzaCartLines`**

In `WindowsFormsApplication3/Form1.cs`, change `BuildCurrentPizzaCartLines` to stamp one GroupId on the base + all topping lines:

```csharp
            var orderItems = _cart.BuildPizzaItems(size.Value, crust.Value,
                                                   (int)nudPizzaQty.Value,
                                                   CollectSelectedToppingNames());
            var groupId = Guid.NewGuid();
            var lines = new List<CartLine>();
            foreach (var oi in orderItems)
            {
                lines.Add(new CartLine
                {
                    Kind      = oi.Name.TrimStart() != oi.Name ? "topping" : "pizza",
                    Name      = oi.Name,
                    Size      = size,
                    Crust     = crust,
                    Quantity  = oi.Quantity,
                    UnitPrice = oi.UnitPrice,
                    GroupId   = groupId,
                });
            }
            return lines;
```

- [ ] **Step 3b: Route the menu handlers to the dispatch methods**

In `Form1.cs`, change the three handlers:

```csharp
            menuIncrease.Click  += (s, ev) => runOnSelectedLine(id => _cartState.IncrementLineOrGroup(id));
            ...
            menuDecrease.Click  += (s, ev) => runOnSelectedLine(id => _cartState.DecrementLineOrGroup(id));
            ...
            menuDuplicate.Click += (s, ev) => runOnSelectedLine(id => _cartState.DuplicateLineOrGroup(id));
```

And in the `menuRemove.Click` handler, change the removal call:

```csharp
                    if (lvi.Tag is Guid lineId)
                        _cartState.RemoveLineOrGroup(lineId);
                    else
                        lvOrder.Items.Remove(lvi);  // fallback if Tag not set
```

- [ ] **Step 3c: Grey-out via the query (no group inspection in Form1)**

In `Form1.cs`, replace the `Opening` handler's decrement block:

```csharp
                if (hasSel && lvOrder.SelectedItems[0].Tag is Guid selId)
                    menuDecrease.Enabled = _cartState.CanDecrementLineOrGroup(selId);
```

(Removing the old `foreach`/`qty` inspection entirely.)

- [ ] **Step 4: Build + run to verify PASS**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo` then
`.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~Form1CartWiringTests"`
Expected: PASS, including the existing 3A/notes tests (no-topping pizzas: a group is a single base line, so dispatch matches the old line ops).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Form1.cs" "PizzaExpress.Tests/Tests/Form1CartWiringTests.cs"
git commit -m "feat: Form1 group-aware cart actions (assign GroupId, dispatch, query grey-out) (Phase 3B-2a)"
```

---

## Task 5: Persistence guardrail + full suite + CHANGELOG

**Files:**
- Test: `PizzaExpress.Tests/Tests/OrderRepositoryTests.cs`
- Modify: `CHANGELOG.md`

- [ ] **Step 1: Write the guardrail test**

GroupId must never reach persistence. Submitting a grouped cart must persist the same
`OrderLines` as an equivalent ungrouped set. Add to `OrderRepositoryTests.cs`:

```csharp
        [TestMethod]
        public void GroupId_DoesNotReachPersistence_GroupedCartPersistsSameLinesAsToday()
        {
            var repo = MakeRepo();
            var submission = new OrderSubmissionService(repo, new ReceiptWriter());

            // Simulate what Form1.BuildOrderItemsFromCartState produces: OrderItems carry NO GroupId.
            var order = new Order { Customer = new Customer(), PaymentMethod = "Cash" };
            order.Items.Add(new OrderItem("Normal Crust Large Pizza", 1, 10.00m));
            order.Items.Add(new OrderItem("  Extra Cheese Toppings",  0, 0.75m));

            var submitted = submission.Submit(order);
            var reloaded  = repo.LoadAll().Single(o => o.Id == submitted.Record.Id);

            Assert.AreEqual(2, reloaded.Lines.Count);
            Assert.AreEqual("Normal Crust Large Pizza", reloaded.Lines[0].Item);
            Assert.AreEqual("  Extra Cheese Toppings",  reloaded.Lines[1].Item);
            // OrderLineRecord has no GroupId concept; persisted shape is unchanged by 3B-2a.
        }
```

(This is a behavioral guardrail: `OrderItem`/`OrderLineRecord` deliberately have no
`GroupId`, so the test documents and locks that the persisted shape is unchanged.)

- [ ] **Step 2: Build + run to verify PASS**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo` then
`.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~OrderRepositoryTests"`
Expected: PASS.

- [ ] **Step 3: Add the CHANGELOG entry**

In `CHANGELOG.md`, add an `[Unreleased]` section above the most recent version heading:

```markdown
## [Unreleased]

### Changed
- Phase 3B-2a (pizza group seam): cart duplicate/quantity/remove now act on a whole pizza
  group (base line + its topping siblings) instead of a single line, via an in-memory
  nullable CartLine.GroupId and CartStateService group operations + ...LineOrGroup dispatch.
  This fixes two latent bugs - duplicating a pizza now includes its toppings, and removing
  a pizza removes its toppings (no orphans). The topping-once-per-group money rule is
  unchanged; no persistence, receipt, history, or reporting change. Edit-pizza UI is the
  next slice (3B-2b).
```

- [ ] **Step 4: Run the FULL suite**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo` then
`.\scripts\Run-Tests.ps1 -Configuration Debug`
Expected: full suite green (prior 592 + the new 3B-2a tests). Confirm the count from the
runner; do not hardcode it elsewhere.

- [ ] **Step 5: Commit**

```powershell
git add "PizzaExpress.Tests/Tests/OrderRepositoryTests.cs" "CHANGELOG.md"
git commit -m "test: persistence guardrail for GroupId + changelog (Phase 3B-2a)"
```

---

## Manual verification (not automated)

Build a pizza with two toppings; in the cart: Duplicate it (a full second pizza with both
toppings appears as a contiguous group appended at the end, base-then-toppings order);
increase/decrease its quantity (base quantity changes, toppings unchanged, total follows
the topping-once rule); remove it (base + both toppings disappear, no orphan). Add a drink
and confirm drink increase/decrease/duplicate/remove behave exactly as today. Submit and
confirm the receipt and Order History detail are unchanged from v2.74.0 for the same items.

## Release (separate from this plan)

After green + manual verification, ship v2.75.0 via the standard release pattern (Release
build + tests, coverage gate, portable package smoke, version bump in AssemblyInfo.cs,
docs/badges/CHANGELOG/CLAUDE/PROJECT_HANDOFF updates, annotated tag, push, watch the
release workflow). No DB migration in this slice, so no fresh/upgrade DB step beyond the
usual suite.
