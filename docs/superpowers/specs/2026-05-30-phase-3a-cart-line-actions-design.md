# Phase 3A -- Cart Line Quick Actions (Quantity Steppers + Duplicate)

Date: 2026-05-30
Status: Draft for review
Target version: v2.73.0 (candidate)

## Summary

Surface three already-implemented `CartStateService` capabilities in the `lvOrder`
right-click context menu on the Order Review tab: increase quantity, decrease
quantity, and duplicate a line. No backend changes -- `Increment`, `Decrement`,
and `DuplicateLine` already exist and are unit-tested. This is a thin UI-wiring
increment that reuses the exact pattern of the existing "Remove selected item"
context-menu handler.

The two larger capabilities -- the edit session (`BeginEdit`/`SaveEdit`/`CancelEdit`)
and notes (`ToggleNoteChip`/`SetFreeTextNote`) -- are explicitly deferred to a
separate Phase 3B with its own design pass. They need new UI surfaces (a modal or
inline edit panel, a chip picker, a live price-difference display) and do not
belong in this increment.

## Scope

In scope:
- Add "Increase quantity", "Decrease quantity", and "Duplicate line" items to the
  existing `lvOrder` context menu (`_lvContextMenu`), above the existing
  "Remove selected item" item, separated by a divider.
- Each action reads the selected `ListViewItem`'s `Tag` (a `CartLine.Id` Guid),
  calls the matching `CartStateService` method, then calls
  `RefreshLvOrderFromCartState()` and `UpdateStatusBar()` -- identical to the
  existing Remove handler.
- "Decrease quantity" is disabled (greyed out) when the selected line's
  `Quantity == 1`, driven by the menu's `Opening` event. This is honest feedback:
  the backend `Decrement` floors at 1, so a click would otherwise appear to do
  nothing.
- Name each context-menu item so tests can locate it by `Name` rather than index.
- Update the existing `ContextMenuRemove_UpdatesCartState_AndLvOrder` test to find
  the Remove item by `Name` instead of `Items[0]` (the index shifts once new items
  are inserted above it).

Out of scope (Phase 3B):
- Edit session UI (size/crust/toppings/qty editing via `BeginEdit`/`SaveEdit`).
- Note chips and free-text notes UI.
- Inline +/- buttons or a `DataGridView` rewrite of `lvOrder` (WinForms `ListView`
  cannot host child controls without owner-draw + manual hit-testing; rejected as
  out of proportion to the value).

## Why context menu, not inline buttons

`lvOrder` is a `ListView` in Details view. WinForms `ListView` does not host child
controls in cells, so inline +/- buttons would require either owner-draw plus
manual hit-testing or replacing the control with `DataGridView`. Both are a real
surface rewrite with regression risk, against the project's "shrink Form1, ship
incrementally" grain. The context menu reuses a proven, already-tested handler
shape and keeps each new action to roughly three lines.

## Interaction model

```
Tab 2 -- Order Review:  lvOrder
+--------------------------------------------+------+---------+
| Item                                       | Qty  |   Price |
+--------------------------------------------+------+---------+
| Large Normal Pizza                         |  1   |   10.00 |  <- right-click
| Coke - Can                                 |  2   |    2.90 |
+--------------------------------------------+------+---------+

  right-click a line  ->
  +------------------------------+
  |  Increase quantity           |  -> _cartState.Increment(id)
  |  Decrease quantity           |  -> _cartState.Decrement(id)  (greyed at qty 1)
  |  Duplicate line              |  -> _cartState.DuplicateLine(id)
  |  --------------------------- |
  |  Remove selected item        |  -> _cartState.RemoveLine(id)  (existing)
  +------------------------------+

  every action -> RefreshLvOrderFromCartState() + UpdateStatusBar()
```

Selection behavior: WinForms `ListView` does NOT reliably change the selection on a
right-click (it selects on left-click). The existing Remove handler has shipped on
the implicit assumption that the intended row is already selected; with Increment,
Decrement, and Duplicate, acting on the wrong line is more confusing than for
Remove, so this increment makes targeting deterministic: a `lvOrder.MouseDown`
handler selects the row under the cursor on a right-click (`MouseButtons.Right`,
via `lvOrder.GetItemAt(e.X, e.Y)`) before the context menu opens. This also hardens
the existing Remove action. All handlers still guard on `SelectedItems.Count > 0`
and `lvi.Tag is Guid`, mirroring the existing Remove handler.

## Components and changes

All changes are in `WindowsFormsApplication3/Form1.cs`, in the region that builds
`_lvContextMenu` (currently around lines 293-310), plus one test-file update.

1. Build the new menu items with explicit `Name` values, e.g.:
   - `menuIncrease` (Name `"menuIncreaseQty"`), text "Increase quantity"
   - `menuDecrease` (Name `"menuDecreaseQty"`), text "Decrease quantity"
   - `menuDuplicate` (Name `"menuDuplicateLine"`), text "Duplicate line"
   - a `ToolStripSeparator`
   - existing `menuRemove` (give it Name `"menuRemoveItem"`)

   Insert order: Increase, Decrease, Duplicate, separator, Remove.

