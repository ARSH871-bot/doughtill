# Phase 3B-1 -- Cart Line Notes (Chips + Free Text), End to End

Date: 2026-06-04
Status: Draft for review
Target version: v2.74.0 (candidate)

## Summary

Let an operator attach notes -- a set of predefined "chips" plus an optional free-text
note -- to any cart line, and carry those notes all the way through the system:
shown in the Order Review list (`lvOrder`), printed on the receipt, and persisted in
saved order history. The cart backend already stores notes per line
(`CartLine.NoteChips`, `CartLine.FreeTextNote`, `CartStateService.ToggleNoteChip` /
`SetFreeTextNote`); this phase adds the entry UI, a canonical formatter, and the
persistence/receipt/history plumbing.

This is the first half of Phase 3B. The second half -- editing a pizza's
size/crust/toppings with a live price-difference (`BeginEdit`/`SaveEdit`) -- is a
separate design (3B-2) because the cart represents a pizza as a base line plus sibling
topping lines, which the line-scoped edit-session API does not yet model. Notes do not
hit that wrinkle: notes attach per `CartLine`, so a pizza's notes ride on its base line.

## Locked Decisions (from brainstorming)

- **lvOrder rendering:** notes appear as an indented child sub-row under their line,
  matching the existing indented-topping-row convention. Display-only.
- **Scope:** full end to end -- CartState -> `OrderItem.Notes` -> `OrderLines.Notes`
  column -> receipt -> order history.
- **Entry surface:** a modal `LineNotesDialog` (chip toggles + free-text box +
  OK/Cancel), modelled on `ReceiptOptionsDialog`. Triggered from a new `lvOrder`
  right-click "Edit notes..." item.
- **Chip vocabulary:** a 6-item starter set, defined in `AppConfig.NoteChips`:
  `No onion`, `Extra hot`, `Light cheese`, `Well done`, `Cut in squares`,
  `Allergy alert`. (`Allergy alert` is a high-visibility flag; specifics go in free
  text.)
- **Canonical notes string:** chips joined by `", "`, then if free text is present,
  ` - ` (ASCII hyphen with single spaces, never an em dash) followed by the free text.
- **Apply semantics:** `LineNotesDialog` returns final state; `Form1` applies it via a
  new additive `ICartStateService.SetNoteChips(lineId, chips)` (replace) plus the
  existing `SetFreeTextNote`. The dialog never mutates cart state directly.

## Scope

In scope:
- `AppConfig.NoteChips` predefined chip list.
- `NoteFormatter` -- canonical, single-source formatter for the notes string.
- `LineNotesDialog` -- modal chip + free-text editor (returns state, no side effects).
- `ICartStateService.SetNoteChips(lineId, chips)` -- additive replace-set method.
- Form1: "Edit notes..." `lvOrder` context-menu item; indented note sub-row rendering
  in `RefreshLvOrderFromCartState`.
- `OrderItem.Notes` and `OrderLineRecord.Notes`; `BuildOrderRecord` copies notes.
- `DatabaseMigrator`: `OrderLines.Notes` column (baseline `CREATE TABLE` + migration
  `0005_AddOrderLineNotes`).
- `OrderRepository`: Save INSERT and Load SELECT carry `Notes`.
- `ReceiptWriter`: indented note line under its item when notes present.
- `OrderHistoryForm`: show notes on the line in the order-detail view.

Out of scope (later phases):
- 3B-2: editing pizza size/crust/toppings + live price-difference (`BeginEdit`/`SaveEdit`).
- Queryable/structured note chips in the database (we persist the flattened string only).
- Per-chip pricing (chips are operator instructions, not priced).
- Editing notes on the persisted historical order (notes are captured at submit time).

## Canonical format (pinned)

`NoteFormatter.Format(IReadOnlyList<string> chips, string freeText)` is the single
source of truth and owns all of: trimming, empty filtering, chip ordering preservation,
and the exact separator.

Rules:
- Chips: trim each; drop null/empty/whitespace-only; **preserve given order** (do not
  sort or dedupe-reorder). Join with `", "`.
- Free text: trim; treat null/whitespace-only as absent.
- Combine:
  - chips only            -> `"No onion, Extra hot"`
  - free text only        -> `"ring on arrival"`
  - chips + free text     -> `"No onion, Extra hot - ring on arrival"`
  - neither               -> `""` (empty string)
