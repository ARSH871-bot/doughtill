# Phase 3B-2a -- Pizza Group Seam (in-memory GroupId + group-aware cart actions)

Date: 2026-06-05
Status: Draft for review (Claude drives, Codex reviews, user owns design forks)
Target version: v2.75.0 (candidate)
Strategy alignment: `docs/LIFETIME_PRODUCT_STRATEGY.md` sections 6 and 7 (explicit
PizzaGroup, service-first, smallest safe seam).

## Summary

Introduce an explicit but minimal pizza-group seam so cart actions can operate on a
whole pizza (base line + its topping siblings) instead of a single line. This is the
first of two slices:

- **3B-2a (this spec):** add a nullable in-memory `Guid? GroupId` to `CartLine`, assign
  one shared `GroupId` to a pizza's base + topping lines at build time, and make the
  cart's duplicate / quantity / remove actions group-aware. No new UI surface. No
  persistence/receipt/history/reporting change. Money rule unchanged.
- **3B-2b (future spec):** the edit-pizza modal dialog (size/crust/toppings/qty with
  live price-difference) built on top of this seam.

This slice also corrects two latent cart-action bugs (see "Money framing").

## Locked decisions (from brainstorming; user is decision owner)

- **Fork 1 - money rule:** money-neutral. Toppings remain charged once per pizza group
  (topping lines keep `Quantity = 0`); group quantity scales the base line only. The
  "should toppings scale with pizza quantity" question is deferred to a separate, fully
  validated future slice. `MoneyTruthService` and `CartLine.LineTotal` are unchanged.
- **Fork 2 - scope:** split. This slice is grouping + group-aware duplicate/quantity/
  remove only. The edit-pizza dialog is 3B-2b.
- **Fork 3 - persistence:** `GroupId` is in-memory only on `CartLine`. No migration, no
  `OrderItem`/`OrderLineRecord`/`OrderLines` change, no receipt/history/reporting change.
- **Fork 4 - historical truth:** satisfied by construction. 3B-2a only mutates the
  in-memory cart before submit; persisted orders remain immutable and untouched.
- **Approach A (seam shape):** pizza groups are represented by assigning the same
  nullable `Guid? GroupId` to the base pizza line and its topping sibling lines.
  `CartStateService` remains line-backed; `PizzaGroup` is a read-only projection over
  `CartLine` instances sharing a non-null `GroupId`. Non-pizza lines keep
  `GroupId == null`. No persistence schema changes are made in 3B-2a.

## Money framing (must be stated exactly this way)

3B-2a does **not** change any pricing rule. It changes **cart-action correctness**:

- **Money rule unchanged:** toppings still charge once per pizza group; the base line
  carries the pizza quantity; `GetTotals` is identical for any given set of lines.
- **Cart action correctness improved (bug fixes):**
  - Today, removing a pizza via the cart menu removes only the base line and **orphans
    its topping lines** (still in the cart, still charged). 3B-2a removes base + toppings
    together.
  - Today, duplicating a pizza via the cart menu copies only the base line (its toppings
    are **dropped**). 3B-2a duplicates the whole group (base + toppings).

Consequently, duplicating or removing a *topped* pizza will produce a different (correct)
order total than the old buggy behavior. This is a correctness fix, not a new pricing
rule. Increment/Decrement results are unchanged.

## Scope

In scope:
- `CartLine.GroupId` (nullable, in-memory).
- Assign one fresh shared `GroupId` per pizza at build time (base + toppings).
- `CartStateService` group operations + projection + four `...LineOrGroup` dispatch
  methods.
- `Form1` cart context-menu handlers call the dispatch methods (no grouping logic in
  Form1 beyond resolving the selected line id, which it already does).

Out of scope (explicitly):
- Edit-pizza dialog / size/crust/topping editing (3B-2b).
- Persisting `GroupId` / migration 0006 (later slice if/when a consumer needs it).
- Changing topping-vs-quantity pricing (deferred per Fork 1).
- Any change to `OrderItem`, `OrderLineRecord`, `OrderLines`, `ReceiptWriter`,
  `OrderHistoryForm`, reporting, or the `GetTopItems` string heuristic.
