# Pizza Express NZ - World's Best Product Question Bank: Evidence-Based Answers

Answers to the full product question bank, grounded in the actual repository as of
**v2.74.0** (`master == origin == 2d41289`, 592/592 tests, 96.7% package line-rate
coverage). Companion to `docs/CHATGPT_PRODUCT_BRIEF.md`.

Verified from this workspace: 2026-06-05.

---

## How to read this document

Every numbered question is answered. Answers use a status tag so you can scan the
truth at a glance, then act:

- **[YES]** - supported today, provable by code/tests/CI.
- **[PARTIAL]** - exists but incomplete or only partly proven.
- **[NO]** - not implemented today (honest gap, not a criticism).
- **[FUTURE]** - a deliberate roadmap/moonshot item, out of scope now.
- **[UNVERIFIED]** - depends on real-world testing or a human we have not run.
- **[DECISION]** - a product/architecture choice that should be made deliberately.

The point of a question bank is not to answer "yes" to everything. It is to be
**honest about the line** between what the code proves and what is still aspiration.

---

## Executive verdict (the short version)

Pizza Express NZ is a **serious local-first POS prototype with genuine engineering
maturity** - centralized money truth, idempotent migrations, backups, PIN hardening,
receipts, reporting, 592 tests, and a clean CI/release pipeline. It is **not** a
production small-business POS: it has no real payment integration, no multi-station
sync, no per-staff identity/audit, no inventory, no installer, and no real-operator
field testing.

The single highest-value next move is **not "more tests."** It is a deliberate design
decision (the pizza-group model) plus the operator-credibility features that turn a
"demo that passes tests" into "a tool a shop could run for one full day": **draft/crash
recovery, void-with-audit, and a first-run setup.**

---

## Verified evidence base (ground truth all answers derive from)

These are confirmed from the code/tests this release, and are the backbone of the
answers below.

- **Money truth is centralized.** `MoneyTruthService` computes `subtotal -> discount
  -> net -> GST -> total`; `Order`, `ReceiptWriter`, `OrderConfirmationService`,
  `LiveTotalService`, and `CheckoutWorkflowService` all route through it. GST is on
  net (post-discount). Rounding is `RoundMoney` (AwayFromZero).
- **Promo codes are hardcoded in `AppConfig.PromoCodes`:** `PIZZA10` (10%), `PIZZA20`
  (20%), `FREESHIP` (**100%** - zeroes the order). There is **no expiry, no usage
  cap, no per-code audit, and no manager gate** on promos.
- **A pizza is NOT one object.** `BuildCurrentPizzaCartLines` emits a base `pizza`
  `CartLine` plus separate `Kind="topping"` sibling lines; `CartLine.Toppings` exists
  but is unused. This is the central design fork for Phase 3B-2.
- **Cart is in-memory only.** `CartStateService` holds `List<CartLine>`; there is **no
  draft persistence, no parked orders, no crash recovery.** Closing the app mid-order
  loses the cart.
- **Orders persist via** `OrderRepository` to SQLite `Orders` + `OrderLines`
  (now incl. `Notes`, migration `0005`). Save replaces lines in a transaction (no
  duplication). Legacy `Notes` null -> empty.
- **Void/Delete have no audit identity.** `VoidOrder` only sets `Status='Voided'`;
  `Delete` removes rows. **No `VoidedBy`, no `VoidReason`, no append-only audit log,
  no per-staff identity on any action.** Sensitive history actions require *recent
  staff PIN auth* (a trust gate), but the actor is not recorded.
- **Security is a local-desktop trust model.** PINs are PBKDF2 with lockout/throttling;
  no card storage; payment references are reference-only. **DB is not encrypted at
  rest**; local machine trust is assumed.
- **Tests don't build.** `Run-Tests.ps1` runs vstest against the prebuilt DLL. TDD loop
  is `dotnet build` (red) -> implement -> `Run-Tests.ps1` (green). `pwsh` is not
  installed; use Windows PowerShell.

---

## 1. The One Big Product Question

| # | Question | Answer |
|---|----------|--------|
| 1 | Best local-first pizza POS for a small store? | [DECISION] The realistic crown is "the most **trustworthy, zero-friction offline** pizza POS a non-technical owner can run alone." Winning means reliability + speed + honest simplicity, not feature breadth. |
| 2 | Strongest identity? | [DECISION] Today it is genuinely two things: a **local-first small-shop POS** (product) and a **teaching/refactoring case study** (portfolio). Pick **local-first POS** as the north star; the portfolio value is a byproduct of doing that well. |
| 3 | What does "world's best" mean here? | **Most reliable offline checkout + easiest owner setup.** Those are the two axes a zero-budget WinForms app can actually win; it cannot win on integrations or cloud. |
| 4 | Optimize for whom first? | **Counter operator** (speed + zero mistakes), then **owner** (trust + reports). Reviewer/recruiter value follows automatically. |
| 5 | What should it deliberately NOT become? | Cloud platform, payment processor, multi-register, inventory/KDS suite. Chasing these breaks the zero-budget/local-first identity (see section 16 of the brief). |

---

## 2. Product Vision

| # | Question | Answer |
|---|----------|--------|
| 1 | One-sentence promise | "Take pizza orders fast, get the money right every time, and never lose a sale - fully offline, no subscription." |
| 2 | Why this over paper/Excel/Square/Toast? | [PARTIAL] Beats paper/Excel on **accuracy + history + reports**; beats SaaS on **$0 cost + offline reliability + no lock-in**. It loses to SaaS on payments/hardware/support - and should say so. |
| 3 | Unfair advantage? | **Zero subscription + offline reliability + pizza-specific clarity.** Simplicity and customizability are supporting, not primary. |
| 4 | "Built exactly for my shop" moment | Settings-backed prices the owner edits without code + a receipt they can brand (the latter is [NO] today - see 9.11). |
| 5 | "Faster than my old system" moment | Right-click cart actions + keyboard shortcuts + live totals ([YES]); a true one-key "repeat last order" would seal it ([NO]). |
| 6 | "Unusually mature for WinForms" moment | [YES] 592 tests, package-level coverage gate, idempotent migrations, CI release pipeline, centralized money truth. This is already real. |
| 7 | Stay pizza-only or generalize? | [DECISION] Stay pizza-first until one real shop uses it. Generalizing to cafe/bakery is a post-MVP bet, not a now bet. |
| 8 | Smallest version usable for one full shop day? | [PARTIAL] Order -> pay -> receipt -> history works; the blockers are **crash/draft recovery** and **first-run setup**. Those two close the gap. |
| 9 | Largest version still local-first/zero-budget? | Full single-station POS with audit, roles, draft recovery, reporting dashboard, branded receipts, installer - all local, no paid services. |
| 10 | What makes it memorable in a demo? | The honesty + the architecture story: "I evolved a class project into a tested, releasable POS without rewriting the stack." |

---

## 3. Customer and User

### Counter Operator

