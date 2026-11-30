# Phase 3B-2b: Edit Pizza - Design

Approved by the owner on 2026-11-30 (design proposed in session; owner replied "okay").
Builds on v2.77.0 (`77f1fcc`). Strategy reference: `docs/LIFETIME_PRODUCT_STRATEGY.md` sections 6-7.

## Intent

A counter operator who added the wrong pizza (size, crust, toppings or quantity) must be able
to fix it in place instead of deleting it and rebuilding the order. This is FR-002/FR-003/FR-004
in the strategy doc and the next critical operator-recovery flow.

## Goals

- Edit a pizza already in the order as one object: size, crust, toppings, quantity.
- Live price feedback while editing: Was / Now / Difference (excluding GST, matching the cart rows).
- Cancel changes nothing. Save replaces the pizza in the same position in the order.
- Money stays canonical: Save re-totals the Review screen and invalidates any validated payment
  (the v2.77.0 `OnReviewCartEdited` rule).
- Pizza meaning moves out of `Form1`: building a pizza's cart lines lives in a service shared by
  "add" and "edit"; the base line carries its own topping list.

## Non-goals

- Editing notes inside this dialog (notes keep the existing "Edit notes..." action).
- Persisting `GroupId` or any schema/migration change.
- Half-and-half, removed/extra/premium toppings, or other modifier kinds.
- Fixing the existing behaviour that Review-tab edits are lost if the operator returns to the
  Order tab and presses Confirm again (Confirm rebuilds the cart from the Order tab's staged
  pizzas). Recorded as a known limitation; it belongs with draft/cart-model work.

## Anti-goals (would be failure even if it "works")

- Any path where the charged amount differs from the edited cart.
- An edit that leaves orphan topping lines, detaches toppings from their pizza, or moves the pizza
  to the end of the order.
- `Form1` reconstructing pizza composition by parsing display strings.

## Constraints

C# 7.3 / .NET Framework 4.8 WinForms; prices via `ICartService` (settings-backed); money via
`MoneyTruthService` rounding; no clipboard/printer-dependent tests; ASCII-only `.ps1`/`.yml`.

## Approaches

| Option | Trade-off | Decision |
|---|---|---|
| A. Service-level whole-pizza replace (`PizzaGroupBuilder` + `CartStateService.ReplaceGroup`) | One new builder + one cart operation; testable without UI; keeps position, ids and notes | **Chosen** |
| B. Reuse the line-level `BeginEdit`/`SaveEdit`/`CartEditSession` | Edits one cart line; a pizza is a base line plus topping lines, so toppings would detach | Rejected |
| C. Form1 removes the group and re-adds new lines | Puts pizza meaning in the UI, loses position and notes; strategy section 6.6 forbids it | Rejected |

## Design (decided)

- **`PizzaChoice`** (model): `Size`, `Crust`, `Quantity`, `Toppings` (ordered names).
- **`AppConfig.Toppings`**: the 14 topping names in menu order (single source; `Form1`'s order-tab
  checkboxes map to it by position).
- **`PizzaGroupBuilder`** (service, takes `ICartService`): `Build(PizzaChoice, Guid groupId)` returns
  the base line (`Kind "pizza"`, `Size`, `Crust`, `Toppings` = the choice's non-blank toppings) followed
  by one `Kind "topping"` line per topping, all with the given `GroupId`, quantity = pizza quantity,
  names/prices from `ICartService.BuildPizzaItems`. `Total(lines)` = sum of `LineTotal`. `Form1`'s
  "add pizza" path uses it.
- **`CartStateService`**: `GetPizzaChoice(groupId)` (from the base line; null if none),
  `GroupTotal(groupId)`, and `ReplaceGroup(groupId, newLines)` which: inserts the new lines where the
  group's first line was; keeps the `GroupId`; keeps the old base line's `Id` and notes on the new base
  line; keeps notes (and ids) of toppings that are still present, matched by name; drops notes of
  removed toppings; leaves every other line untouched; raises `Mutated` once; returns false and changes
  nothing for an unknown group.
- **`EditPizzaDialog`** (modal, like `LineNotesDialog`): size and crust radio groups, topping checkboxes
  (two columns), quantity 1-20 (maximum raised to the current quantity if it is already higher), a live
  "Was $X   Now $Y   Difference +$Z (excl. GST)" line, Save (Accept) / Cancel (Cancel). It returns state
  only (`SelectedChoice`) and never touches the cart; pricing comes from a caller-supplied function.
- **`Form1`**: right-click "Edit pizza..." (enabled only when the selected row belongs to a pizza),
  double-click on a pizza row opens the same dialog. On Save it calls `internal ApplyPizzaEdit(groupId,
  choice)`: build lines with the same `GroupId`, `ReplaceGroup`, then `OnReviewCartEdited()`.

## Left to the builder

Exact control layout and sizes; test fixture shapes; wording of the dialog title ("Edit pizza - <name>").

## Evidence required

Unit tests for builder, choice, replace (position, ids, notes, isolation, no-op, single event) and the
dialog; Form1 smoke tests for menu enablement and apply; an end-to-end test that an edited pizza is
charged, receipted and persisted with the edited composition and money. Full suite, coverage gate,
Release build and portable smoke before shipping. Manual QA script: strategy doc section 7.5.
