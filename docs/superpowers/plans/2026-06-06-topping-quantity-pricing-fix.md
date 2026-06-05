# Topping-Quantity Pricing Fix Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make a pizza's toppings scale with its quantity (topping line `Quantity` = pizza quantity), correcting the latent bug where toppings were charged once regardless of pizza count, and make the public quantity/duplicate/remove primitives group-safe so they cannot desync a group.

**Architecture:** Single-source fix in `CartService.BuildPizzaItems` (topping qty `0 -> qty`); `CartStateService` group ops sync all members to the base quantity; the public primitives route to group ops when the line has a `GroupId` (`...LineOrGroup` become aliases). Money flows through the existing `OrderItem.TotalPrice` / `MoneyTruthService` path unchanged.

**Tech Stack:** C# WinForms (.NET Framework 4.8), SQLite + Dapper, MSTest + NSubstitute.

**Reference spec:** `docs/superpowers/specs/2026-06-06-topping-quantity-pricing-fix-design.md`

**Hard constraints:** Tests run via `.\scripts\Run-Tests.ps1 -Configuration Debug` (build first with `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj`; `Run-Tests.ps1` does NOT build; `pwsh` not installed -> Windows PowerShell). Full suite before done. ASCII only. No Co-Authored-By. Commit locally only (push user-gated). This change touches money -> validate end to end.

**Note on test churn:** this deliberately inverts the Phase 3B-2a money-neutral "topping stays 0" expectations (that interim is now resolved). Those updates are in Tasks 2-4.

---

## File Structure

- Modify: `WindowsFormsApplication3/Services/CartService.cs` -- topping qty.
- Modify: `WindowsFormsApplication3/Services/CartStateService.cs` -- group sync + primitive routing + dispatch aliases.
- Modify: `PizzaExpress.Tests/Tests/CartServiceTests.cs` -- topping qty scaling test.
- Modify: `PizzaExpress.Tests/Tests/CartStateServiceTests.cs` -- MakeGroup fixture + group-sync/guardrail tests (update + add).
- Modify: `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs` -- update the local quantity test; add review-total smoke.
- Modify: `PizzaExpress.Tests/Tests/OrderRepositoryTests.cs` -- end-to-end money + legacy-load tests.
- Modify: `CHANGELOG.md`.
- (`ICartStateService` signatures are unchanged -- only bodies change.)

---

## Task 1: Source fix -- toppings scale at build time

**Files:**
- Modify: `WindowsFormsApplication3/Services/CartService.cs`
- Test: `PizzaExpress.Tests/Tests/CartServiceTests.cs`

- [ ] **Step 1: Write the failing test**

Add to `CartServiceTests.cs` (after `BuildPizzaItems_ToppingPrice_IsCorrect`):

```csharp
        [TestMethod]
        public void BuildPizzaItems_Qty3_ToppingQuantityAndPriceScale()
        {
            var items = _cart.BuildPizzaItems(PizzaSize.Large, CrustType.Normal, 3,
                new List<string> { "Pepperoni" });
            // items[0] = base pizza, items[1] = topping
            Assert.AreEqual(3, items[1].Quantity, "topping quantity tracks the pizza quantity");
            Assert.AreEqual(2.25m, items[1].TotalPrice, "topping price scales: 0.75 x 3");
        }
```

- [ ] **Step 2: Build to verify FAIL**

Run: `dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --configuration Debug -v minimal --nologo` then
`.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartServiceTests"`
Expected: the new test FAILS (topping quantity is 0, TotalPrice 0.75).

- [ ] **Step 3: Implement the source fix**

In `WindowsFormsApplication3/Services/CartService.cs`, change the topping line quantity from `0` to `qty`:

```csharp
            if (selectedToppings != null)
            {
                foreach (string topping in selectedToppings)
                {
                    if (!string.IsNullOrWhiteSpace(topping))
                        items.Add(new OrderItem($"  {topping} Toppings", qty, GetToppingPrice()));
                }
            }
```

- [ ] **Step 4: Build + run to verify PASS**