| # | Question | Status & evidence |
|---|----------|-------------------|
| 1 | Order within 60s of first seeing it? | [UNVERIFIED] No real-operator test has been run. Plausible given the staged tabs, but unproven. |
| 2 | Common order with no mouse? | [PARTIAL] Keyboard shortcuts + radio/checkbox controls exist; right-click cart actions are mouse-only (context menu). A keyboard path to those is [NO]. |
| 3 | Top 10 repeated orders known? | [NO] No favorites/quick-combo/repeat-last feature; no telemetry of common orders. |
| 4 | Survives rush-hour pressure? | [UNVERIFIED] Local performance is fast (SQLite), but pressure UX is untested. |
| 5 | Recover from mistakes quickly? | [PARTIAL] Remove/decrement/clear exist; **undo** does not. A wrong Clear is unrecoverable. |
| 6 | Edit size/crust/toppings/qty/notes/promo/payment without restarting? | [PARTIAL] Qty, notes, duplicate, remove, promo, payment: [YES]. **Edit a pizza's size/crust/toppings after adding: [NO]** (Phase 3B-2). |
| 7 | See exactly what the customer gets? | [YES] lvOrder + notes sub-rows + receipt; pizza composition shows as base + indented topping rows. |
| 8 | See paid/unpaid/voided/completed/pending? | [PARTIAL] Persisted orders carry `Status` Active/Voided; there is **no in-flight paid/unpaid/preparing/ready lifecycle**. |
| 9 | What should require confirmation? | Clear order ([YES], YesNo dialog), Void/Delete ([YES], PIN + confirm). |
| 10 | What should never require confirmation? | Increment/decrement/duplicate/add - and they don't ([YES], one-click). |

### Store Owner / Manager

| # | Question | Status & evidence |
|---|----------|-------------------|
| 1 | Change prices without code? | [YES] `SettingsForm` writes Settings; `CartService`/live totals read them. |
| 2 | Understand end-of-day sales? | [YES] End-of-day + sales report + payment split + top items. |
| 3 | Trust totals/GST/discounts/splits? | [YES] Single money source; receipt == persisted == reporting by construction; covered by tests. |
| 4 | Detect suspicious voids/deletes/discounts/payment edits? | [NO] No audit identity, no who/why on voids, no discount/override log. This is the biggest owner-trust gap. |
| 5 | Restore from backup without help? | [PARTIAL] Restore-with-safety-copy + view-backups exist; usability by a non-technical owner is [UNVERIFIED]. |
| 6 | Train a new staffer using the app? | [NO] No training/demo mode; no guided first-run. |
| 7 | Export records for accounting? | [PARTIAL] CSV export exists; "accounting-clean" (tax summary export) is [PARTIAL] at best. |
| 8 | Know best-selling items? | [YES] Top items report. |
| 9 | Identify slow/confusing workflows? | [NO] No usage analytics; would need real observation. |
| 10 | Trust it on a busy Friday night? | [UNVERIFIED] - and crash/draft recovery is the honest blocker. |

### Developer / Maintainer

| # | Question | Status & evidence |
|---|----------|-------------------|
| 1 | Understand repo in 1 hour? | [YES] AGENTS.md + CLAUDE.md + PROJECT_HANDOFF.md + this brief. |
| 2 | Run app/tests/release without guessing? | [PARTIAL] Documented; the one trap is `Run-Tests.ps1` doesn't build (now documented here and in CLAUDE.md). |
| 3 | Change pricing without breaking receipts? | [YES] Money truth is one service; receipt tests guard it. |
| 4 | Change checkout without breaking history? | [PARTIAL] Strong test coverage, but two `OrderLineRecord` builders exist (CheckoutWorkflowService + OrderSubmissionService) - a known duplication trap. |
| 5 | Add a migration safely? | [YES] `DatabaseMigrator` pattern + idempotent `EnsureColumnExists` + a pre-0005 upgrade test. |
| 6 | Add a new item type without editing 10 places? | [NO] Toppings/drinks/sides are still partly Form1-control-driven; adding a type touches several spots. |
| 7 | Test business rules without WinForms fragility? | [YES] Services are pure; reflection/internal seams used for UI behavior. |
| 8 | Safely shrink Form1 over time? | [PARTIAL] The direction is set and proven (services extracted), but Form1 is still large. |
| 9 | Identify where money truth lives? | [YES] `MoneyTruthService`. Unambiguous. |
| 10 | Prove a release is ready? | [YES] Release build + 592 tests + coverage gate + package smoke + SHA256, all in CI. |

---

## 4. Core POS Workflow

| # | Question | Status & evidence |
|---|----------|-------------------|
| 1 | Fastest path walk-in -> receipt? | [PARTIAL] Build -> Confirm -> Submit -> receipt dialog. Real click-count unmeasured. |
| 2 | Fewest clicks for a standard order? | [UNVERIFIED] Not yet measured; a worthwhile QA metric. |
| 3 | Pause and resume an order? | [NO] In-memory cart only. |
| 4 | Recover an accidental order? | [NO] No draft/undo. |
| 5 | Customer changes mind mid-order? | [PARTIAL] Add/remove/qty/notes yes; re-edit a placed pizza's toppings no. |
| 6 | Multiple pizzas, different toppings, clear? | [YES] Multi-pizza via staged lines; each renders distinctly. |
| 7 | Duplicate pizza orders quickly? | [YES] Duplicate line (3A) - but it duplicates one line, not a base+toppings group cleanly (see 5/6). |
| 8 | Common combos in one action? | [NO] No combo concept. |
| 9 | Half-and-half pizzas? | [NO] - and the current line model makes this hard (see 5). |
| 10 | "Same as previous pizza"? | [NO]. |
| 11 | "Repeat last order"? | [NO] - high-value, low-cost once drafts/history reload exist. |
| 12 | Delivery/pickup/dine-in handled differently? | [NO] Delivery minutes exist; no order-type branching. |
| 13 | Show estimated pickup time? | [PARTIAL] Receipt shows "delivery in ~N minutes"; no per-order pickup time. |
| 14 | Status stages new/paid/preparing/ready/collected? | [NO] Only Active/Voided persisted. |
| 15 | Unpaid vs completed tracked separately? | [NO]. |
| 16 | Cancelled orders auditable? | [PARTIAL] Voided status persists; no audit detail. |
| 17 | Void without destroying history? | [YES] Void keeps the record (Status flip). |
| 18 | See what changed and who? | [NO] No change/audit log, no actor. |
| 19 | Prevent duplicate submissions? | [UNVERIFIED] No explicit idempotency guard on Submit observed. |
| 20 | Survive being closed during checkout? | [NO] In-flight order is lost. |

**Section verdict:** the workflow *core* is solid; the *resilience and lifecycle*
(drafts, status stages, recovery, audit) are the real gaps that separate "demo" from
"shop-ready."

---

## 5. Pizza Builder (the most important domain area)