2. Each handler follows the existing Remove shape:
   ```
   if (lvOrder.SelectedItems.Count > 0
       && lvOrder.SelectedItems[0].Tag is Guid lineId)
   {
       _cartState.<Increment|Decrement|DuplicateLine>(lineId);
       RefreshLvOrderFromCartState();
       UpdateStatusBar();
   }
   ```

3. Disable "Decrease quantity" at qty 1 via the menu's `Opening` event:
   ```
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
           var line = _cartState.Lines.FirstOrDefault(l => l.Id == selId);
           if (line != null) menuDecrease.Enabled = line.Quantity > 1;
       }
   };
   ```
   (Enabling all items only on a valid selection also hardens the existing Remove
   against a right-click on empty space with a stale selection.)

4. Make right-click targeting deterministic with a `lvOrder.MouseDown` handler:
   ```
   lvOrder.MouseDown += (s, ev) =>
   {
       if (ev.Button == MouseButtons.Right)
       {
           var hit = lvOrder.GetItemAt(ev.X, ev.Y);
           if (hit != null) hit.Selected = true;
       }
   };
   ```
   Combined with the `Opening` handler above, a right-click on empty space leaves no
   valid selection and all items are disabled; a right-click on a row selects exactly
   that row before the menu opens.

## Data flow

`lvOrder` row -> `lvi.Tag` (Guid) -> `CartStateService.<method>(id)` ->
service raises `Mutated` and mutates `_lines` -> `RefreshLvOrderFromCartState()`
re-renders rows from `_cartState.Lines` -> `UpdateStatusBar()` recomputes the
item count and GST-inclusive total via `_cartState.GetTotals()`.

No new state is introduced in `Form1`; the service remains the single source of
truth for cart lines and totals.

## Error handling / edge cases

- No selection, or right-click on empty space: all custom items are disabled by the
  `Opening` handler, so nothing fires.
- `Tag` not a Guid: handlers guard with `is Guid`; no-op (matches existing Remove
  fallback intent).
- Decrease at qty 1: item is greyed out, so it cannot be invoked from the UI.
  (Backend `Decrement` also floors at 1 as a safety net.)
- Duplicate: appends a new line with a fresh Guid and copied fields (handled by the
  service); the new line renders on the next refresh.

## Testing

Extend `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs`, reusing its established
STA + reflection pattern (`WinFormsTestHelper.RunInSta`, build a `Form1` with an
injected `CartStateService`, Confirm an order, then invoke menu items via
`ToolStripItem.OnClick` reflection). Locate menu items by `Name` via
`ctxMenu.Items.Find(name, false)` or by iterating `Items`.

New tests:
1. `ContextMenuIncrease_RaisesQuantityAndTotal` -- select line, fire Increase,
   assert the line's `Quantity` increased by 1 and the status-bar total rose.
2. `ContextMenuDecrease_FloorsAtOne` -- with a qty-1 line, fire the `Opening`
   handler and assert `menuDecreaseQty.Enabled == false`; with a qty-2 line, fire
   Decrease and assert quantity drops to 1.
3. `ContextMenuDuplicate_AddsMatchingLine` -- select a line, fire Duplicate, assert
   `cartState.Lines.Count` increased by 1 and a line matching the source's Name and
   Quantity exists with a different `Id`.

Updated test:
4. `ContextMenuRemove_UpdatesCartState_AndLvOrder` -- change the lookup from
   `ctxMenu.Items[0]` to a `Name`-based lookup of `"menuRemoveItem"` so it survives
   the new items being inserted above it.

The `MouseDown` right-click-to-select handler is intentionally NOT covered by an
automated test: simulating real mouse coordinates / hit-testing in headless CI is
exactly the brittle WinForms automation the project rule warns against. Its effect
is verified in the manual validation pass below. The smoke tests above set
`lvi.Selected = true` directly and invoke the menu handlers via reflection, so they
exercise the service wiring without depending on mouse simulation.

Full suite run via `.\scripts\Run-Tests.ps1 -Configuration Debug`. Expected: prior
571 + 3 new = 574 passing (exact count to be confirmed against the live tree at
implementation time, not hardcoded prematurely).

## Validation (manual)

Because this changes cart quantities and therefore totals, validate end to end per
the project rule: live total -> order review -> receipt -> persisted history ->
reporting. Specifically: build an order, increase/decrease/duplicate lines on the
Order Review tab, confirm the status-bar total and the subsequent receipt and
persisted order reflect the adjusted quantities. Also verify right-click targeting:
right-click a non-selected row and confirm the menu acts on that row (not a
previously selected one), and that "Decrease quantity" is greyed out at qty 1.

## Release

Standard release pattern (Release build + tests, coverage gate, portable package
smoke, version bump in `AssemblyInfo.cs`, CHANGELOG/README/CLAUDE/PROJECT_HANDOFF
updates, tag `v2.73.0`, push, watch the release workflow). Coverage is already at
a plateau; the new handlers are thin and covered by the three smoke tests.

## Open questions

None blocking. Phase 3B (edit session + notes) will be designed separately.
