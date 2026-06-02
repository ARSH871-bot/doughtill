# Phase 3A -- Cart Line Quick Actions Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Surface the existing `CartStateService` Increment / Decrement / DuplicateLine capabilities as right-click context-menu actions on the `lvOrder` order list, with deterministic right-click targeting and a greyed-out "Decrease" at qty 1.

**Architecture:** Pure UI wiring in `Form1.cs`. The cart backend (`CartStateService`) already implements every action and is unit-tested; this plan only adds named `ToolStripMenuItem`s and event handlers that call the service and then call the existing `RefreshLvOrderFromCartState()` + `UpdateStatusBar()`. No backend, model, or persistence changes. Coverage is via the established STA + reflection smoke-test pattern in `Form1CartWiringTests.cs`.

**Tech Stack:** C# WinForms (.NET Framework 4.8), MSTest + NSubstitute, test runner `.\scripts\Run-Tests.ps1`.

**Reference spec:** `docs/superpowers/specs/2026-05-30-phase-3a-cart-line-actions-design.md`

**Hard constraints (from AGENTS.md / CLAUDE.md):**
- Run tests ONLY via `.\scripts\Run-Tests.ps1 -Configuration Debug` (never `dotnet test`). Filter with `-TestCaseFilter "FullyQualifiedName~ClassName"`.
- No Co-Authored-By trailers in commits.
- No non-ASCII characters added to PowerShell/YAML; no UTF-8 BOM in sources.
- Commit locally only. Do NOT push (push to master is user-gated).

---

## File Structure

- Modify: `WindowsFormsApplication3/Form1.cs` -- the `_lvContextMenu` construction region (currently ~lines 293-310). All production changes live here.
- Modify/Test: `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs` -- update one existing test, add three new tests.
- Modify: `CHANGELOG.md` -- add an `[Unreleased]` entry.

No new files. The change is deliberately confined to one cohesive UI region plus its test file.

---

## Task 1: Harden the Remove test to a Name-based lookup (no behavior change)

Inserting new items above "Remove" will shift its index, so the existing
`ContextMenuRemove_UpdatesCartState_AndLvOrder` test (which grabs `ctxMenu.Items[0]`)
must locate Remove by `Name` first. This task makes that change in isolation and
keeps the suite green before any feature work.

**Files:**
- Modify: `WindowsFormsApplication3/Form1.cs` (give the existing Remove item a `Name`)
- Test: `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs` (switch lookup to `Name`)

- [ ] **Step 1: Give the existing Remove menu item a Name**

In `Form1.cs`, find this line inside the `_lvContextMenu` region:

```csharp
            var menuRemove = new ToolStripMenuItem("Remove selected item");
```

Replace it with:

```csharp
            var menuRemove = new ToolStripMenuItem("Remove selected item") { Name = "menuRemoveItem" };
```

- [ ] **Step 2: Update the existing Remove test to look up by Name**

In `Form1CartWiringTests.cs`, inside `ContextMenuRemove_UpdatesCartState_AndLvOrder`,
find:

```csharp
                        var menuRemove = (ToolStripMenuItem)ctxMenu.Items[0];
```

Replace it with:

```csharp
                        var menuRemove = (ToolStripMenuItem)ctxMenu.Items.Find("menuRemoveItem", false)[0];
```

- [ ] **Step 3: Run the cart-wiring tests and confirm still green**

Run:

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~Form1CartWiringTests"
```

Expected: all 5 existing `Form1CartWiringTests` pass (Remove now located by Name).

- [ ] **Step 4: Commit**

```powershell
git add "WindowsFormsApplication3/Form1.cs" "PizzaExpress.Tests/Tests/Form1CartWiringTests.cs"
git commit -m "test: locate lvOrder Remove menu item by Name (prep for Phase 3A)"
```

---

## Task 2: Add quantity steppers + duplicate (TDD)

Write the three new smoke tests first, watch them fail, then replace the
`_lvContextMenu` region with the full quick-actions block.

**Files:**
- Test: `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs` (add 3 tests)
- Modify: `WindowsFormsApplication3/Form1.cs` (rebuild the `_lvContextMenu` region)

- [ ] **Step 1: Write the three failing tests**

In `Form1CartWiringTests.cs`, add these three methods inside the class (after the
existing tests, before the `// Helpers` region). They use only the helpers and
imports already present in the file (`System.Linq`, `System.Reflection`,
`System.ComponentModel` is referenced by fully-qualified name below).