| # | Question | Status & evidence |
|---|----------|-------------------|
| 1 | What is a "pizza" in the domain? | [DECISION] Today: **a base line plus sibling topping lines** - not a group object. This is the core fork. |
| 2 | Size/crust/toppings/qty/notes in one object? | [NO] Size/Crust live on the base `CartLine`; toppings are separate lines; notes are per-line. |
| 3 | Toppings as lines or child modifiers? | [DECISION] Currently independent lines. Child modifiers (a group) is the cleaner future model. |
| 4 | Represent extra toppings? | [PARTIAL] As priced topping lines (`ToppingPrice`). |
| 5 | Represent removed toppings ("no onion")? | [PARTIAL] Only as a **note chip** ("No onion"), not as a structured negative modifier. |
| 6 | Half-pizza toppings? | [NO]. |
| 7 | Free toppings? | [NO] Toppings are a flat price; no free/included logic. |
| 8 | Premium toppings? | [NO] Single `ToppingPrice` for all. |
| 9 | Edit a pizza after adding? | [NO] - Phase 3B-2. |
| 10 | See price difference before saving edits? | [NO] in UI - but the backend `CartEditSession.PriceDifference` already exists, unused. |
| 11 | Cancel edits without changing cart? | [NO] in UI; `CancelEdit` exists in the service. |
| 12 | Duplicate a full pizza incl. toppings + notes? | [PARTIAL] `DuplicateLine` copies one line incl. its notes; it does **not** group-duplicate base + topping siblings as a unit. |
| 13 | Increase quantity of a full pizza group safely? | [PARTIAL] Increment changes one line's qty; base/toppings don't move together. |
| 14 | Notes on whole pizza / topping / kitchen instruction? | [PARTIAL] Notes attach per line; "whole pizza vs topping" distinction is implicit. |
| 15 | Can topping lines detach from base? | [YES, a real risk] Nothing structurally binds a topping line to its base today. |
| 16 | Topping order affects display? | [YES] Lines render in insertion order. |
| 17 | Receipt shows composition clearly? | [YES] Base line + indented topping lines + note line. |
| 18 | History reconstructs the pizza exactly? | [PARTIAL] It reconstructs the *lines* (item text), not a grouped pizza object. |
| 19 | Reporting counts pizzas/toppings correctly? | [PARTIAL] `GetTopItems` excludes indented topping rows (`NOT LIKE '  %'`) - a string-based heuristic, not a model fact. |
| 20 | Should 3B-2 introduce an explicit pizza group? | [DECISION] **Recommended yes** for a maintainable future (see section 6). |

**Section verdict:** the line model is fine for *display and persistence today* but is
the root cause of every "edit/duplicate/group a pizza" difficulty. The string-heuristic
in reporting (`NOT LIKE '  %'`) is the clearest symptom that grouping is implicit.

---

## 6. The Critical Architecture Fork

The fork: **explicit `PizzaGroup` model vs. UI-side sibling reconciliation.**

| # | Question | Answer |
|---|----------|--------|
| 1 | Bugs if grouping stays implicit? | Detached toppings, wrong duplicate/increment, reporting miscounts (the `NOT LIKE '  %'` heuristic breaks if an item legitimately starts with spaces), edit-pizza ambiguity. |
| 2 | UI actions assuming line-level editing? | All current cart actions (increment/decrement/duplicate/remove/notes) are line-scoped. |
| 3 | Future actions needing pizza-level? | Edit pizza, group-duplicate, group-qty, half-and-half, combos. |
| 4 | Current model makes receipts harder? | No - receipts are fine (indented lines read well). |
| 5 | ...reports harder? | Yes - top-items relies on a string heuristic, not a type. |
| 6 | ...history harder? | Mildly - history shows lines, can't reconstruct a true pizza object. |
| 7 | ...duplication harder? | Yes - duplicating "a pizza" means duplicating N sibling lines coherently. |
| 8 | ...quantity ambiguous? | Yes - incrementing a base line doesn't scale its toppings. |
| 9 | ...discounts harder? | Not today (discount is order-level), but per-pizza promos would be hard. |
| 10 | ...KDS harder? | Yes - a kitchen view wants "one pizza with its toppings," not loose lines. |
| 11 | Would explicit `PizzaGroup` simplify the domain? | [DECISION] Yes - it makes edit/duplicate/group-qty/KDS natural and kills the reporting heuristic. |
| 12 | Would it require a DB migration? | Yes if persisted - a nullable `GroupId` column on `OrderLines` (migration `0006`). |
| 13 | `PizzaGroupId` without breaking legacy orders? | [YES] Nullable column; legacy rows have null group = standalone lines. |
| 14 | Existing cart lines get optional group IDs? | Yes - `CartLine.GroupId` (nullable Guid); standalone items leave it null. |
| 15 | Toppings become child modifiers? | [DECISION] Recommended: model toppings as children of the base within a group, while keeping per-line persistence for compatibility. |
| 16 | Old orders readable forever? | [YES] Must remain a hard rule (nullable group, no destructive migration). |
| 17 | Migration idempotent? | [YES] Follow the `EnsureColumnExists` pattern (proven by 0002-0005 + the upgrade test). |
| 18 | Introduce grouping behind services first? | [YES] - put `PizzaGroup` in `CartStateService`/a builder service before any Form1 change. |
| 19 | Can Form1 stay mostly unchanged at first? | [YES] Phase 1 = model + service + tests, no UI; Phase 2 = surface edit/group UI. |
| 20 | Which approach is easiest to test? | The **explicit model** - a `PizzaGroup` is a pure, unit-testable object; UI-side reconciliation spreads untestable logic into Form1. |

**Recommendation:** introduce an explicit, nullable, service-first `PizzaGroup`
abstraction **before** building the edit-pizza UI. It is more upfront work but it is
the only path that stays testable and stops grouping logic from leaking into Form1 -
exactly the direction AGENTS.md mandates ("move logic out of UI").

---

## 7. Cart and Checkout

| # | Q | A |
|---|---|---|
| 1 | Every cart line uniquely identified? | [YES] Stable `CartLine.Id` Guid, carried in `lvi.Tag`. |
| 2 | Cart serializable/restorable? | [NO] In-memory; no serialization. |
| 3 | Cart survives a crash? | [NO]. |
| 4 | Draft orders? | [NO]. |
| 5 | Parked orders? | [NO]. |
| 6 | Multiple open orders? | [NO] Single cart. |
| 7 | Customer-specific notes? | [PARTIAL] Line notes yes; order/customer-level note no. |
| 8 | Cart notes vs kitchen notes separated? | [NO] One notes field per line. |
| 9 | Price changes during an order handled safely? | [PARTIAL] Live totals recompute; no snapshot lock until submit. |
| 10 | Old cart items keep original prices? | [PARTIAL] `UnitPrice` is captured on the line at add-time, so yes within a session; persisted orders snapshot price at save. |
| 11 | Promotions previewed before checkout? | [PARTIAL] Promo applies at checkout; live preview is limited. |
| 12 | Invalid promos explain why? | [PARTIAL] `PromoEngine` returns a message; unknown codes silently no-op in `GetTotals` (by design - validate via PromoEngine first). |
| 13 | Staff price override? | [NO]. |
| 14 | Overrides require PIN? | [NO] (no overrides). |
| 15 | Discounts require manager approval? | [NO] Any promo code applies freely - including FREESHIP (100%). A real owner-trust gap. |
| 16 | Checkout without customer details? | [PARTIAL] Validation requires some fields; depends on `OrderValidator`. |
| 17 | Which customer fields truly required? | [UNVERIFIED in this doc] - governed by `OrderValidator`; worth an explicit product decision. |
| 18 | Payment method changed after submission? | [NO] Orders are effectively immutable post-submit. |
| 19 | Payment reference corrected safely? | [NO] No post-submit edit. |
| 20 | Cash change calculated and displayed? | [YES] `Order.Change = AmountPaid - AmountDue`. |

---

## 8. Money, Tax, and Discount (a real strength - pushed harder)