- Inline +/- buttons or any `lvOrder` rendering change (rows render exactly as today).

## Current mechanics (verified at v2.74.0)

- `CartService.BuildPizzaItems(size, crust, qty, toppings)` returns a base
  `OrderItem("{Crust} Crust {Size} Pizza", qty, pizzaPrice)` and, per topping, an
  `OrderItem("  {topping} Toppings", 0, toppingPrice)` (2-space name prefix, Quantity 0).
- `Form1.BuildCurrentPizzaCartLines` wraps those into `CartLine`s, setting
  `Kind = "topping"` when the name has the leading-space prefix, else `Kind = "pizza"`;
  it copies Size/Crust onto every line.
- Drinks are added with `Kind = "drink"`, sides with `Kind = "side"`.
- `CartStateService` holds `List<CartLine> _lines`; `CloneLine` already exists (used by
  `DuplicateLine` and the edit session). `OrderItem.TotalPrice = UnitPrice * Max(Qty,1)`,
  so a topping line (Qty 0) contributes `toppingPrice` exactly once.
- Phase 3A cart actions (`Increment`/`Decrement`/`DuplicateLine`/`RemoveLine`) are
  line-scoped; the Form1 menu handlers resolve the selected `lvOrder` row's `Tag`
  (a `CartLine.Id` Guid) and call the matching service method.

## Group model

- A **pizza group** = all `CartLine`s sharing one non-null `GroupId`.
- The **base line** of a group is the member with `Kind == "pizza"` (deterministic; never
  inferred from display text). A well-formed group has exactly one base line plus zero or
  more `Kind == "topping"` members.
- **`PizzaGroup` projection** is read-only: it does not store state; it is computed from
  `_lines` on demand.
- Non-pizza lines (`drink`, `side`) always have `GroupId == null` and are unaffected.

## Components and changes

### 1. `Models/CartLine.cs`
Add:
```csharp
public Guid? GroupId { get; set; }   // null for standalone/non-pizza lines
```
`CloneLine` (in `CartStateService`) must copy `GroupId` as well (callers that need a new
group will overwrite it).

### 2. `Form1.BuildCurrentPizzaCartLines`
Generate one `Guid groupId = Guid.NewGuid();` per pizza build and assign it to the base
line and every topping line produced from that single `BuildPizzaItems` call. Each staged
pizza therefore carries its own distinct `GroupId` through staging and into CartState.
Drinks/sides remain `GroupId == null`.

### 3. `ICartStateService` / `CartStateService` -- new API
Projection + group primitives + dispatch methods (all logic here, fully testable):

```csharp
// Projection
IReadOnlyList<CartLine> GetGroupLines(Guid groupId);   // members sharing GroupId, in _lines order

// Group primitives (operate on a whole group)
void DuplicateGroup(Guid groupId);   // clone all members: fresh per-line Id, one NEW shared GroupId, appended
void RemoveGroup(Guid groupId);      // remove all members
void IncrementGroup(Guid groupId);   // base line (Kind=="pizza") Quantity++
void DecrementGroup(Guid groupId);   // base line Quantity-- (floor 1); toppings stay Quantity 0

// Dispatch methods Form1 calls (route group-vs-line internally)
void IncrementLineOrGroup(Guid lineId);
void DecrementLineOrGroup(Guid lineId);
void DuplicateLineOrGroup(Guid lineId);
void RemoveLineOrGroup(Guid lineId);

// UI-enablement query (keeps grouping logic out of Form1)
bool CanDecrementLineOrGroup(Guid lineId);   // true when the effective decrement quantity > 1
```

`CanDecrementLineOrGroup(lineId)` resolves the line; for a grouped line it returns
`baseLine.Quantity > 1` (base = `Kind == "pizza"`), for an ungrouped line
`line.Quantity > 1`. Unknown id returns false. Form1 calls only this method for the
grey-out and never inspects group members or `Kind` itself.