```csharp
        // ── Phase 3A: Increase quantity ───────────────────────────────────────────

        [TestMethod]
        public void ContextMenuIncrease_RaisesQuantityAndTotal()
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
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;
                        WinFormsTestHelper.PumpEvents();
                        Guid id = (Guid)lvOrder.Items[0].Tag;

                        int     qtyBefore   = cartState.Lines.First(l => l.Id == id).Quantity;
                        decimal totalBefore = cartState.GetTotals().Total;

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var menuIncrease = (ToolStripMenuItem)ctxMenu.Items.Find("menuIncreaseQty", false)[0];
                        var onClick = typeof(ToolStripItem).GetMethod(
                            "OnClick", BindingFlags.NonPublic | BindingFlags.Instance);
                        onClick.Invoke(menuIncrease, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(qtyBefore + 1, cartState.Lines.First(l => l.Id == id).Quantity,
                            "Increase quantity should raise the line quantity by 1.");
                        Assert.IsTrue(cartState.GetTotals().Total > totalBefore,
                            "Increase quantity should raise the cart total.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Phase 3A: Decrease quantity (floors at 1, greys out at qty 1) ──────────

        [TestMethod]
        public void ContextMenuDecrease_FloorsAtOne_AndGreysOutAtQtyOne()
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
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;
                        WinFormsTestHelper.PumpEvents();
                        Guid id = (Guid)lvOrder.Items[0].Tag;

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var menuDecrease = (ToolStripMenuItem)ctxMenu.Items.Find("menuDecreaseQty", false)[0];
                        var onOpening = typeof(ToolStripDropDown).GetMethod(
                            "OnOpening", BindingFlags.NonPublic | BindingFlags.Instance);
                        var onClick = typeof(ToolStripItem).GetMethod(
                            "OnClick", BindingFlags.NonPublic | BindingFlags.Instance);

                        // At qty 1, Decrease is greyed out.
                        onOpening.Invoke(ctxMenu, new object[] { new System.ComponentModel.CancelEventArgs() });
                        Assert.IsFalse(menuDecrease.Enabled, "Decrease should be disabled at qty 1.");

                        // Raise to qty 2, then Decrease is enabled and floors back to 1.
                        cartState.Increment(id);
                        WinFormsTestHelper.PumpEvents();
                        onOpening.Invoke(ctxMenu, new object[] { new System.ComponentModel.CancelEventArgs() });
                        Assert.IsTrue(menuDecrease.Enabled, "Decrease should be enabled at qty 2.");

                        onClick.Invoke(menuDecrease, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(1, cartState.Lines.First(l => l.Id == id).Quantity,
                            "Decrease should reduce qty 2 -> 1.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        // ── Phase 3A: Duplicate line ───────────────────────────────────────────────

        [TestMethod]
        public void ContextMenuDuplicate_AddsMatchingLine()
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
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;
                        WinFormsTestHelper.PumpEvents();
                        Guid id = (Guid)lvOrder.Items[0].Tag;

                        var src       = cartState.Lines.First(l => l.Id == id);
                        string srcName = src.Name;
                        int    srcQty  = src.Quantity;
                        int    countBefore = cartState.Lines.Count;

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var menuDuplicate = (ToolStripMenuItem)ctxMenu.Items.Find("menuDuplicateLine", false)[0];
                        var onClick = typeof(ToolStripItem).GetMethod(
                            "OnClick", BindingFlags.NonPublic | BindingFlags.Instance);
                        onClick.Invoke(menuDuplicate, new object[] { EventArgs.Empty });
                        WinFormsTestHelper.PumpEvents();

                        Assert.AreEqual(countBefore + 1, cartState.Lines.Count,
                            "Duplicate should add exactly one line.");
                        Assert.IsTrue(
                            cartState.Lines.Any(l => l.Id != id && l.Name == srcName && l.Quantity == srcQty),
                            "Duplicate should add a line matching the source's Name and Quantity with a new Id.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }
```