- Separator between chips and free text is exactly `" - "` (space, ASCII hyphen,
  space). No em dash anywhere.

A line whose formatted notes are empty produces **no** lvOrder sub-row, **no** receipt
note line, and an empty/omitted history note. Notes are strictly additive: an order with
no notes renders exactly as it does today.

## Architecture and data flow

```
LineNotesDialog (modal: chip toggles + free-text, returns {chips, freeText})
        | Form1 applies on OK:
        |   _cartState.SetNoteChips(lineId, chips)
        |   _cartState.SetFreeTextNote(lineId, freeText)
        v
   CartLine.NoteChips / CartLine.FreeTextNote   (single backing state)
        |
        |  NoteFormatter.Format(chips, freeText)  -> canonical string
        |
   +----+-------------------------------+-------------------------------+
   v                                    v                               v
 lvOrder indented sub-row        OrderItem.Notes                 (no separate
 (RefreshLvOrderFromCartState;   (set in Form1.BuildOrderItemsFromCartState)   path)
  Tag = parent CartLine.Id)              |
                                         | order.Items flows to BOTH:
                          +--------------+---------------+
                          v                              v
                  ReceiptWriter.Build            CheckoutWorkflowService.BuildOrderRecord
                  (indented note line            -> OrderLineRecord.Notes
                   under the item)               -> OrderRepository.Save
                                                    -> OrderLines.Notes column
                                                 -> OrderRepository.Load
                                                    -> OrderHistoryForm shows note
```

Because `ReceiptWriter.Build` and `BuildOrderRecord` both read from `order.Items`, the
printed receipt and the persisted line take their notes from the same `OrderItem.Notes`
field -- they cannot diverge.

## Components and changes

1. **`AppConfig.NoteChips`** (new): `IReadOnlyList<string>` with the 6 starter chips, in
   display order. Single place to evolve the vocabulary.

2. **`NoteFormatter`** (new, `Services/` static class): implements the pinned format
   rules above. Pure, no dependencies, fully unit-tested.

3. **`ICartStateService` / `CartStateService`**: add
   `void SetNoteChips(Guid lineId, IEnumerable<string> chips)` -- replaces the line's
   `NoteChips` list (trim + drop empties, preserve order, no dedupe surprises), raises
   `Mutated`. Existing `ToggleNoteChip` / `SetFreeTextNote` unchanged.

4. **`LineNotesDialog`** (new Form, `Forms/`): constructed with the line's display name,
   current chips, current free text, and the available chip set (`AppConfig.NoteChips`).
   Renders a chip toggle per available chip (pre-toggled to current state) plus a
   multiline free-text box. Exposes `SelectedChips` and `FreeText` and a dialog result.
   It does **not** touch `CartStateService` -- it only returns state via OK; Cancel
   discards. An internal/test-friendly constructor mirrors existing dialog patterns.

5. **`Form1`**:
   - New `lvOrder` context-menu item "Edit notes..." (Name `menuEditNotes`), placed with
     the Phase 3A items; enabled only on a valid line selection (extend the existing
     `Opening` handler). Opens `LineNotesDialog` for the selected `CartLine`; on OK calls
     `SetNoteChips` + `SetFreeTextNote`, then `RefreshLvOrderFromCartState` +
     `UpdateStatusBar`.
   - `RefreshLvOrderFromCartState`: after adding a line's row, if
     `NoteFormatter.Format(line.NoteChips, line.FreeTextNote)` is non-empty, add an
     indented child `ListViewItem` (e.g. `"  - " + formatted`) whose `Tag` is the parent
     `CartLine.Id`. Sub-rows are display-only; Phase 3A handlers already act on the Tag
     Guid, so actions route to the parent line.
   - `BuildOrderItemsFromCartState`: set
     `OrderItem.Notes = NoteFormatter.Format(line.NoteChips, line.FreeTextNote)`.

6. **`OrderItem`**: add `string Notes { get; set; } = string.Empty;` (does not affect
   `TotalPrice`). Constructors unchanged; Notes set via property.

7. **`OrderLineRecord`**: add `string Notes { get; set; } = string.Empty;`.
   `CheckoutWorkflowService.BuildOrderRecord` sets `Notes = item.Notes`. If a second
   `OrderLineRecord`-building path is active (e.g. in `OrderSubmissionService`), it must
   set `Notes` too -- the end-to-end test below is the backstop.