| # | Q | A |
|---|---|---|
| 1 | Exactly one money source of truth? | [YES] `MoneyTruthService`. |
| 2 | Every screen shows the same total? | [YES] Live total + confirm + status bar all use it. |
| 3 | Every receipt matches the saved order? | [YES] Both derive from `Order.Items` / the same totals. |
| 4 | Every report matches history? | [YES] Reports read persisted orders. |
| 5 | GST always traceable to net? | [YES] `Tax = RoundMoney(Net * 0.15)`. |
| 6 | Discounts before GST everywhere? | [YES] Enforced post Phase 0/1. |
| 7 | Rounding consistent across cart/receipt/history/reports? | [YES] `RoundMoney` everywhere. |
| 8 | Negative totals impossible? | [YES] `Net = Max(Subtotal - Discount, 0)`. |
| 9 | 100% discount possible? | [YES] **FREESHIP = 1.00** zeroes the order. Intended? Probably not as an ungated counter action. |
| 10 | Free items possible? | [PARTIAL] Via FREESHIP order-level; no per-item free flag. |
| 11 | Delivery fees taxed correctly? | [NO] No delivery fee line exists (only a delivery-minutes estimate). |
| 12 | Surcharge rules later? | [FUTURE] Would slot into MoneyTruthService cleanly. |
| 13 | Coupon stacking prevented/intentional? | [PARTIAL] Single promo field; stacking not supported (effectively prevented). |
| 14 | Promo usage audited? | [NO]. |
| 15 | Expired promo codes? | [NO] No expiry concept. |
| 16 | Manager-only discounts? | [NO]. |
| 17 | Refunds reverse GST correctly? | [NO] No refund workflow. |
| 18 | Voided orders excluded from revenue? | [YES] Summary filters `Status = 'Active'`. |
| 19 | Deleted vs voided separated? | [PARTIAL] Delete removes rows; void retains. They are different paths but delete leaves no trace. |
| 20 | Explain every cent in the final total? | [YES] The subtotal->discount->net->GST->total chain is fully traceable. |

**Section verdict:** the money engine is the product's strongest, most production-like
asset. The gaps are **governance** (ungated 100% promo, no promo audit/expiry, no
refund), not arithmetic.

---

## 9. Receipts

| # | Q | A |
|---|---|---|
| 1 | Everything the customer needs? | [PARTIAL] Items, money chain, payment, change, ETA - yes; branding/contact/GST# - no. |
| 2 | Everything the shop needs? | [PARTIAL] Missing order number, kitchen copy, GST registration line. |
| 3 | Too much sensitive info? | [NO] No card data; references only. |
| 4 | Payment references masked? | [YES] `PaymentReferenceHelper` masks/normalizes. |
| 5 | Notes readable but not confusing? | [YES] Indented `    - note` under the item. |
| 6 | Discounts shown clearly? | [YES] Discount + Net lines when discount > 0. |
| 7 | GST shown clearly? | [YES]. |
| 8 | Save/copy/print/skip? | [YES] `ReceiptOptionsDialog`. |
| 9 | Reprint later? | [PARTIAL] Order History "View Details" shows a text receipt; no exact reprint of the original receipt artifact. |
| 10 | Voided receipt marked voided? | [NO]. |
| 11 | Shop name/address/phone/GST#/footer? | [NO] Hardcoded store header only; not owner-configurable. |
| 12 | Receipt templates customizable? | [NO]. |
| 13 | Width matches thermal printers? | [PARTIAL] Fixed-width text (~55 cols); not validated on a real 58/80mm printer. |
| 14 | Long notes wrap safely? | [PARTIAL] Stored verbatim; receipt line is text - wrapping behavior unverified on hardware. |
| 15 | Kitchen vs customer copy? | [NO]. |
| 16 | Order number + pickup time? | [NO] order number on receipt; ETA only. |
| 17 | Receipt failure without losing order? | [PARTIAL] Order saves before/independent of receipt display path; worth an explicit guarantee + test. |
| 18 | Receipt text tested independently of UI? | [YES] `ReceiptWriterTests` on `Build(order)`. |
| 19 | Receipts exported for audit? | [PARTIAL] Save-to-file exists; not an audit pipeline. |
| 20 | Receipts prove the money chain? | [YES]. |

---

## 10. Order History

| # | Q | A |
|---|---|---|
| 1 | Find by date/amount/item/customer/reference? | [PARTIAL] Search covers customer/region/payment/date; **item and amount search are limited** (`Search` SQL matches name/region/method/date). |
| 2 | Show full pizza composition? | [PARTIAL] Shows lines incl. indented toppings; not a grouped pizza. |
| 3 | Notes viewable clearly? | [YES] `BuildOrderDetailText` prints `      - note`. |
| 4 | Filter voided? | [PARTIAL] Status shown; explicit "hide voided" toggle unverified. |
| 5 | Deleted orders auditable? | [NO] Delete is destructive. |
| 6 | Replace delete with void/archive? | [DECISION] **Recommended** - delete-with-no-trace is the sharpest audit gap. |
| 7 | Destructive actions require PIN? | [YES] Recent-staff-auth gate on void/delete. |
| 8 | Record who voided? | [NO]. |
| 9 | Record why voided? | [NO]. |
| 10 | Edits after payment? | [NO]. |
| 11 | CSV export useful? | [YES] Export builders, tested. |
| 12 | Searchable under pressure? | [UNVERIFIED]. |
| 13 | Old orders readable after migrations? | [YES] Backward-safe migrations + the upgrade test. |
| 14 | Corrupted orders detected? | [NO]. |
| 15 | Payment status shown? | [PARTIAL] Method/reference shown; no paid/unpaid lifecycle. |
| 16 | Details copyable? | [PARTIAL] MessageBox detail; copy is OS-level. |
| 17 | Details reprintable? | [PARTIAL] As text detail, not original artifact. |
| 18 | Show original prices? | [YES] Persisted line `Price` is the sale-time value. |
| 19 | Reports and history reconcile? | [YES] Same persisted source. |
| 20 | Owner trusts history as truth? | [PARTIAL] Yes for money; **no** for "who did what" (no audit). |

---

## 11. Reporting

| # | Q | A |
|---|---|---|
| 1 | Daily closing report? | [YES] End-of-day (Z-report). |
| 2 | Weekly report? | [PARTIAL] Date-range summaries exist; "weekly" is a range query. |
| 3 | Monthly pricing report? | [PARTIAL] Same range mechanism; no dedicated pricing view. |
| 4 | Best sellers? | [YES] Top items. |
| 5 | Most popular sizes? | [NO] Items are by name string, not size-aggregated. |
| 6 | Most popular toppings? | [PARTIAL] Topping rows exist but are excluded from top-items by heuristic. |
| 7 | Promos that reduce revenue most? | [NO] No promo reporting. |
| 8 | Payment method split? | [YES] `GetPaymentBreakdown`. |
| 9 | Staff actions in reports? | [NO] No per-staff data. |
| 10 | Voids/discounts visible? | [PARTIAL] Discount totals persist per order; no void/discount report. |
| 11 | Cash expected vs received reconciled? | [NO] No cash-drawer/shift reconciliation. |
| 12 | Exclude voided? | [YES] Summaries filter Active. |
| 13 | Tax summaries? | [PARTIAL] Per-order GST persists; aggregate tax export is [PARTIAL]. |
| 14 | CSV export clean? | [YES] Tested builders. |
| 15 | Opens in Excel cleanly? | [PARTIAL] CSV is plain; Excel quirks unverified. |
| 16 | Handles large volumes? | [UNVERIFIED] SQLite scales well; not load-tested. |
| 17 | Fast on local SQLite? | [YES] Indexed on OrderDate/OrderId. |
| 18 | Compare date ranges? | [PARTIAL] Single range per query; no side-by-side compare. |
| 19 | Tested without UI dialogs? | [YES] Content builders are `internal static` + tested. |
| 20 | Helps owner decide tomorrow? | [PARTIAL] Top items + EOD help; a real dashboard would help more. |