Run: build, then `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartServiceTests"`
Expected: PASS. Existing qty-1 topping tests stay green (`TotalPrice` 0.75 = 0.75 x 1).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/CartService.cs" "PizzaExpress.Tests/Tests/CartServiceTests.cs"
git commit -m "fix: pizza toppings scale with pizza quantity at build time (topping qty = pizza qty)"
```

---

## Task 2: Group ops keep members synchronized

**Files:**
- Modify: `WindowsFormsApplication3/Services/CartStateService.cs`
- Test: `PizzaExpress.Tests/Tests/CartStateServiceTests.cs`

- [ ] **Step 1: Update the fixture + group-sync tests (these now fail)**

In `CartStateServiceTests.cs`, update `MakeGroup` so the topping starts consistent with the base (quantity 1, not 0):

```csharp
        private static (CartStateService svc, Guid gid, Guid baseId, Guid topId) MakeGroup()
        {
            var svc = new CartStateService();
            var gid = Guid.NewGuid();
            var baseId = svc.AddLine(new CartLine { Kind = "pizza",   Name = "Large Pizza",            UnitPrice = 10m,   Quantity = 1, GroupId = gid });
            var topId  = svc.AddLine(new CartLine { Kind = "topping", Name = "  Extra Cheese Toppings", UnitPrice = 0.75m, Quantity = 1, GroupId = gid });
            return (svc, gid, baseId, topId);
        }
```

Replace `IncrementGroup_ScalesBaseOnly_ToppingStaysZero` and `DecrementGroup_ScalesBaseOnly_FloorsAtOne` with synchronized-group versions:

```csharp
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
```

(The `DuplicateGroup_PreservesMoneyRule...` test still holds: at qty 1, subtotal is still 10.75.)

- [ ] **Step 2: Build to verify FAIL**

Run: build, then `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: the two updated tests FAIL (current `IncrementGroup`/`DecrementGroup` scale base only, leaving the topping at 1 -> after Increment base is 2 but topping stays 1).

- [ ] **Step 3: Implement group sync**

In `WindowsFormsApplication3/Services/CartStateService.cs`, replace `IncrementGroup` and `DecrementGroup`:

```csharp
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
```

- [ ] **Step 4: Build + run to verify PASS**

Run: build, then `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: PASS. (The dispatch test `DispatchOps_RouteToGroup...` may still assert "topping stays 0" -- it is updated in Task 3; if it fails here, that is expected and fixed next. To keep this task green in isolation, also update that test's topping assertion now -- see Step 1 note below.)

Note: `DispatchOps_RouteToGroup_WhenLineHasGroupId_FromBaseOrToppingRow` currently asserts `Increment via base row scales base only ... topping stays 0`. Update its increment assertion in this task to expect the topping to scale too:

```csharp
                    // Increment via base row scales the whole group
                    var (svc3, _, baseId3, topId3) = MakeGroup();
                    svc3.IncrementLineOrGroup(baseId3);
                    Assert.AreEqual(2, svc3.Lines.First(l => l.Id == baseId3).Quantity);
                    Assert.AreEqual(2, svc3.Lines.First(l => l.Id == topId3).Quantity);
```

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/CartStateService.cs" "PizzaExpress.Tests/Tests/CartStateServiceTests.cs"
git commit -m "fix: pizza group quantity ops keep base + toppings synchronized (Phase 3B-2a topping pricing)"
```

---

## Task 3: Primitive guardrail -- primitives route, dispatch becomes aliases

**Files:**
- Modify: `WindowsFormsApplication3/Services/CartStateService.cs`
- Test: `PizzaExpress.Tests/Tests/CartStateServiceTests.cs`

- [ ] **Step 1: Write the failing guardrail tests**

Add to `CartStateServiceTests.cs`:

```csharp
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
```

- [ ] **Step 2: Build to verify FAIL**

Run: build, then `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: `Primitives_AreGroupSafe_OnGroupedLines` FAILS (current primitives are line-scoped -- `Increment(b1)` changes only the base, `RemoveLine(b4)` orphans toppings) and the unknown-id `RemoveLine` currently raises `Mutated`.

- [ ] **Step 3: Make primitives route; reduce dispatch to aliases**

In `WindowsFormsApplication3/Services/CartStateService.cs`, replace the four dispatch methods with aliases:

```csharp
        public void IncrementLineOrGroup(Guid lineId) => Increment(lineId);
        public void DecrementLineOrGroup(Guid lineId) => Decrement(lineId);
        public void DuplicateLineOrGroup(Guid lineId) => DuplicateLine(lineId);
        public void RemoveLineOrGroup(Guid lineId)    => RemoveLine(lineId);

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

Replace the four primitives so each routes when grouped:

```csharp
        public void RemoveLine(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            if (line.GroupId.HasValue) { RemoveGroup(line.GroupId.Value); return; }
            _lines.RemoveAll(l => l.Id == lineId);
            if (SelectedLineId == lineId) SelectedLineId = null;
            OnMutated();
        }

        public void DuplicateLine(Guid lineId)
        {
            var src = _lines.FirstOrDefault(l => l.Id == lineId);
            if (src == null) return;
            if (src.GroupId.HasValue) { DuplicateGroup(src.GroupId.Value); return; }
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

        public void Increment(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            if (line.GroupId.HasValue) { IncrementGroup(line.GroupId.Value); return; }
            line.Quantity++;
            OnMutated();
        }

        public void Decrement(Guid lineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            if (line.GroupId.HasValue) { DecrementGroup(line.GroupId.Value); return; }
            if (line.Quantity <= 1) return;
            line.Quantity--;
            OnMutated();
        }
```

(The previous `IncrementLineOrGroup`/`DecrementLineOrGroup`/`DuplicateLineOrGroup`/`RemoveLineOrGroup` bodies that contained `if GroupId ... else ...` are deleted in favor of the aliases above; routing now lives only in the primitives.)

- [ ] **Step 4: Build + run to verify PASS**

Run: build, then `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: PASS (guardrail tests green; existing dispatch tests still green since aliases preserve behavior).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/CartStateService.cs" "PizzaExpress.Tests/Tests/CartStateServiceTests.cs"
git commit -m "fix: make cart primitives group-safe; ...LineOrGroup become aliases (no footgun) (Phase 3B-2a topping pricing)"
```

---

## Task 4: Form1 money-UI tests, end-to-end, legacy, changelog, full suite

**Files:**
- Modify: `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs`
- Modify: `PizzaExpress.Tests/Tests/OrderRepositoryTests.cs`
- Modify: `CHANGELOG.md`

- [ ] **Step 1: Update the local quantity smoke test + add the review-total smoke**

In `Form1CartWiringTests.cs`, replace `ContextMenuQuantity_OnToppedPizza_ScalesBaseOnly_AndGreysDecreaseAtOne` so it asserts the topping now scales WITH the base (the assertions that said topping stays 0 flip):

```csharp
        [TestMethod]
        public void ContextMenuQuantity_OnToppedPizza_ScalesGroupTogether_AndGreysDecreaseAtOne()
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

                        Guid baseId = cartState.Lines.First(l => l.Kind == "pizza").Id;
                        Guid topId  = cartState.Lines.First(l => l.Kind == "topping").Id;

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        Action selectBase = () =>
                        {
                            foreach (ListViewItem it in lvOrder.Items)
                                it.Selected = it.Tag is Guid g && g == baseId;
                        };

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var inc = (ToolStripMenuItem)ctxMenu.Items.Find("menuIncreaseQty", false)[0];
                        var dec = (ToolStripMenuItem)ctxMenu.Items.Find("menuDecreaseQty", false)[0];
                        var onClick   = typeof(ToolStripItem).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance);
                        var onOpening = typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance);

                        // Increase: base AND topping go to 2
                        selectBase();
                        onClick.Invoke(inc, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();
                        Assert.AreEqual(2, cartState.Lines.First(l => l.Id == baseId).Quantity);
                        Assert.AreEqual(2, cartState.Lines.First(l => l.Id == topId).Quantity, "topping scales with base");

                        // Decrease: base AND topping back to 1
                        selectBase();
                        onClick.Invoke(dec, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();
                        Assert.AreEqual(1, cartState.Lines.First(l => l.Id == baseId).Quantity);
                        Assert.AreEqual(1, cartState.Lines.First(l => l.Id == topId).Quantity);

                        // At base qty 1, Decrease greys out
                        selectBase();
                        onOpening.Invoke(ctxMenu, new object[] { new System.ComponentModel.CancelEventArgs() });
                        Assert.IsFalse(dec.Enabled, "Decrease greyed out at base quantity 1");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        [TestMethod]
        public void ConfirmToppedPizzaQty3_ReviewSubtotalReflectsBaseAndToppingScaled()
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
                        WinFormsTestHelper.FindByName<NumericUpDown>(form, "nudPizzaQty").Value     = 3;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        // Large x3 = 30.00 + Extra Cheese x3 = 2.25 -> subtotal 32.25
                        Assert.AreEqual(32.25m, cartState.GetTotals().Subtotal);
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }
```

- [ ] **Step 2: Add the end-to-end money + legacy-load tests**

In `OrderRepositoryTests.cs`, add:

