# Topping-Quantity Pricing Fix -- toppings scale with pizza quantity

Date: 2026-06-06
Status: Draft for review (Claude drives, Codex reviews, user owns design forks)
Target version: v2.76.0 (candidate). Ships together with the already-local quantity smoke
test `05462cc` and a lifetime-doc section 8 roadmap-order update.
Strategy alignment: `docs/LIFETIME_PRODUCT_STRATEGY.md` (money-correctness before more UI;
resolves the Fork-1 topping-pricing question deferred in Phase 3B-2a).

## Summary

Fix a latent money bug: a pizza's toppings are charged **once regardless of pizza
quantity** (topping `CartLine`s have `Quantity = 0`, and
`OrderItem.TotalPrice = UnitPrice * Max(Quantity, 1)` = topping price x1). So
"Large x3 + pepperoni" charges 3x base but only 1x pepperoni.

Fix (Model A, owner-approved): each topping line carries the **pizza quantity**, so a
topping costs `toppingUnitPrice * pizzaQty`, and pizza-group quantity edits keep base and
topping quantities synchronized. The correction flows through the existing single money
path (`OrderItem.TotalPrice` -> cart totals -> confirmation -> receipt -> persistence ->
history); `MoneyTruthService` is unchanged. This resolves the topping-pricing question
deferred (money-neutral) in Phase 3B-2a.

## Locked decisions

- **Model A (owner-approved):** topping line `Quantity` = the pizza's quantity (was 0).
  Pricing scales via the existing `LineTotal` formula. The topping row and receipt now
  show a quantity and a scaled price (even at qty 1 a topping shows `1`, not blank). This
  display/receipt change is **intentional and documented** as part of the money fix.
- **Group ops keep members synchronized:** `IncrementGroup`/`DecrementGroup` set **every**
  member of the group (base + toppings) to the new quantity, with the base line as the
  authority. No member stays at 0.
- **Primitive guardrail (owner-approved, preferred rule):** the public line primitives
  `Increment` / `Decrement` / `DuplicateLine` / `RemoveLine` must not silently break group
  consistency. Each routes to the matching group operation when the target line has a
  non-null `GroupId`; otherwise it performs the standalone-line behavior. The
  `...LineOrGroup` methods remain as thin aliases so call sites and existing tests are
  unchanged, but routing now lives in **one place** (the primitive) and the primitives are
  no longer footguns.

## Scope

In scope:
- `CartService.BuildPizzaItems`: topping `OrderItem` quantity `0` -> `qty`.
- `CartStateService`: `IncrementGroup`/`DecrementGroup` sync all group members; make the
  four primitives (`Increment`/`Decrement`/`DuplicateLine`/`RemoveLine`) group-aware;
  reduce `...LineOrGroup` to aliases.
- Tests: update the Phase 3B-2a expectations that asserted "topping stays 0" (now scales),
  update the `BuildPizzaItems` topping-quantity assertion, update the local
  `ContextMenuQuantity...` smoke test (`05462cc`), and add scaling + end-to-end money +
  guardrail + legacy-load tests.