- [ ] **Step 2: Run the new tests and verify they FAIL**

Run:

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~Form1CartWiringTests"
```

Expected: the 3 new tests FAIL (e.g. `IndexOutOfRangeException` / null from
`ctxMenu.Items.Find("menuIncreaseQty", false)[0]` because the items do not exist
yet). The 5 prior tests still pass.

- [ ] **Step 3: Replace the `_lvContextMenu` region with the full quick-actions block**

In `Form1.cs`, replace the entire current context-menu region. The current block
(after Task 1) is:

```csharp
            // ── ListView right-click: Remove selected item ─────────────────────
            _lvContextMenu = new ContextMenuStrip();
            var menuRemove = new ToolStripMenuItem("Remove selected item") { Name = "menuRemoveItem" };
            menuRemove.Click += (s, ev) =>
            {
                if (lvOrder.SelectedItems.Count > 0)
                {
                    var lvi = lvOrder.SelectedItems[0];
                    if (lvi.Tag is Guid lineId)
                        _cartState.RemoveLine(lineId);
                    else
                        lvOrder.Items.Remove(lvi);  // fallback if Tag not set
                    RefreshLvOrderFromCartState();
                    UpdateStatusBar();
                }
            };
            _lvContextMenu.Items.Add(menuRemove);
            lvOrder.ContextMenuStrip = _lvContextMenu;
```

Replace it with (keeps the existing Remove handler verbatim; adds the three actions,
the separator, the `Opening` grey-out, and the `MouseDown` targeting):

```csharp
            // ── ListView right-click: per-line quick actions + Remove (Phase 3A) ──
            _lvContextMenu = new ContextMenuStrip();

            // Shared shape: act on the selected line's Guid, then re-render + status.
            Action<Action<Guid>> runOnSelectedLine = act =>
            {
                if (lvOrder.SelectedItems.Count > 0
                    && lvOrder.SelectedItems[0].Tag is Guid lineId)
                {
                    act(lineId);
                    RefreshLvOrderFromCartState();
                    UpdateStatusBar();
                }
            };

            var menuIncrease  = new ToolStripMenuItem("Increase quantity") { Name = "menuIncreaseQty" };
            menuIncrease.Click  += (s, ev) => runOnSelectedLine(id => _cartState.Increment(id));

            var menuDecrease  = new ToolStripMenuItem("Decrease quantity") { Name = "menuDecreaseQty" };
            menuDecrease.Click  += (s, ev) => runOnSelectedLine(id => _cartState.Decrement(id));

            var menuDuplicate = new ToolStripMenuItem("Duplicate line") { Name = "menuDuplicateLine" };
            menuDuplicate.Click += (s, ev) => runOnSelectedLine(id => _cartState.DuplicateLine(id));

            var menuRemove = new ToolStripMenuItem("Remove selected item") { Name = "menuRemoveItem" };
            menuRemove.Click += (s, ev) =>
            {
                if (lvOrder.SelectedItems.Count > 0)
                {
                    var lvi = lvOrder.SelectedItems[0];
                    if (lvi.Tag is Guid lineId)
                        _cartState.RemoveLine(lineId);
                    else
                        lvOrder.Items.Remove(lvi);  // fallback if Tag not set
                    RefreshLvOrderFromCartState();
                    UpdateStatusBar();
                }
            };

            _lvContextMenu.Items.Add(menuIncrease);
            _lvContextMenu.Items.Add(menuDecrease);
            _lvContextMenu.Items.Add(menuDuplicate);
            _lvContextMenu.Items.Add(new ToolStripSeparator());
            _lvContextMenu.Items.Add(menuRemove);

            // Grey out actions when there is no valid line selection; "Decrease" also
            // greys at qty 1 (backend Decrement floors at 1, so a click would be a no-op).
            _lvContextMenu.Opening += (s, ev) =>
            {
                bool hasSel = lvOrder.SelectedItems.Count > 0
                              && lvOrder.SelectedItems[0].Tag is Guid;
                menuIncrease.Enabled  = hasSel;
                menuDecrease.Enabled  = hasSel;
                menuDuplicate.Enabled = hasSel;
                menuRemove.Enabled    = hasSel;
                if (hasSel && lvOrder.SelectedItems[0].Tag is Guid selId)
                {
                    int qty = 0;
                    foreach (var line in _cartState.Lines)
                        if (line.Id == selId) { qty = line.Quantity; break; }
                    if (qty > 0) menuDecrease.Enabled = qty > 1;
                }
            };

            // Right-click should target the row under the cursor: WinForms ListView
            // does not change selection on right-click by default.
            lvOrder.MouseDown += (s, ev) =>
            {
                if (ev.Button == MouseButtons.Right)
                {
                    var hit = lvOrder.GetItemAt(ev.X, ev.Y);
                    if (hit != null) hit.Selected = true;
                }
            };

            lvOrder.ContextMenuStrip = _lvContextMenu;