---

## 12. Staff, Security, and Trust

| # | Q | A |
|---|---|---|
| 1 | Actions any staff can do? | Order entry, checkout, history view. |
| 2 | Actions requiring PIN? | Settings, history void/delete (recent-auth gate). |
| 3 | Actions requiring manager PIN? | [NO] No manager tier. |
| 4 | Per-staff PIN? | [NO] Single staff PIN. |
| 5-8 | Staff identity on orders/voids/discounts/price-changes? | [NO] across the board - no actor recorded anywhere. |
| 9 | Roles operator/supervisor/owner? | [NO]. |
| 10 | Failed PIN attempts logged? | [PARTIAL] Lockout/throttle state exists; not an owner-visible log. |
| 11 | Lockout visible to owner? | [NO]. |
| 12 | DB encrypted? | [NO] Plain SQLite at rest. |
| 13 | Realistic threat model? | Local-machine trust: protects against casual misuse + card-data exposure, not a determined local attacker. |
| 14 | Staff can tamper with local files? | [YES] Files are user-accessible; no integrity protection. |
| 15 | Backups expose sensitive data? | [PARTIAL] Backups are plain DB copies; same exposure as the DB. |
| 16 | References masked everywhere? | [YES] Via helper. |
| 17 | Phone numbers protected? | [NO] Stored plain. |
| 18 | Avoid storing unnecessary PII? | [PARTIAL] Collects customer contact; no minimization policy. |
| 19 | Audit logs append-only? | [NO] No audit log. |
| 20 | Honestly explain its boundary? | [YES] "Local desktop trust model, not a hardened multi-user platform." |

**Section verdict:** PIN hardening is genuinely good; the trust *story* is honest. The
missing piece for owner credibility is **identity + append-only audit**, not encryption.

---

## 13. Backup, Restore, Disaster

| # | Q | A |
|---|---|---|
| 1 | Recover from accidental deletion? | [PARTIAL] Restore from a backup predating the deletion. |
| 2 | DB corruption? | [PARTIAL] Restore from backup; no corruption *detection*. |
| 3 | Failed migration? | [PARTIAL] Migrations are guarded/idempotent; no automatic rollback. |
| 4 | Power loss during save? | [PARTIAL] Saves are transactional (atomic) - the order either lands or doesn't. |
| 5 | Crash during checkout? | [NO] In-flight cart lost. |
| 6 | Wrong backup restored? | [PARTIAL] Restore makes a safety copy first. |
| 7 | Restore creates safety copy? | [YES]. |
| 8 | Backup frequency configurable? | [PARTIAL] Daily auto + manual; frequency config unverified. |
| 9 | Backup location changeable? | [UNVERIFIED]. |
| 10 | Export to USB? | [PARTIAL] Files are copyable; no built-in export-to-USB. |
| 11 | Backup files named clearly? | [PARTIAL] Timestamped names. |
| 12 | Show last successful backup? | [PARTIAL] View-backups lists them. |
| 13 | Warn if backups failing? | [NO]. |
| 14 | Prune old backups safely? | [YES] Rolling retention. |
| 15 | Restore tested automatically? | [PARTIAL] Backup service has tests; full restore-flow coverage is [PARTIAL]. |
| 16 | Owner understands backup status? | [UNVERIFIED]. |
| 17 | Fresh install imports old DB? | [YES] Legacy ndjson/json migration + DB reuse. |
| 18 | Migrations run safely after restore? | [YES] Migrator runs on open. |
| 19 | Protects against ransomware? | [NO] - honestly, no. |
| 20 | Worst data-loss scenario? | Crash mid-order = lost cart (no draft); or local file deletion between backups = lost since-last-backup orders. |

---

## 14. UX and Operator Speed

| # | Q | A (direction) |
|---|---|---|
| 1 | Slowest common task? | [UNVERIFIED] - likely re-entering a pizza you can't edit (forces remove + rebuild). |
| 2 | Most confusing screen? | [UNVERIFIED] - candidate: the dense single Form1 with many controls. |
| 3 | Most dangerous button? | Clear Order / Delete (mitigated by confirm/PIN). |
| 4 | Unclear labels? | [UNVERIFIED] - needs an operator pass. |
| 5 | Touch-friendly? | [NO] Mouse/keyboard desktop layout. |
| 6 | Keyboard-friendly? | [PARTIAL] Shortcuts exist; cart context-menu actions are mouse-only. |
| 7 | One-click? | [PARTIAL] Cart steppers/duplicate are one-click. |
| 8 | Undoable? | [NO] No undo. |
| 9 | Larger visuals? | [FUTURE] Touch/large-target mode. |
| 10 | Hide until needed? | [PARTIAL] Tabs stage the flow. |
| 11 | Use color carefully? | [UNVERIFIED]. |
| 12 | Icons? | [PARTIAL] Mostly text. |
| 13 | Never rely on color alone? | [UNVERIFIED] - accessibility item. |
| 14 | Small screen? | [UNVERIFIED]. |
| 15 | Touch monitor? | [NO]. |
| 16 | High DPI? | [UNVERIFIED] WinForms DPI is a known risk. |
| 17 | Poor eyesight? | [UNVERIFIED]. |
| 18 | Noise/pressure/interruption? | [UNVERIFIED]. |
| 19 | Always "what is in this order?" | [YES] lvOrder is always visible. |
| 20 | Always "what do I do next?" | [PARTIAL] Staged tabs imply flow; not an explicit guide. |

---

## 15. Accessibility

Honest summary: **[PARTIAL] at best, mostly [UNVERIFIED].** WinForms gives baseline
accessibility (some `AccessibleName`s exist, e.g. on `lvOrder`), but **no assistive-tech
QA pass has been done.**

| # | Q | A |
|---|---|---|
| 1 | Usable without a mouse? | [PARTIAL] Mostly, except context-menu cart actions. |
| 2 | Logical tab order? | [UNVERIFIED]. |
| 3 | Shortcuts discoverable? | [PARTIAL] Tooltips exist; no shortcut legend. |
| 4 | Labeled for screen readers? | [PARTIAL] Some AccessibleNames; not comprehensive. |
| 5 | Text large enough? | [UNVERIFIED]. |
| 6 | High contrast works? | [UNVERIFIED]. |
| 7 | Windows scaling breaks layout? | [UNVERIFIED] - likely risk. |
| 8 | Error messages readable? | [PARTIAL] MessageBox-based. |
| 9 | Modal focus correct? | [PARTIAL] Dialogs set AcceptButton/CancelButton. |
| 10 | Escape/cancel safely? | [YES] Cancel buttons + dialog results. |
| 11 | Disabled buttons explained? | [PARTIAL] Greyed (e.g. Decrease at qty 1) without text reason. |
| 12 | Required fields marked? | [UNVERIFIED]. |
| 13 | Receipt text readable? | [YES] Monospace text. |
| 14 | List views keyboard-navigable? | [PARTIAL] Standard ListView keyboard works; custom actions don't. |
| 15 | Context actions available elsewhere? | [NO] Cart actions are context-menu-only - an accessibility + discoverability gap. |
| 16 | Color-blind status understanding? | [UNVERIFIED]. |
| 17 | Assistive tech reads order details? | [UNVERIFIED]. |
| 18 | Older hardware? | [YES likely] .NET 4.8 / SQLite are light. |
| 19 | Accessibility manually QA-tested? | [NO]. |
| 20 | Improvable without UI rewrite? | [YES] Incrementally (AccessibleNames, tab order, a keyboard path to cart actions). |

