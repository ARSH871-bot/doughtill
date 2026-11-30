# Cart Is The Source Of Truth - Design (short)

Approved by the owner on 2026-11-30 ("Great. Now ... implement"). Builds on v2.78.0 (`e468397`).

## Why
Two defects reproduced in the running app on 2026-11-30:
1. **Phantom pizza.** After "Add Pizza to Cart" the Order tab resets to Small/Normal, which the operator
   cannot untick; Confirm then adds that unrequested Small pizza (+$4.60 incl. GST if unnoticed).
2. **Review edits undone.** Confirm rebuilds the cart from the Order tab, so a removal, duplicate or edited
   pizza made on Review is lost after "Order Again" + Confirm (a removed Coke came back).

## Goals
- The cart (`CartStateService`) is the only record of the order once anything is added.
- "Add Pizza to Cart" adds straight into the cart. Confirm *appends* what is newly selected on the Order tab
  and never rebuilds, so Review edits survive.
- The Order tab clears after every add/Confirm ("add more"); the status bar keeps showing the cart.
- The on-screen pizza is added by Confirm only when the operator picked or changed it since the last add.
  A brand-new order (app start, after Clear Order, after a completed order) still treats the default
  Small/Normal as chosen, so Confirm on defaults gives one Small/Normal pizza (US-25 unchanged).
- Re-adding a drink/side merges into an existing standalone line with the same name and price that has
  no notes (Coke x2 + Coke x1 = Coke x3); otherwise a new line.
- If Confirm fails validation (e.g. no pizza), nothing already in the cart is touched and nothing is added.
- The Order-tab live total = cart subtotal + pending selections, incl. GST.

## Non-goals
Persisting drafts; changing the Review tab; changing money rules; schema changes.

## Approaches
| Option | Trade-off | Decision |
|---|---|---|
| A. Cart is truth; Confirm appends; Order tab = "add more" | Small Form1 change + one cart operation; fixes both defects | **Chosen** |
| B. Write Review edits back into the Order tab | Cannot represent two different pizzas of one size with notes | Rejected |
| C. Lock the Order tab after Confirm | Blocks "add another pizza" | Rejected |

## Decided
- `CartStateService.AddOrMergeLine(CartLine)` (merge rule above; returns the surviving line id; one `Mutated`).
- `Form1`: remove `_stagedPizzas`; `_pizzaPending` flag (true on a brand-new order and whenever a pizza
  control changes; false after Add Pizza to Cart and after a successful Confirm); Confirm builds the additions,
  validates cart + additions with the existing confirmation service, then adds them, resets the Order tab,
  re-renders Review and re-totals (`OnReviewCartEdited` semantics).
- Behaviour the owner will notice: going back to the Order tab shows a cleared selection.