```csharp
        [TestMethod]
        public void Submit_ToppedPizzaQty3_ReceiptShowsScaledTopping_AndPersistsScaledLine()
        {
            var repo = MakeRepo();
            var submission = new OrderSubmissionService(repo, new ReceiptWriter());

            var order = new Order { Customer = new Customer(), PaymentMethod = "Cash" };
            order.Items.Add(new OrderItem("Normal Crust Large Pizza", 3, 10.00m));
            order.Items.Add(new OrderItem("  Extra Cheese Toppings",  3, 0.75m)); // topping qty = pizza qty

            var submitted = submission.Submit(order);

            // Receipt shows the topping at qty 3 and scaled price 2.25
            StringAssert.Contains(submitted.ReceiptText, "  Extra Cheese Toppings");
            StringAssert.Contains(submitted.ReceiptText, "2.25");

            var reloaded = repo.LoadAll().Single(o => o.Id == submitted.Record.Id);
            var topping  = reloaded.Lines.Single(l => l.Item == "  Extra Cheese Toppings");
            Assert.AreEqual(3, topping.Quantity, "persisted topping quantity scaled");
            Assert.AreEqual(2.25m, topping.Price, "persisted topping line total scaled (0.75 x 3)");
        }

        [TestMethod]
        public void LegacyToppingRow_Quantity0_LoadsAndDisplaysStoredPriceUnchanged()
        {
            var repo = MakeRepo();
            var record = new OrderRecord
            {
                Id = "LEGACY01",
                OrderDate = DateTime.Now,
                CustomerName = "Legacy",
                Status = "Active",
                Lines = new List<OrderLineRecord>
                {
                    new OrderLineRecord { Item = "Normal Crust Large Pizza", Quantity = 1, Price = 10.00m },
                    new OrderLineRecord { Item = "  Pepperoni Toppings",      Quantity = 0, Price = 0.75m },
                },
            };
            repo.Save(record);

            var reloaded = repo.LoadAll().Single(o => o.Id == "LEGACY01");
            var legacyTopping = reloaded.Lines.Single(l => l.Item == "  Pepperoni Toppings");
            Assert.AreEqual(0, legacyTopping.Quantity, "stored quantity unchanged");
            Assert.AreEqual(0.75m, legacyTopping.Price, "stored price unchanged (not recomputed)");

            // History detail renders without error
            var text = WindowsFormsApplication3.OrderHistoryForm.BuildOrderDetailText(reloaded);
            StringAssert.Contains(text, "Pepperoni Toppings");
        }
```

- [ ] **Step 3: Add the CHANGELOG entry**

In `CHANGELOG.md`, add an `[Unreleased]` section above the most recent version heading:

```markdown
## [Unreleased]

### Fixed
- Toppings now scale with pizza quantity (money-correctness). Previously a topping was
  charged once regardless of pizza quantity (topping lines had Quantity 0), so e.g.
  "Large x3 + pepperoni" charged 1x pepperoni. Topping lines now carry the pizza quantity
  (priced toppingPrice x quantity), pizza-group Increase/Decrease keep base and toppings
  synchronized, and the public cart primitives are group-safe. Topping rows/receipt now
  show a quantity and scaled price; legacy persisted orders are unchanged. Resolves the
  topping-pricing question deferred (money-neutral) in Phase 3B-2a.
```

- [ ] **Step 4: Run the FULL suite**

Run: build, then `.\scripts\Run-Tests.ps1 -Configuration Debug`
Expected: full suite green. Confirm the count from the runner; do not hardcode elsewhere.

- [ ] **Step 5: Commit**

```powershell
git add "PizzaExpress.Tests/Tests/Form1CartWiringTests.cs" "PizzaExpress.Tests/Tests/OrderRepositoryTests.cs" "CHANGELOG.md"
git commit -m "test: topped-pizza qty scaling end to end (review/receipt/persist) + legacy load + changelog (Phase 3B-2a topping pricing)"
```

---

## Manual verification (not automated)

Build a Large pizza, set quantity 3, add a topping. Confirm the live total and order-review
total include the topping x3; submit and confirm the receipt shows the topping at qty 3
with 3x price, and Order History detail matches. In the cart, increase/decrease the pizza
and confirm base and topping move together. A qty-1 topped pizza and a drink behave as
before.

## Release (separate from this plan)

Ship v2.76.0 via the standard pattern (Release build + tests, coverage gate, portable
package smoke, version bump in AssemblyInfo.cs, README/CHANGELOG/CLAUDE/PROJECT_HANDOFF/
AGENTS updates, **plus the lifetime-doc section 8 roadmap-order update folded in**, annotated
tag, push, watch the release workflow). This batch also carries the previously-local
quantity smoke test `05462cc`. No DB migration. Because it changes money, the release
validation must confirm the end-to-end chain for a multi-quantity topped pizza.