---

## 16. Data Model

| # | Q | A |
|---|---|---|
| 1 | Schema aligned with domain? | [PARTIAL] Good for orders/lines/settings; **pizza grouping is unmodeled** (the fork). |
| 2 | Orders immutable post-submit? | [YES, effectively]. |
| 3 | Lines immutable post-submit? | [YES] (save replaces all lines). |
| 4 | Edits create adjustment records? | [NO]. |
| 5 | Voids create audit records? | [NO]. |
| 6 | Discounts own table? | [NO] Discount fields live on Orders. |
| 7 | Payment references own table? | [NO] On Orders. |
| 8 | Customers separate from orders? | [NO] Denormalized onto the order. |
| 9 | Staff separate from PIN settings? | [NO] Single PIN in Settings. |
| 10 | Pizza groups persisted? | [NO] - the recommended `0006` migration. |
| 11 | Toppings child records? | [NO] Sibling lines. |
| 12 | Notes structured or plain? | Plain (flattened canonical string) - intentional for v2.74.0; structured chips persist only in-memory. |
| 13 | Item prices snapshotted at sale time? | [YES] `OrderLines.Price` is sale-time. |
| 14 | Menu price history? | [NO] Settings hold current price only. |
| 15 | Migrations reversible? | [NO] Forward-only (with idempotent guards). |
| 16 | Tested against old sample DBs? | [YES] Pre-0005 upgrade test (the pattern can extend to a real fixture DB). |
| 17 | Detect schema mismatch? | [PARTIAL] `SchemaHistory` tracks applied migrations; no hard version assertion on open. |
| 18 | Legacy nulls load safely? | [YES] Normalized to empty/defaults. |
| 19 | Large DBs perform? | [UNVERIFIED] - indexed, but unbenchmarked. |
| 20 | Every saved order reconstructable? | [PARTIAL] As lines, yes; as a grouped pizza, no. |

---

## 17. Engineering Architecture

| # | Q | A |
|---|---|---|
| 1 | Logic still in Form1? | Control reading, order orchestration, lvOrder render, context-menu wiring, dialog launching. |
| 2 | Extract next? | A **pizza builder / view-model** + the `PizzaGroup` model (see 6). |
| 3 | Cart service? | `CartStateService`. |
| 4 | Checkout service? | `CheckoutWorkflowService`. |
| 5 | Persistence? | `OrderRepository`. |
| 6 | Receipt text? | `ReceiptWriter`. |
| 7 | Money truth? | `MoneyTruthService`. |
| 8 | Validation? | `OrderValidator`. |
| 9 | Staff auth? | `StaffAuthSession` / `PinSecurity`. |
| 10 | Reporting? | `OrderRepository` aggregates + report forms. |
| 11 | Boundaries clear? | [PARTIAL] Services are clear; Form1 is still a hub. |
| 12 | Models too UI-shaped? | [PARTIAL] `OrderItem`/`CartLine` are reasonable DTOs. |
| 13 | UI leaking into business logic? | [LOW] Services avoid WinForms refs (ReceiptWriter is explicitly UI-free). |
| 14 | Tests behavior-focused? | [YES] mostly; some reflection on internals (acknowledged trade-off). |
| 15 | Abstractions helping? | [YES] Money/cart/checkout seams pay off. |
| 16 | Duplication across cart/order/receipt/history models? | [PARTIAL] Two `OrderLineRecord` builders is the notable duplication. |
| 17 | New features without touching many files? | [PARTIAL] Notes touched ~12 files end-to-end (inherent to full-stack features). |
| 18 | Form1 shrinkable incrementally? | [YES] - proven trajectory. |
| 19 | Architecture honest for WinForms? | [YES]. |
| 20 | Next smallest refactor, biggest payoff? | **Unify the two `OrderLineRecord` builders**, then extract a pizza builder/view-model. |

---

## 18. Testing and QA

| # | Q | A |
|---|---|---|
| 1 | Top 20 must-never-break flows? | Order build, confirm, submit, receipt, persist, history load, void, delete-gate, promo+GST, notes end-to-end, migration upgrade, payment/change, status-bar total, clear, duplicate, increment/decrement floor, package smoke, coverage gate, backup, settings price->total. |
| 2 | Money edge cases tested? | [YES] discount/net/GST/rounding cases. |
| 3 | Promo + GST tested? | [YES]. |
| 4 | Notes cart->receipt->history tested? | [YES] incl. an end-to-end submit test. |
| 5 | Migrations from old schemas tested? | [YES] pre-0005 upgrade test. |
| 6 | Backup/restore tested? | [PARTIAL]. |
| 7 | Reports against known data? | [YES] content builders. |
| 8 | Voided orders in reports tested? | [PARTIAL]. |
| 9 | Payment reference masking tested? | [PARTIAL] helper covered. |
| 10 | PIN lockouts tested? | [YES]. |
| 11 | UI smoke tests stable? | [YES] STA + DialogAutoCloser; clipboard avoided. |
| 12 | Tests too tied to WinForms internals? | [PARTIAL] Some reflection; mitigated by internal seams. |
| 13 | Manual QA documented? | [YES] section 20 of the brief + this doc. |
| 14 | Release artifacts smoke-tested? | [YES]. |
| 15 | Checksums verified? | [YES] SHA256 sidecar + smoke checks it. |
| 16 | Tests run on clean machines? | [YES] GitHub Actions. |
| 17 | Run before every release? | [YES] gated. |
| 18 | Flaky tests tracked? | [PARTIAL] Clipboard lesson learned; no formal flake tracker. |
| 19 | Dangerous workflows manually verified? | [YES] (the notes GUI pass is the current open item). |
| 20 | Prove readiness without overclaiming? | [YES] - this is a genuine strength. |

---

## 19. Release and Distribution

| # | Q | A |
|---|---|---|
| 1 | Portable ZIP enough for real users? | [PARTIAL] Enough for a developer/demo; a non-technical owner wants an installer. |
| 2 | Installer? | [NO] - high-value for real adoption. |
| 3 | Auto-update? | [NO]. |
| 4 | First-run setup guide? | [NO] (FIRST-RUN.md exists as a doc, not in-app). |
| 5 | Creates data dir automatically? | [YES] `%APPDATA%\PizzaExpress`. |
| 6 | Detect missing dependencies? | [NO]. |
| 7 | Show version info? | [PARTIAL] AssemblyVersion exists; in-app display unverified. |
| 8 | User-friendly release notes? | [PARTIAL] CHANGELOG is engineer-oriented. |
| 9 | Separate user vs engineering notes? | [PARTIAL]. |
| 10 | Upgrade warnings? | [NO]. |
| 11 | SHA256 each release? | [YES]. |
| 12 | Verify DB compat on startup? | [PARTIAL] Migrator runs; no explicit compat assertion. |
| 13 | Old releases downloadable? | [YES] GitHub releases. |
| 14 | Sample/demo data? | [NO]. |
| 15 | Training mode? | [NO]. |
| 16 | Portable vs installed differ? | [N/A] portable only. |
| 17 | Logs easy to find? | [PARTIAL] Crash log exists; discoverability unverified. |
| 18 | Crash reports local-only? | [YES] local crash log. |
| 19 | Rollback supported? | [PARTIAL] Reinstall older ZIP + restore DB. |
| 20 | Non-developer can install and start? | [UNVERIFIED] - the installer + first-run gap is the blocker. |