Dispatch semantics: resolve `lineId` to its `CartLine`; if `GroupId` is non-null, call the
matching group primitive with that `GroupId`; otherwise call the existing line primitive
(`Increment`/`Decrement`/`DuplicateLine`/`RemoveLine`). Each public method raises `Mutated`
exactly once (group primitives mutate then raise once). Unknown/empty ids are no-ops.

Group primitive details:
- `DuplicateGroup`: take a snapshot of the group's members, clone each via `CloneLine`
  (which copies Name/Size/Crust/Toppings/Quantity/UnitPrice/NoteChips/FreeTextNote),
  assign each clone a fresh `Id` and the same one **new** `GroupId`, and **append** them
  to the end of `_lines` in the original member order (base first, then toppings) so the
  cloned group stays contiguous. (Append-at-end preserves the existing `DuplicateLine`
  position behavior; this is intentional.)
- `RemoveGroup`: remove all members with the given `GroupId`; clear `SelectedLineId` if it
  pointed at a removed line.
- `IncrementGroup` / `DecrementGroup`: find the base line (`Kind == "pizza"`) in the
  group and change only its `Quantity` (Decrement floors at 1). Topping lines are not
  touched (remain `Quantity == 0`). If no base line is found, no-op.

The existing line primitives (`Increment`, `Decrement`, `DuplicateLine`, `RemoveLine`)
are unchanged and remain the behavior for `GroupId == null` lines.

### 4. `Form1` cart context-menu handlers
Change the four handlers to call the dispatch methods instead of the line primitives:
- Increase -> `_cartState.IncrementLineOrGroup(id)`
- Decrease -> `_cartState.DecrementLineOrGroup(id)`
- Duplicate -> `_cartState.DuplicateLineOrGroup(id)`
- Remove -> `_cartState.RemoveLineOrGroup(id)` (keep the existing non-Guid/`Tag` fallback)
Each still calls `RefreshLvOrderFromCartState()` + `UpdateStatusBar()` after.