- Docs: CHANGELOG entry; lifetime-doc section 8 roadmap-order update (folded into this
  slice's commit, as agreed).

Out of scope (future):
- Per-topping multiplicity ("double pepperoni" = topping qty 2 on a single pizza). This
  slice keeps every group member at the single pizza count.
- Persisted `OrderLines.GroupId` (migration 0006) + retiring the `GetTopItems` heuristic.
- Phase 3B-2b edit-pizza modal dialog.
- Any `MoneyTruthService` / rounding change.

## The fix

### 1. Source: `CartService.BuildPizzaItems`
Today: `items.Add(new OrderItem("  {topping} Toppings", 0, GetToppingPrice()));`
Change the topping quantity from `0` to the pizza `qty`:
`items.Add(new OrderItem("  {topping} Toppings", qty, GetToppingPrice()));`
The base line already uses `qty`. So `BuildPizzaItems(size, crust, 3, ["Pepperoni"])`
returns base qty 3 and pepperoni qty 3. `BuildCurrentPizzaCartLines` wraps these, so a
freshly built group has base and toppings all at the pizza quantity. This is the single
source correction -- live total, cart, receipt, and persistence all derive from it.

### 2. Group quantity ops (`CartStateService`)
`IncrementGroup(groupId)`: resolve base (`Kind == "pizza"`); if none, no-op; else
`newQty = base.Quantity + 1`; set **every** member of the group (`GroupId == groupId`) to
`newQty`; raise `Mutated`.
`DecrementGroup(groupId)`: resolve base; if none or `base.Quantity <= 1`, no-op; else
`newQty = base.Quantity - 1`; set every member to `newQty`; raise `Mutated`.
(Base is the authority; toppings follow. This also self-heals any divergence.)

`DuplicateGroup`/`RemoveGroup`/`GetGroupLines`/`CanDecrementLineOrGroup`: unchanged.
Duplicate already clones every member with its quantity (so the clone group stays
synchronized); Remove removes all members; CanDecrement keys off the base quantity.

### 3. Primitive guardrail (`CartStateService`)
Each primitive routes when grouped, else does its standalone behavior:
- `Increment(lineId)`: if line `null` -> return; if `GroupId` set -> `IncrementGroup`;
  else `Quantity++` + `Mutated`.
- `Decrement(lineId)`: if line `null` -> return; if `GroupId` set -> `DecrementGroup`;
  else (Quantity > 1) `Quantity--` + `Mutated`.
- `DuplicateLine(lineId)`: if line `null` -> return; if `GroupId` set -> `DuplicateGroup`;
  else clone the single line + `Mutated`.
- `RemoveLine(lineId)`: if line `null` -> return (no-op, no `Mutated`); if `GroupId` set ->
  `RemoveGroup`; else remove the single line (+ clear `SelectedLineId` if it pointed there)
  + `Mutated`.
- `IncrementLineOrGroup`/`DecrementLineOrGroup`/`DuplicateLineOrGroup`/`RemoveLineOrGroup`
  become one-line aliases that call the matching primitive. `Form1` is unchanged (it
  already calls `...LineOrGroup`).

(`Increment`/`Decrement`/`DuplicateLine` already return on a null line; `RemoveLine`
gaining an explicit `null -> return` is a deliberate, safe refinement that preserves the
no-op-on-unknown-id behavior the dispatch layer already required and never raises `Mutated`
for an unknown id.)

## Invariant

Every member (`Kind == "pizza"` and `Kind == "topping"`) sharing a non-null `GroupId` has
the **same** `Quantity`, equal to the pizza count. Build, group increment/decrement, and
duplicate all preserve this; remove deletes the whole group.

## Money flow (end to end; the project rule)

Source correction in `BuildPizzaItems` propagates through the single money path with no
calculation change:
- **Live total** (`RecalculateLiveTotal` via `BuildPizzaItems` + `CalculateSubtotal`)
- **Order review** (`CartState.GetTotals` -> `MoneyTruthService`)
- **Receipt** (`ReceiptWriter` over `order.Items`)
- **Persistence** (`OrderItem.TotalPrice` -> `OrderLineRecord.Price`, `Quantity`)
- **History** (`OrderHistoryForm` line render)
- **Reporting** (order `Total` already reflects the corrected subtotal)

Worked example (default prices): Large x3 + Extra Cheese -> base 3 x $10.00 = $30.00,
topping 3 x $0.75 = $2.25, subtotal $32.25, GST on the aggregate, total $37.09. Every
surface shows the same numbers.

## Display / receipt (intentional change)

Topping rows in `lvOrder` and on the receipt now show a quantity (>=1) and a scaled price.
At qty 1 a topping shows `1` instead of blank. This is the visible part of the
money-correctness fix and is intentional. (The existing `ReceiptWriterTests` fixture
already uses topping quantity 1, so the receipt path largely aligns with this model
already.)

## Legacy / backward compatibility

Legacy persisted `OrderLines` rows with a topping `Quantity = 0` continue to **load and
display their stored line price exactly as before** -- repository loading returns the
stored quantity/price unchanged; it does not recompute them. `OrderItem.TotalPrice` keeps
`Max(Quantity, 1)` for in-memory legacy/model compatibility, but persisted order history is
not recomputed. Only newly built/edited orders carry the corrected topping quantities. No
schema/migration change.

## Reporting

`GetTopItems` still excludes topping rows (`ol.Item NOT LIKE '  %'`), so its item counts
are unaffected. Revenue/summary figures derive from order `Total`, which now correctly
includes scaled topping cost.

## Testing

Update (Model A inverts the 3B-2a money-neutral "topping stays 0" expectation -- expected):
- `CartServiceTests`: `BuildPizzaItems` topping `OrderItem.Quantity` is now the pizza qty
  (e.g. `BuildPizzaItems(.., qty:3, ["X"])` -> topping qty 3; topping `TotalPrice` = price
  x 3).
- `CartStateServiceTests`: `MakeGroup` builds a consistent group (topping qty = base qty).
  `IncrementGroup`/`DecrementGroup` now scale **all** members (base AND toppings) and stay
  synchronized; rename the old `...ScalesBaseOnly_ToppingStaysZero` assertions accordingly.
  The dispatch tests assert grouped routing scales toppings too.
- `Form1CartWiringTests`: the local `ContextMenuQuantity_OnToppedPizza_ScalesBaseOnly...`
  test (`05462cc`) is updated to assert the topping quantity now tracks the base quantity
  (name updated to `..._ScalesGroupTogether...`), and Decrease still greys at base qty 1.

Add:
- Guardrail: calling the **primitive** `Increment`/`Decrement` on a grouped base or topping
  line scales the whole group (proving the primitives are not footguns); `DuplicateLine`
  on a grouped line duplicates the whole group; `RemoveLine` on a grouped line removes the
  whole group; on an ungrouped (drink) line each primitive does single-line behavior;
  unknown id is a no-op.
- Money at qty>1: a group built at qty 3 has subtotal base x3 + topping x3; `GetTotals`
  matches `MoneyTruthService.Calculate(subtotal, 0)`.
- End-to-end: submit a Large x3 + topping order via `OrderSubmissionService`; the receipt
  shows the topping quantity/scaled price and the persisted/reloaded `OrderLines` carry the
  scaled topping quantity and price.
- Legacy: an `OrderLines` row with topping `Quantity = 0` loads and displays its stored
  price unchanged (repository load does not recompute it).
- (Optional, if cheap/non-brittle) Form1-level review-total smoke: build a Large qty 3 +
  topping via the form, Confirm, and assert `cartState.GetTotals().Subtotal == 3*base +
  3*topping` -- proving the money UI path (not just the service) reflects the scaling.

Run the FULL suite via `.\scripts\Run-Tests.ps1 -Configuration Debug` (build first;
`Run-Tests.ps1` does not build; use Windows PowerShell, not `pwsh`).

## Manual verification (not automated)

Build a Large pizza, qty 3, with one topping. Confirm: live total, order review, and
receipt all show the topping at qty 3 with 3x its price; submit and confirm Order History
shows the same; increase/decrease the pizza in the cart and confirm base and topping move
together; a qty-1 topped pizza and a drink behave sensibly.

## Release

Ship v2.76.0 via the standard pattern (Release build + tests, coverage gate, portable
package smoke, version bump in AssemblyInfo.cs, docs/badges/CHANGELOG/CLAUDE/
PROJECT_HANDOFF/AGENTS updates + the lifetime-doc section 8 roadmap-order update, annotated
tag, push, watch the release workflow). This batch also carries the previously-local
quantity smoke test `05462cc`. No DB migration in this slice. Because it changes money,
the release validation must confirm the end-to-end chain (live total -> review -> receipt
-> persisted history -> reporting) for a multi-quantity topped pizza.