---

## 20. Real Shop Readiness

The honest answer to almost all of section 20 is **[UNVERIFIED] / [NO]**: **no real
pizza shop owner or operator has tested this, and no full mock business day has been
run.** That is the single biggest non-code gap to "early MVP."

| # | Q | A |
|---|---|---|
| 1-10 | Owner/operator review, rush test, full mock day, mistakes/confusion/love/trust observed? | [NO] - none done. This is the highest-leverage unticked box. |
| 11 | Hardware they'd use? | [UNVERIFIED] - likely a low-end Windows PC + thermal printer. |
| 12 | Receipt printer? | [PARTIAL] Print path exists; thermal-tested no. |
| 13 | Cash drawer? | [NO] No drawer integration/reconciliation. |
| 14 | Barcode? | [NO]. |
| 15 | EFTPOS? | [NO] - and out of scope by constraint. |
| 16 | Multiple terminals? | [NO] - out of scope. |
| 17 | Kitchen display? | [NO] - future. |
| 18 | Delivery tracking? | [NO]. |
| 19 | Customer lookup? | [NO] - cheap future win. |
| 20 | Pay for support/customization/install? | [UNVERIFIED] - the real market test. |

---

## 21. Competitive

| # | Q | A |
|---|---|---|
| 1 | Commercial POS do better? | Payments, hardware, multi-terminal, inventory, support, polish. |
| 2 | ...worse? | Cost, lock-in, offline dependence on cloud, setup complexity. |
| 3 | Table stakes? | Reliable checkout, receipts, history, reports, price control - **mostly met**. |
| 4 | Unnecessary for a small pizza shop? | Multi-terminal, deep inventory, loyalty platforms. |
| 5 | Would violate zero-budget? | Payment gateways, cloud sync, paid hardware SDKs. |
| 6 | Approximable locally? | Reporting dashboard, customer lookup, branded receipts, drafts. |
| 7 | Beat on simplicity? | [YES] credible. |
| 8 | Beat on offline reliability? | [YES] once drafts/recovery land. |
| 9 | Beat on pizza clarity? | [YES] with the pizza-group model. |
| 10 | Beat on owner control? | [YES] settings-backed pricing. |
| 11 | Beat on no-subscription? | [YES] inherently. |
| 12-17 | Look more professional / less prototype / more trustworthy / easier to demo/explain / defensible portfolio? | Installer + branded receipts + audit + first-run + a real operator video. |
| 18 | Never copy from bloated POS? | Feature sprawl, mandatory cloud, complex setup. |
| 19 | Definitely copy from mature POS? | Drafts/parked orders, void-with-reason audit, shift/cash reconciliation, order numbers. |
| 20 | Smallest credible feature set? | Current core + **drafts + audit + first-run + branded receipt**. |

---

## 22. Feature Roadmap

### Must-Have Next (ranked)

| # | Q | Recommendation |
|---|---|---|
| 1 | Edit-pizza next? | Yes, but **after** the pizza-group model. |
| 2 | Grouping before edit UI? | **Yes** - model/service first (section 6). |
| 3 | Draft autosave before advanced features? | **Yes - this is arguably #1 for shop credibility.** |
| 4 | Audit before manager controls? | Yes - void-with-audit is the trust unlock. |
| 5 | First-run before installer? | Yes - cheaper, higher immediate value. |
| 6 | Manual QA before new roadmap? | Yes - run the operator pass. |
| 7 | Operator testing before KDS? | Yes - KDS is premature. |
| 8 | Reporting polish before loyalty? | Yes. |
| 9 | Receipt customization before payments? | Yes (payments are out of scope anyway). |
| 10 | Cash reconciliation before inventory? | Yes. |

### Nice-to-Have

Customer phone lookup, favorites/quick combos, training/demo mode, kitchen copy
receipts, item images, touchscreen layout, dark mode, menu CSV import/export, loyalty
notes - all [FUTURE], all compatible with the constraints, none blocking MVP.

### Dangerous or Expensive (all [FUTURE]/[NO] under current constraints)

Payment gateway, cloud sync, multi-register, online ordering, mobile app, inventory,
accounting integration, hardware integrations, encrypted DB, auto-update. **Most
violate zero-budget/local-first; do not attempt as part of the MVP push.** (Encrypted
DB and auto-update are the only two that could stay free - and even those are post-MVP.)

---

## 23. "World's Best" Extreme (aspirational - mostly [FUTURE])

| # | Q | Honest answer |
|---|---|---|
| 1 | Best offline-first pizza POS for indies? | Achievable as a niche claim with drafts + audit + first-run + one real-shop validation. |
| 2 | Run a year without losing an order? | Needs drafts/crash-recovery + backup-failure warnings; not there yet. |
| 3 | Non-technical owner installs/configures/uses alone? | Needs installer + first-run + settings UX polish. |
| 4 | Survive power cuts gracefully? | Partially (atomic saves); fully needs draft recovery. |
| 5 | 10,000 orders without slowing? | Likely (SQLite + indexes); unproven - benchmark it. |
| 6 | One-click owner EOD report? | Close - EOD exists; "one click + branded export" is the polish. |
| 7 | Faster staff training than competitors? | Needs training/demo mode. |
| 8 | Mistakes drop dramatically? | Needs undo + clearer composition + operator testing. |
| 9 | Every pizza variation without clutter? | Needs the group model + modifier UI. |
| 10 | Expert vs guided modes? | [FUTURE] strong idea. |
| 11 | Perfect audit while staying simple? | The append-only audit log is the key; very achievable. |
| 12 | Detect suspicious staff activity? | Requires identity + audit first. |
| 13 | Recommend menu changes from sales? | [FUTURE] analytics. |
| 14 | Predict busy periods? | [FUTURE]. |
| 15 | Suggest prep quantities? | [FUTURE]. |
| 16 | Auto weekly business summary? | [FUTURE] - builds on existing reports. |
| 17 | Health-check dashboard (DB/backups/settings)? | **High-value, low-cost, on-brand** - recommend as a near-term differentiator. |
| 18 | Benchmark of responsible WinForms modernization? | [YES] - already credible; this is the portfolio crown. |
| 19 | Teaching repo for legacy refactoring? | [YES] - already true. |
| 20 | Best portfolio proof of product-minded engineering? | [YES] with the honest-scope framing. |

---

## 24. "Impossible" / Moonshot (stretch thinking - all [FUTURE])

These are framing exercises, not roadmap. The consistent lesson each one teaches:

| # | Prompt | What it teaches the product |
|---|--------|-----------------------------|
| 1 | Run flawlessly 10 years | Forward-only safe migrations + readable-forever orders (already a principle). |
| 2 | Internet never existed | Local-first is already the identity - lean into it. |
| 3 | 5 seconds per order | Repeat-last + favorites + keyboard-only path. |
| 4 | Blind operator | Full accessibility pass + non-context-menu action paths. |
| 5 | A child trains a new staffer | Guided/training mode + dead-simple flow. |
| 6 | Recover from every crash | Draft autosave + atomic writes everywhere. |
| 7 | Explain every bug to the owner | Health-check dashboard + readable logs. |
| 8 | Every action undoable | An undo stack on cart + soft-delete everywhere. |
| 9 | 1M local orders | Benchmark + pagination + archival. |
| 10 | 15-year-old PC | Keep .NET 4.8 footprint light (already). |
| 11 | Owner can't read technical English | Iconography + minimal text + localization hooks. |
| 12 | Every receipt legally important | Order numbers + immutable audit + void marking. |
| 13 | Operate during a power outage | UPS + draft recovery; document the limit honestly. |
| 14 | Each mistake costs $100 | Confirmations on destructive actions + undo + audit. |
| 15 | Staff actively bypass controls | Per-staff identity + append-only audit + manager tier. |
| 16 | Partially corrupted DB | Corruption detection + safe-mode + restore. |
| 17 | Certified restaurant-grade | Out of scope - and honest to say so. |
| 18 | Beat Square/Toast only on simplicity | The realistic winning lane. |
| 19 | Whole UI on three buttons | Forces a brutal prioritization of the core flow. |
| 20 | Most trusted local-first POS ever | = audit + reliability + honesty, compounded over time. |

---

## 25. Brutally Honest Product Readiness

| # | Q | A |
|---|---|---|
| 1 | Stop calling it a prototype when...? | A real shop runs it for a full day without a developer present. |
| 2 | Evidence it's an early MVP? | One real operator + drafts/recovery + first-run + audit. |
| 3 | Evidence it's production-ready? | Multi-shop field use, payments, support process - **not close, and that's fine.** |
| 4 | Only claimed by docs? | Real-world usability, accessibility, printer/hardware behavior. |
| 5 | Proven by automated tests? | Money chain, persistence, notes end-to-end, migrations, packaging. |
| 6 | Proven by manual QA? | The notes GUI flow (current open item) and prior release click-throughs. |
| 7 | Proven by real-user testing? | **Nothing** - zero real users. |
| 8 | Not proven at all? | Rush-hour UX, accessibility, printer output, large-volume performance. |
| 9 | Looks done but may fail in real use? | Duplicate/edit of a multi-line pizza; receipt on real thermal hardware. |
| 10 | Technically good but not user-friendly? | Cart actions hidden in a right-click menu. |
| 11 | User-friendly but architecturally risky? | The implicit pizza grouping. |
| 12 | Impressive but not important? | High coverage % beyond the plateau. |
| 13 | Missing feature that blocks adoption? | Draft/crash recovery + first-run setup. |
| 14 | Missing feature that only blocks big-POS comparison? | Inventory, multi-terminal, payments, KDS. |
| 15 | Limitation to state proudly? | "Local-first, offline, zero-subscription, honest scope." |
| 16 | Fix next? | Drafts + audit + the pizza-group model. |
| 17 | Don't fix yet? | Payments, cloud, multi-register, inventory. |
| 18 | Over-engineering? | Chasing coverage past the headless-testable plateau. |
| 19 | Under-engineering? | Audit/identity; draft persistence; first-run UX. |
| 20 | Skeptical owner rejects immediately if...? | It loses an order on a crash, or can't be installed without a developer. |

---

## 26. Best Next Product Decisions (the answers that matter most)

| # | Q | Recommendation |
|---|---|---|
| 1 | Explicit pizza group before edit-pizza? | **Yes.** Service-first, nullable `GroupId`, migration 0006, no destructive change. |
| 2 | Exact 3B-2 edit UX? | A modal edit dialog (mirror `LineNotesDialog`) showing size/crust/toppings/qty with the **already-built** `CartEditSession.PriceDifference` surfaced live; Save/Cancel semantics; operates on a pizza group, not a loose line. |
| 3 | Minimum operator-tested flow for "early MVP"? | One real operator completing: build (incl. multi-topping) -> edit -> pay -> receipt -> find in history, during a simulated rush, without a developer. |
| 4 | Move delete -> void/audit-first? | **Yes.** Add append-only audit (who/why/when) and make delete a guarded archive. |
| 5 | First-run setup for a non-developer? | In-app first-run: set shop name/address/GST#, prices, staff PIN, backup location - persisted to Settings, shown once. |
| 6 | Manual QA checklist proving visual correctness? | Extend the section-20 checklist into a repeatable, signed-off release QA doc (drafts, edit-pizza, audit, printer). |
| 7 | Reporting output a real owner uses daily? | One-click EOD: sales, GST, payment split, top items, **voids/discounts with reasons** (needs audit), cash expected vs counted (needs reconciliation). |
| 8 | Actions requiring PIN / manager approval? | Promo > a threshold (esp. FREESHIP/100%), price override, void, delete, settings - and record the actor. |
| 9 | Most professional demo path? | Build a multi-topping pizza -> edit it live (price diff) -> apply promo -> pay -> branded receipt -> show it in history + EOD report -> show the green CI/release. |
| 10 | Honest label after next release? | "Early-MVP-candidate local-first pizza POS, validated by one real operator" - only after #3 is actually done. |

---

## 27. The Master Question - answered

> **What is the smallest, safest, most testable increment that makes Pizza Express NZ
> feel more like a real pizza shop POS without violating its strengths (local-first,
> zero-budget, WinForms, SQLite, honest scope, incremental discipline)?**

**The answer is a tightly-sequenced trio, each shippable and fully testable:**

1. **Pizza group model (service-first, no UI):** add a nullable `CartLine.GroupId` +
   a `PizzaGroup` concept in the cart/builder services, persisted via a backward-safe
   `OrderLines.GroupId` migration (`0006`). Pure, unit-testable, Form1 untouched. This
   removes the reporting heuristic and unblocks everything pizza-level.

2. **Phase 3B-2 edit-pizza UI** on top of the group, surfacing the **already-built**
   `CartEditSession.PriceDifference` in a modal (mirroring `LineNotesDialog`). This is
   the operator feature the brief has been pointing at all along.

3. **Shop-credibility layer:** draft/crash recovery (persist the in-flight cart),
   void-with-audit (append-only who/why/when, delete becomes archive), and an in-app
   first-run setup. These convert "a demo that passes tests" into "a tool a real shop
   could run for one day" - which is the actual definition of early-MVP here.

Then, and only then, do the one thing no code can do for you: **put it in front of one
real pizza operator for a simulated rush** (section 20). That single act will teach more
than the next 100 tests - and it is the honest gate between "strong prototype" and
"early MVP."

Everything else in this question bank - payments, cloud, multi-register, inventory, KDS
- is real, but it is *not this product's fight*. The world-class move is to be the most
**trustworthy, recoverable, honestly-scoped offline pizza POS** a single small shop can
run for free, and to keep proving every claim with code, tests, and one real operator.

---

## Appendix: the five highest-leverage gaps (if you only fix a few)

1. **Draft / crash recovery** - the difference between "loses orders" and "shop-trustable."
2. **Void/delete audit with staff identity** - the difference between "owner can't trust staff" and "owner can."
3. **Explicit pizza group model** - the root unblocker for edit/duplicate/group/KDS and the reporting heuristic.
4. **In-app first-run setup + installer** - the difference between "developer demo" and "owner can start alone."
5. **One real-operator validation** - the only evidence that converts "prototype" to "early MVP."

Everything in this document ladders up to those five.