```

Note: the `Opening` handler uses a `foreach` lookup rather than the spec's
illustrative `FirstOrDefault`, because `Form1.cs` does not import `System.Linq` and
this avoids touching the using block.

- [ ] **Step 4: Run the cart-wiring tests and verify all pass**

Run:

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~Form1CartWiringTests"
```

Expected: all 8 `Form1CartWiringTests` pass (5 existing + 3 new).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Form1.cs" "PizzaExpress.Tests/Tests/Form1CartWiringTests.cs"
git commit -m "feat: lvOrder right-click quantity steppers + duplicate (Phase 3A)"
```

---

## Task 3: Changelog entry + full-suite verification

**Files:**
- Modify: `CHANGELOG.md` (add an `[Unreleased]` entry)

- [ ] **Step 1: Add a CHANGELOG `[Unreleased]` entry**

Open `CHANGELOG.md`. Under the `## [Unreleased]` heading (create it directly above
the most recent version heading if it does not exist), add:

```markdown
### Added
- Order Review list (`lvOrder`) right-click actions: increase quantity, decrease
  quantity (greyed out at qty 1), and duplicate a line. Right-click now selects the
  row under the cursor. Backed by the existing `CartStateService`; no pricing or
  persistence changes.
```

Match the existing `CHANGELOG.md` heading style exactly (check the file first; do
not introduce non-ASCII characters).

- [ ] **Step 2: Run the full Debug suite**

Run:

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: full suite green. Prior baseline was 571 passing; this plan adds 3 tests,
so expect 574 passing. Confirm the actual number against the runner output rather
than hardcoding it elsewhere.

- [ ] **Step 3: Commit**

```powershell
git add "CHANGELOG.md"
git commit -m "docs: changelog entry for Phase 3A cart line quick actions"
```

---

## Manual Verification (not automated)

The `MouseDown` hit-testing path and the visual grey-out are deliberately not
automated (live mouse hit-testing is the brittle WinForms automation the project
forbids). After the tasks above, verify by hand in a Debug run:

1. Build an order and switch to the Order Review tab.
2. Right-click a row -> it becomes selected; the menu shows Increase / Decrease /
   Duplicate / ---- / Remove.
3. Increase: quantity and the status-bar total rise. Decrease: they fall.
4. At qty 1, "Decrease quantity" is greyed out.
5. Duplicate: a matching second line appears; total rises accordingly.
6. Right-click empty space below the rows: all items are greyed out.
7. End-to-end money check (project rule): adjust quantities, then confirm the
   live total -> order review -> receipt -> persisted history -> reporting all
   reflect the adjusted quantities.

## Release (separate from this plan)

Shipping v2.73.0 follows the standard release pattern in `CLAUDE.md` (Release build +
tests, coverage gate, portable package smoke, version bump in `AssemblyInfo.cs`,
docs updates, annotated tag, push, watch the release workflow). Not part of these
implementation tasks.
