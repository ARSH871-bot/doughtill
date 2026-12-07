# End-of-Day Cash-Up (v2.81.0) - Design

Approved by the owner on 2026-12-07 ("Great implement ... according to you"). Builds on v2.80.0.
Strategy reference: `docs/LIFETIME_PRODUCT_STRATEGY.md` 8.3 (EOD/cash close), 12.2 (FREESHIP), FR-016/FR-017.

## Why
"Promo Card" is a payment method today: a PIZZA10 order is recorded as paid by "Promo Card" even though the
customer paid the other 90% in cash or by card, so the till can never be reconciled. FREESHIP (100% off) is
usable by anyone. The End of Day screen has no cash count, no void summary and no discount summary.

## Goals
1. **Promo codes are a discount, not a payment.** Checkout gets a "Promo code" box + Apply; the customer then
   pays the rest by Cash / Credit Card / Debit Card. "Promo Card" leaves the payment list (old orders keep it).
   Typing in the promo box drops an applied promo; the amount due always shows the discounted total.
2. **Big discounts need the PIN.** A promo of 50% or more (`AppConfig.ManagerApprovalDiscountRate = 0.50`)
   re-asks the staff PIN (when one is set) before it applies.
3. **Cash-up on End of Day.** Opening float (default from Settings `CashFloat`, editable), cash sales today
   (active Cash orders), expected in drawer = float + cash sales, counted (typed), over/short = counted -
   expected, note; "Save cash-up" stores it (date, time, values, note). The latest saved cash-up for the day
   reloads into the form.
4. **Voids/discounts summary** on End of Day and in the printed/exported Z-report: voided orders (count,
   value), removed orders (count), discounts given (total, and per code).

## Non-goals
Per-staff identity; payouts/drops during the day; card-terminal totals; promo code management UI.

## Approaches
| Option | Trade-off | Decision |
|---|---|---|
| A. Separate promo from payment, then cash-up | Checkout UI change; cash expected is right on every day | **Chosen** |
| B. Cash-up only | "Expected cash" wrong whenever a promo was used | Rejected |
| C. Delete FREESHIP | Loses a tool the owner may want; PIN gate keeps it controlled | Rejected |

## Data
Migration `0007_AddCashUps`: `CashUps(Id INTEGER PK, Day TEXT, OpeningFloat REAL, CashSales REAL,
ExpectedCash REAL, CountedCash REAL, Variance REAL, Note TEXT, ClosedAt TEXT)`; Settings `CashFloat = '0.00'`.

## Decided
- `CashUp` model (computed `ExpectedCash`, `Variance`), `ICashUpRepository`/`CashUpRepository` (`Save`, `GetLatestForDay`).
- `IOrderRepository.GetStatusSummary(from, to)` (voided count/value, removed count) and
  `GetDiscountBreakdown(from, to)` (code, orders, discount total; active orders with Discount > 0).
- `EndOfDayForm(repo, day, settings = null, cashUps = null)`; cash-up panel disabled when no store is given.
- Form1 promo controls are built in code (`txtPromoCode`, `btnApplyPromo`, `lblPromoStatus`).