8. **`DatabaseMigrator`**:
   - Baseline `EnsureCoreTables`: add `Notes TEXT` to the `OrderLines` `CREATE TABLE`.
   - New migration `0005_AddOrderLineNotes` using `EnsureColumnExists(conn,
     "OrderLines", "Notes", "ALTER TABLE OrderLines ADD COLUMN Notes TEXT;")` so existing
     databases gain the column. (Both, matching the `Status`/`Discount` precedent.)

9. **`OrderRepository`**:
   - Save: `INSERT INTO OrderLines (OrderId, Item, Quantity, Price, Notes) VALUES (..., @Notes)`;
     include `l.Notes` in the projection.
   - Load (`LoadOrderLines`): `SELECT OrderId, Item, Quantity, Price, Notes ...`; add
     `Notes` to the private `LineRow` and to the `OrderLineRecord` projection.
   - `Notes` reads as `null` for legacy rows -> normalize to `string.Empty` on load.

10. **`ReceiptWriter.Build`**: after printing an item line, if `item.Notes` is non-empty,
    append an indented note line beneath it (e.g. `"    - " + item.Notes`), so prep
    instructions sit directly under the line they modify. No change when notes are empty.

11. **`OrderHistoryForm`**: render the line's `Notes` in the order-detail line display
    (exact control identified during planning). Empty notes change nothing.

## Error handling / edge cases

- No selection / right-click on empty space: "Edit notes..." disabled by the `Opening`
  handler (same guard as Phase 3A items).
- Dialog Cancel: no mutation, no refresh.
- Empty result (all chips cleared, blank free text): `SetNoteChips([])` +
  `SetFreeTextNote("")` -> formatted notes empty -> sub-row/receipt/history note all
  disappear.
- Legacy DB rows / legacy in-memory orders: `Notes` null -> normalized to empty; no
  sub-row or receipt line. Backward compatible.
- Note sub-row selected then Remove/Increment/etc.: Tag is the parent Guid, so the action
  targets the parent line (acceptable and consistent).
- Very long free text: stored verbatim; receipt column is text, wrapping handled by the
  existing receipt rendering (no truncation of persisted data).

## Testing

- `NoteFormatterTests` (unit, no STA): pin all four format cases + trimming + empty-chip
  filtering + order preservation + the exact `" - "` separator (assert no em dash).
- `CartStateServiceTests`: `SetNoteChips` replaces the list, preserves order, drops
  empties, raises `Mutated`.
- `LineNotesDialogTests` (STA smoke): construct with current chips/text, toggle a chip,
  set free text, OK -> `SelectedChips`/`FreeText` reflect input; Cancel -> dialog result
  is Cancel and no state leaks.
- `Form1` smoke (extend `Form1CartWiringTests`): fire "Edit notes..." (reflection, by
  Name) with an injected/auto-closed dialog or by invoking the apply path -> CartLine
  notes updated and an indented sub-row appears with `Tag` = parent Guid.
- `ReceiptWriterTests`: item with notes -> indented note line present and correctly
  placed; item without notes -> output unchanged (byte-for-byte aside from already
  normalized dynamic fields).
- `OrderRepository` round-trip test: Save an order whose line has notes -> Load -> the
  `Notes` string survives; legacy row (no Notes) loads as empty.
- End-to-end (the project's money/persistence rule): build an order, add notes via the
  dialog, submit -> receipt shows the note -> reload from history -> the persisted line
  shows the same note string. (Headless-safe: drive via services/reflection, never a
  real mouse.)

Run full suite via `.\scripts\Run-Tests.ps1 -Configuration Debug` (full suite, not just
a filter -- Phase 3A's lesson). Test count grows; confirm the actual number from the
runner rather than hardcoding it.

## Validation (manual, not automated)

Because this touches persisted order content and the receipt, validate end to end by
hand once built: order with notes -> Order Review sub-row -> receipt note line ->
persisted history note -> reporting unaffected (notes are not priced). Confirm an order
with no notes is unchanged from today.

## Release

Standard release pattern (Release build + tests, coverage gate, portable package smoke,
version bump to 2.74.0 in `AssemblyInfo.cs`, CHANGELOG/README/CLAUDE/PROJECT_HANDOFF/
AGENTS updates, annotated tag, push, watch the release workflow). Because this adds a DB
migration, explicitly verify a fresh DB and an upgraded legacy DB both work.

## Housekeeping

- Add `.superpowers/` to `.gitignore` (local visual-companion state, not product code) in
  this spec's commit.