The `Opening` grey-out for Decrease calls `_cartState.CanDecrementLineOrGroup(selectedLineId)`
and sets `menuDecrease.Enabled` from the result -- Form1 does **not** inspect group members
or `Kind`. The service returns true when the effective decrement quantity (the line's own
quantity for ungrouped lines, or the group's base-line quantity for grouped lines) is
`> 1`. Selecting either the base row or a topping row of a group yields the same result.

## Data flow

`lvOrder` row -> `lvi.Tag` (lineId) -> `_cartState.<action>LineOrGroup(lineId)` ->
service resolves group-vs-line and mutates `_lines` -> `Mutated` ->
`RefreshLvOrderFromCartState()` re-renders -> `UpdateStatusBar()` recomputes via
`GetTotals()`. `MoneyTruthService`, persistence, receipt, and history paths are not on
this flow and are unchanged.

## Invariants

- **No-orphan invariant:** after any group operation, there is no `topping` line whose
  `GroupId` has no corresponding base (`Kind == "pizza"`) line. (RemoveGroup removes all
  members together; DuplicateGroup clones base + toppings together; nothing in 3B-2a
  removes a base line without its toppings.)
- **Single base per group:** a pizza group has exactly one `Kind == "pizza"` line.
- **Standalone purity:** `drink`/`side` lines always have `GroupId == null` and route to
  line primitives.
- **Money invariant:** for any fixed set of `CartLine`s, `GetTotals()` returns exactly
  what it returns today (no calculation change).

## Error handling / edge cases

- Selected line not found / `Tag` not a Guid: no-op (matches existing Remove guard).
- Group with a missing base line (should not occur): Increment/Decrement no-op;
  Remove/Duplicate still act on whatever members share the `GroupId`.
- Note sub-rows (3B-1) carry the parent `CartLine.Id` in `Tag`; resolving that id yields
  the parent line and therefore the correct group. No special handling needed.
- Decrement at base-quantity 1: greyed out via `Opening`; `DecrementGroup` also floors at
  1 as a safety net.

## Testing

New `CartStateServiceTests` (pure, no STA):
- `GetGroupLines` returns exactly the members sharing a `GroupId`, in line order.
- `DuplicateGroup` clones base + toppings with fresh per-line `Id`s and one **new** shared
  `GroupId` (distinct from the source group's), preserving Name/Quantity/UnitPrice/notes;
  appended after existing lines.
- `RemoveGroup` removes all members; no orphan topping remains; works whether invoked for
  a group containing toppings or a base-only group.
- `IncrementGroup` / `DecrementGroup` change only the base line's `Quantity`; topping
  lines stay `Quantity == 0`; Decrement floors at 1.
- `DuplicateLineOrGroup` / `RemoveLineOrGroup` / `IncrementLineOrGroup` /
  `DecrementLineOrGroup` route to the group op when the line has a `GroupId` (selecting
  EITHER the base or a topping line yields the same group result -- assert this for
  Duplicate and Remove explicitly, not only the base row), and to the line primitive when
  `GroupId == null` (drink/side).
- `CanDecrementLineOrGroup` returns false when the group's base quantity is 1 (whether the
  base or a topping line id is passed), true when base quantity is > 1, and mirrors the
  line's own quantity for ungrouped lines; unknown id returns false.
- Money check: build a known topped-pizza group; assert `GetTotals()` equals the
  pre-change value for the same lines (calculation unchanged); after `DuplicateGroup`, the
  total equals two groups' worth (each topping once) -- the corrected group-aware total.

New `Form1CartWiringTests` (STA, via the existing internal-seam pattern, no real mouse):
- Confirm a pizza **with a topping**, then fire Duplicate -> a full second group
  (base + topping) exists with a new `GroupId`; cart line count increases by the group
  size.
- Confirm a pizza with a topping, then fire Remove on the base row -> base + topping both
  gone (no orphan). Repeat selecting the topping row -> same result.

Regression (must stay green):
- All existing Phase 3A `Form1CartWiringTests` (they use no-topping pizzas: a group is a
  single base line, so group ops match the old line ops).
- `FormSmokeTests` cart-menu Remove test.
- Notes (3B-1) tests.
- Persistence/receipt/history tests: unchanged, because `GroupId` never reaches those
  paths. Add one assertion that submitting a grouped cart persists the same
  `OrderLines` rows as today (Notes-style round-trip), proving the guardrail.

Run the full suite via `.\scripts\Run-Tests.ps1 -Configuration Debug` (full suite, not a
filtered subset). Build first (`dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj`)
because `Run-Tests.ps1` runs vstest on the prebuilt DLL and does not build. Use Windows
PowerShell, not `pwsh`.

## Persistence guardrail (explicit)

3B-2a introduces **zero** schema or persisted-output changes. `GroupId` exists only on the
in-memory `CartLine`. `BuildOrderItemsFromCartState` continues to map each `CartLine` to
an `OrderItem(Name, Quantity, UnitPrice) { Notes = ... }` with **no** `GroupId`; the
`OrderLines` table, both `OrderLineRecord` builders, `ReceiptWriter`, `OrderHistoryForm`,
and `GetTopItems` are untouched. A submitted grouped cart produces byte-identical
persisted rows and receipt text to today.

## Manual verification (not automated)

Build a pizza with two toppings; in the cart: Duplicate it (a full second pizza with both
toppings appears as a contiguous group **appended at the end of the cart**, in
base-then-toppings order); increase/decrease its quantity (base quantity changes, toppings
unchanged, total matches the topping-once rule); remove it
(base + both toppings disappear, no orphan). Add a drink and confirm drink
increase/decrease/duplicate/remove behave exactly as today. Submit and confirm the
receipt and Order History detail are unchanged from v2.74.0 for the same items.

## Future (not this slice)

- **3B-2b:** edit-pizza modal dialog on top of this seam, surfacing
  `CartEditSession.PriceDifference`.
- **3B-2c (if/when a consumer needs it):** persist `OrderLines.GroupId` (migration 0006,
  nullable, idempotent, legacy-safe) and retire the `GetTopItems` string heuristic in
  favor of model-fact grouping.
- **Topping-quantity pricing:** the deferred Fork 1 decision (does a topping scale with
  pizza quantity), as its own end-to-end-validated slice.
