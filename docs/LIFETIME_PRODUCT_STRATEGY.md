# Pizza Express NZ - Lifetime Product Strategy (Canonical)

**This is the single canonical lifetime document for Pizza Express NZ.** It supersedes
and reconciles the earlier overlapping files:
`docs/CHATGPT_PRODUCT_BRIEF.md`, `docs/CHATGPT_PRODUCT_ANSWERS.md`,
`docs/CHATGPT_WORLD_CLASS_QUESTION_BANK_ANSWERS.md`,
`docs/PRODUCT_QUESTION_BANK_ANSWERS.md`, and the ChatGPT master plan. When those
disagree with this file, this file wins; when this file disagrees with the actual code,
the code wins and this file must be corrected.

**Code-verification stamp:** Every factual claim below was checked against the actual
repository at v2.74.0 (commit `2d41289`) on 2026-06-05. Strategy/opinion is labelled as
such. Aspirations are tagged (see section 3.2). This document fixes the numbering,
encoding, and ASCII defects of the source DOCX conversion and adds code-verified
precisions.

**Permanent north star:** Make the pizza domain honest, keep the app local-first, prove
every critical flow, and never call it production-ready until real operator evidence
exists.

**Read instruction for any agent:** Read the full file before making implementation
decisions. Do not chase cloud, payments, inventory, KDS, multi-register, or enterprise
POS features before the explicit PizzaGroup model, edit-pizza workflow,
recovery/audit/setup, and real-operator validation are complete.

| Field | Canonical value |
|-------|-----------------|
| Document purpose | One canonical lifetime plan for the strongest credible local-first, single-terminal pizza POS MVP. |
| Baseline used | v2.74.0, commit 2d41289, master == origin/master, 592/592 tests, 96.7% package line-rate coverage, green build/test + release workflows. |
| Product truth | Serious prototype / strong portfolio project moving toward early MVP credibility; not production-grade commercial POS yet. |
| Primary next move | Phase 3B-2: explicit PizzaGroup / GroupId domain concept first, edit-pizza UI second. |
| Date | 2026-06-05 |
| Source basis | Product brief + Codex answer bank + Claude Code answer bank + ChatGPT master plan + final reconciliation, all reconciled against live code. |

Honesty note: no document guarantees a future codebase is error-free forever. World-class
status is kept alive by the evidence gates, tests, manual QA, release discipline, and
real-operator validation after every change - not by this file existing.

---

## Code-verified facts (the spine all claims rest on)

Confirmed true in the code at v2.74.0:

- **Money is centralized.** `MoneyTruthService` owns `subtotal -> discount -> net ->
  GST -> total`; GST is on net (post-discount); rounding is `RoundMoney` (AwayFromZero).
  `Order`, `ReceiptWriter`, `OrderConfirmationService`, `LiveTotalService`, and
  `CheckoutWorkflowService` route through it.
- **Promos are hardcoded** in `AppConfig.PromoCodes`: `PIZZA10` (10%), `PIZZA20` (20%),
  `FREESHIP` (**100%** - zeroes the order). Since v2.81.0 a promo is a discount applied
  before payment (not a "Promo Card" payment method), and promos at or above 50%
  re-ask the staff PIN. Still no expiry, usage cap or per-staff audit.
- **A pizza is a group with an explicit recipe (since v2.78.0).** `PizzaGroupBuilder`
  emits a base `pizza` `CartLine` plus `Kind="topping"` sibling lines sharing an in-memory
  `GroupId`; the base line carries `Size`, `Crust` and `Toppings` (`PizzaChoice`), so
  `CartStateService.GetPizzaChoice`/`ReplaceGroup` edit a pizza without parsing display text.
  Persistence still stores flat lines (no `GroupId` column).
- **Reporting infers toppings by string shape.** `OrderRepository.GetTopItems` uses
  `ol.Item NOT LIKE '  %'` - display indentation used as domain meaning. Direct proof
  that grouping is implicit.
- **Cart is in-memory only.** `CartStateService` holds `List<CartLine>`. No draft
  persistence, no parked orders, no crash recovery; closing mid-order loses the cart.
- **Persistence:** `OrderRepository` writes `Orders` + `OrderLines` (incl. `Notes`,
  migration `0005`) transactionally; Save replaces lines (no duplication); legacy
  `Notes` null normalizes to empty. Migrations present: `0001`-`0006`; next is `0007`.
- **One record mapper (since v2.77.0).** `OrderRecordMapper.ToRecord` is the single
  Order -> OrderRecord mapping; `CheckoutWorkflowService.BuildOrderRecord` (used by Form1)
  and `OrderSubmissionService` (not wired into Form1) both delegate to it. New order IDs are
  checked with `IOrderRepository.Exists` so a new order can never replace an old one.
- **Checkout money comes only from the cart (since v2.77.0).** Review totals, Pay and Submit
  read `CartStateService.GetTotals`; the Review/Checkout text boxes are display-only, and any
  Review-tab cart edit invalidates a validated payment.
- **Voids and removals are explained (since v2.80.0).** `VoidOrder(id, reason)` and
  `RemoveOrder(id, reason)` record `StatusReason`/`StatusChangedAt` (migration `0006`); the UI
  no longer erases orders ("Remove Order" = status `Removed`, kept, hidden by default, excluded
  from reports, PIN always re-asked). Still no per-staff identity: the actor is not recorded.
- **Edit pizza is surfaced (v2.78.0).** "Edit pizza..." / double-click opens
  `EditPizzaDialog` (size, crust, toppings, quantity, live Was/Now/Difference), applied via
  `ReplaceGroup`. The older line-level `CartEditSession`/`BeginEdit`/`SaveEdit` remain unused.
- **Security is local-machine trust.** PBKDF2 PINs with lockout/throttling; no card
  storage; references masked. DB is not encrypted at rest.
- **Build/test note for agents:** `Run-Tests.ps1` runs vstest on the prebuilt DLL (it
  does NOT build). TDD loop: `dotnet build` (red) -> implement -> `Run-Tests.ps1`
  (green). `pwsh` is not installed; use Windows PowerShell.

---

# Table of Contents

1. How to use this lifetime document
2. The canonical product truth
3. Source-of-truth baseline and evidence tags
4. Product identity, promise, strategy, and non-goals
5. Complete question-bank reconciliation by product area
6. The critical architecture fork: explicit PizzaGroup
7. Phase 3B-2 implementation plan
8. 30/60/90-day and long-range roadmap
9. Product requirements specification
10. Data model and migration strategy
11. UX, operator speed, accessibility, and receipts
12. Money, tax, discounts, checkout, and payment scope
13. Owner trust: audit, staff, voids, backup, restore, and recovery
14. Testing, QA, real-operator day, and release gates
15. Risk register and no-regret mitigations
16. Agent handoff prompts
17. Lifetime checklists and decision templates
18. Final master plan and permanent operating rules
- Appendix A. Canonical source summary + glossary

---

# 1. How to Use This Lifetime Document

This manual is the long-term operating system for Pizza Express NZ. It reconciles the
product brief, the world-class question bank, the Codex answer bank, the Claude Code
evidence bank, the ChatGPT master plan, and the final consensus.

Use it in four modes:

- **Product mode:** decide what to build, what not to build, and what "world-class" means
  for this specific zero-budget local-first product.
- **Engineering mode:** guide architecture, data model, migrations, services, Form1
  extraction, and testing discipline.
- **QA mode:** prove a release is safe via automated tests, manual GUI checks, simulated
  shop-day validation, and evidence tags.
- **Agent handoff mode:** paste sections into Codex, Claude Code, ChatGPT, or another
  agent so they cannot misunderstand the product truth.

Update it after every release, every schema migration, every major roadmap decision, and
every field-test result. If the code changes but this document does not, this document
becomes historical evidence rather than current truth.

## 1.1 The one rule that protects the product

Do not add production-sounding features until the single-terminal pizza workflow is
excellent, testable, recoverable, and field-validated. A small product with honest scope
can become world-class. A bloated product with unproven features will become fragile.

## 1.2 What this document is not

- Not a promise that the current app is production-ready.
- Not a wish list to build all at once.
- Not permission to chase cloud, payments, inventory, KDS, or multi-register before the
  local pizza flow is strong.
- Not a substitute for reading the actual code before changing it.

# 2. The Canonical Product Truth

## 2.1 Final thesis

Pizza Express NZ is a serious local-first Windows desktop POS prototype for a pizza shop.
It is a strong portfolio project and an increasingly credible early-MVP candidate. It is
not yet production-grade commercial POS software. It should win by being reliable,
simple, local-first, zero-subscription, owner-controlled, and pizza-specific - not by
matching the breadth of Square, Toast, Lightspeed, or enterprise platforms.

## 2.2 One-sentence product promise

Pizza Express NZ helps a small pizza shop take orders quickly, calculate money correctly,
produce receipts, preserve order history, and recover local data without subscriptions or
cloud dependence.

## 2.3 The winning lane

| Dimension | Canonical answer |
|-----------|------------------|
| Best market position | Strongest credible single-terminal, local-first pizza shop POS MVP for a small independent store. |
| Primary user | Counter operator needing fast, clear, recoverable order entry under pressure. |
| Secondary user | Store owner needing money trust, reports, settings, backups, operational confidence. |
| Technical beneficiary | Maintainer/reviewer/recruiter who sees disciplined refactoring, tests, migrations, CI, honest scope. |
| Main architectural unlock | Make pizza a grouped domain concept, not only loose sibling cart lines. |
| Main human unlock | Run one real or simulated operator day and use findings as the MVP gate. |

## 2.4 What must be true before calling it early-MVP credible

- A trained operator can build, edit, pay, receipt, and recover from common mistakes
  without developer help.
- A full pizza with toppings can be edited as one logical object.
- Money totals remain canonical across cart, checkout, receipt, persistence, history,
  reports.
- A draft/in-flight order is not lost by a simple close/crash (after the draft feature).
- Voids and destructive actions are auditable enough for a small owner to trust.
- First-run setup and release distribution are understandable to a non-developer.
- A simulated full shop day has been completed and documented.

## 2.5 What must be true before calling it production-grade

- Real shop field use (not only simulated) without critical failures.
- Hardware/printer behavior validated or explicitly scoped out.
- Payment is integrated properly or clearly declared reference-only with no card
  processing.
- Staff identity, audit, and destructive-action governance strong enough for context.
- Backup/restore/migration/corruption recovery paths tested.
- Support, installation, updates, rollback, release notes are owner-friendly.
- A documented local-machine trust model with no security overclaim.

# 3. Source-of-Truth Baseline and Evidence Tags

## 3.1 Baseline

| Item | Value |
|------|-------|
| Version | v2.74.0 |
| Commit | 2d412897795c670367c3a7198049937d9e00e466 / short 2d41289 |
| Branch state | master == origin/master |
| Test status | 592/592 passing |
| Coverage | 96.7% package line-rate on WindowsFormsApplication3, gate 75% |
| Release artifact | PizzaExpress-2.74.0-portable.zip plus SHA256 sidecar |
| Verified date | 2026-06-05 |
| Primary stack | C# WinForms, .NET Framework 4.8, SQLite + Dapper, MSTest + NSubstitute, GitHub Actions on Windows |

## 3.2 Evidence tags

| Tag | Meaning |
|-----|---------|
| YES | Implemented and supported by code, tests, CI, or release evidence. |
| PARTIAL | Exists but incomplete, fragile, or not fully proven. |
| NO | Not implemented today. An honest gap, not a failure. |
| FUTURE | Deliberate roadmap/moonshot item outside current scope. |
| UNVERIFIED | May be true, but real-world/manual/hardware/human validation has not happened. |
| DECISION | A product or architecture choice to make intentionally before coding. |

## 3.3 Evidence discipline

Every future claim must attach to evidence. Implemented-but-untested: say so.
Automated-tested-but-never-manually-used: say so. Shop-readiness with no operator
evidence: do not claim it. Honesty strengthens the project more than overclaiming.

# 4. Product Identity, Promise, Strategy, and Non-Goals

## 4.1 Identity

Primary identity: local-first pizza shop POS / ordering system. Secondary identities:
strong portfolio project, WinForms modernization case study, teaching repo for
incremental refactoring, zero-budget POS prototype.

## 4.2 Strategy

Become excellent at the narrow workflow that matters most: take a pizza order, modify it
safely, get the money right, produce a reliable receipt, preserve history, back up data,
and give the owner end-of-day confidence.

## 4.3 Ten permanent strategy rules

1. Win on local-first reliability before feature breadth.
2. Make pizza a first-class domain concept before advanced cart recovery or complex
   workflows.
3. Keep money truth centralized; never duplicate calculation rules.
4. Treat Form1 as UI orchestration, not domain meaning.
5. Prefer reversible or auditable actions over destructive actions.
6. Do not add cloud, payment, inventory, KDS, or multi-register before the local core is
   excellent.
7. Every roadmap item must map to operator speed, owner trust, maintainability, or
   evidence credibility.
8. Automated tests prove behavior paths; manual QA proves operator trust.
9. Use real or simulated operator evidence as the early-MVP gate.
10. Never call the product production-ready until field evidence and operational support
    exist.

## 4.4 Non-goals for now

| Non-goal | Reason |
|----------|--------|
| Cloud sync | Breaks local-first simplicity; adds account/security/conflict/ops complexity. |
| Real payment processing | Until checkout/reference flows, audit, and support obligations mature. App captures references only. |
| Inventory | Requires stock rules, waste, supplier workflows, reconciliation, field-specific behavior. |
| Kitchen Display System | Until a pizza is modeled as a group and order lifecycle states exist. |
| Multi-register | Creates concurrency, sync, identity, conflict problems. |
| Generic restaurant platform | Until pizza-first UX is excellent and field-validated. |

# 5. Complete Question-Bank Reconciliation by Product Area

Each area: final answer, current truth, required next move, danger sign, definition of
done.

## 5.1 The one big product question

| Lens | Answer |
|------|--------|
| Canonical | Become the most trustworthy, zero-friction, offline pizza POS a non-technical small-shop owner can run on one Windows terminal. |
| Current truth | Serious local-first prototype with strong engineering maturity; not production POS. |
| Next move | Make the pizza domain honest, then prove operator-ready workflows. |
| Danger sign | Trying to beat SaaS on integrations, cloud, payments, or breadth. |
| Definition of done | A shop-day simulation proves order entry, edit, payment, receipt, history, reports, recovery, owner handoff. |

## 5.2 Product vision

| Lens | Answer |
|------|--------|
| Canonical | Fast pizza orders, correct money, receipt/history/reporting, local data control without subscription. |
| Current truth | Mostly supported; first-run, audit, operator proof incomplete. |
| Next move | Sharpen the story around local-first reliability + pizza-specific clarity. |
| Danger sign | Calling it a generic restaurant system before pizza workflows are excellent. |
| Definition of done | Demo, README, release notes, and UI tell the same honest identity. |

## 5.3 Counter operator

| Lens | Answer |
|------|--------|
| Canonical | Speed, clarity, mistake recovery, minimal thinking, confidence under pressure. |
| Current truth | Add/notes/qty/duplicate/review/payment/receipt exist; full pizza editing missing. |
| Next move | Build edit-pizza as a modal workflow on PizzaGroup. |
| Danger sign | Adding advanced reports before the operator can edit a pizza safely. |
| Definition of done | A trained operator handles common changes without restarting or rebuilding the order. |

## 5.4 Store owner / manager

| Lens | Answer |
|------|--------|
| Canonical | Trust: correct totals, price control, reporting, backup, recovery, staff accountability, simple setup. |
| Current truth | Settings/reports/PIN/backups exist; per-action audit, staff identity, installer, field validation missing. |
| Next move | After grouping/editing: void audit, backup-health panel, first-run setup, cash close. |
| Danger sign | Leaving destructive delete as normal operational behavior. |
| Definition of done | Owner can close the day, inspect voids/discounts, understand backups, restore with confidence. |

## 5.5 Developer / maintainer

| Lens | Answer |
|------|--------|
| Canonical | Clear seams, safe migrations, repeatable tests, no hidden business logic in UI. |
| Current truth | Money/checkout/receipt/repository/migrations/backup/PIN well-serviced; Form1 still large; two OrderLineRecord builders. |
| Next move | Extract grouping/edit rules into services before deep UI work; unify the two record builders. |
| Danger sign | Letting Form1 reconstruct pizza meaning from visual list rows. |
| Definition of done | A new dev implements a pizza-edit change in services + tests, not fragile UI logic. |

## 5.6 Core POS workflow

| Lens | Answer |
|------|--------|
| Canonical | select pizza -> customize -> add -> edit if needed -> pay -> receipt -> history -> report. |
| Current truth | Order/payment/receipt/history work; paused orders, lifecycle states, crash survival do not. |
| Next move | Fix edit-pizza first, then drafts/recovery, then lifecycle states only if UI/reporting use them. |
| Danger sign | Adding paid/preparing/ready states before they affect real workflows. |
| Definition of done | Main path and mistake-recovery paths tested manually and automatically. |

## 5.7 Pizza builder

| Lens | Answer |
|------|--------|
| Canonical | A pizza is a logical group with size, crust, quantity, modifiers, notes, price impact. |
| Current truth | Pizza is base line plus sibling topping lines; CartLine.Toppings exists but is not the source of truth. |
| Next move | Introduce explicit PizzaGroup / GroupId behind services. |
| Danger sign | Building full edit-pizza via sibling-line reconciliation in Form1. |
| Definition of done | Edit, duplicate, quantity, receipt, history, reports treat a pizza as one unit where needed. |

## 5.8 Architecture fork

| Lens | Answer |
|------|--------|
| Canonical | Explicit domain model over UI-side reconciliation. |
| Current truth | Implicit grouping already risks duplicate/quantity/reporting and future KDS/drafts. |
| Next move | Add nullable group identity + service-layer grouping ops, backward-compatible. |
| Danger sign | Persisting drafts or building features on the soon-to-be-replaced loose-line model. |
| Definition of done | Legacy orders still load, display stays compatible, grouping tests pass. |

## 5.9 Cart and checkout

| Lens | Answer |
|------|--------|
| Canonical | Stable identities, safe edits, canonical totals, eventually safe draft recovery. |
| Current truth | Stable CartLine IDs + service-backed state; draft/park/multiple-open do not exist. |
| Next move | Make grouped pizza edits safe before serializing carts as drafts. |
| Danger sign | Persisting a fragile cart format before deciding PizzaGroup. |
| Definition of done | Checkout cannot lose money truth and can recover/continue once drafts are added. |

## 5.10 Money, tax, discounts

| Lens | Answer |
|------|--------|
| Canonical | Money is a protected system: subtotal -> discount -> net -> GST -> total. |
| Current truth | MoneyTruthService is a major strength; FREESHIP is a concrete ungated 100% discount risk. |
| Next move | Keep all money changes centralized; add discount governance later. |
| Danger sign | Overrides/refunds/surcharges/stacking without tests across every money surface. |
| Definition of done | Every cent explainable from cart to receipt to persistence to reports. |

## 5.11 Receipts

| Lens | Answer |
|------|--------|
| Canonical | Customer-readable, owner-useful, reconstructable from saved data. |
| Current truth | Receipt text credible and tested; branding, thermal confidence, kitchen copy, reprint are gaps. |
| Next move | Add history reprint, configurable shop details/footer, kitchen copy, thermal-width mode (in that order). |
| Danger sign | Fancy templates before reliable reprint and thermal layout. |
| Definition of done | A receipt regenerates/prints from history and matches money truth. |

## 5.12 Order history

| Lens | Answer |
|------|--------|
| Canonical | Durable business memory, not a fragile list. |
| Current truth | Orders persist, searchable/exportable; delete is destructive; void lacks actor/reason. |
| Next move | Move toward void/archive/audit-first behavior. |
| Danger sign | Letting normal users erase evidence without audit. |
| Definition of done | Owner sees what happened, when, why, and eventually by whom. |

## 5.13 Reporting

| Lens | Answer |
|------|--------|
| Canonical | Help the owner close the day and make tomorrow better. |
| Current truth | Sales/EOD/payment-split/top-items exist; not yet a full owner dashboard; top-items uses a string heuristic. |
| Next move | Improve EOD close with cash reconciliation + void/discount summary before charts. |
| Danger sign | Building dashboards while core operator flows are incomplete. |
| Definition of done | Owner reconciles sales/tax/cash/voids/discounts/top-items after a day. |

## 5.14 Staff, security, trust

| Lens | Answer |
|------|--------|
| Canonical | Clear local-machine trust model with PIN gates and honest limits. |
| Current truth | PBKDF2 PIN + lockout exist; staff identity, roles, audit, encryption do not. |
| Next move | Add audit and roles only where they solve real owner-trust problems. |
| Danger sign | Pretending local SQLite + PIN equals hardened multi-user security. |
| Definition of done | Sensitive actions gated and audited within the chosen local trust boundary. |

## 5.15 Backup, restore, disaster

| Lens | Answer |
|------|--------|
| Canonical | Backups visible, understandable, tested, restorable by a non-developer. |
| Current truth | Auto/manual backup + restore-with-safety-copy exist; health dashboard and owner UX missing. |
| Next move | Add backup-health panel after core grouping/edit work. |
| Danger sign | Having backups but hiding their status from the owner. |
| Definition of done | Owner sees last backup, location, count, warnings, restore instructions. |

## 5.16 UX and operator speed

| Lens | Answer |
|------|--------|
| Canonical | Every action is fast, reversible, or clearly confirmed. |
| Current truth | Classic WinForms works but is not premium touch-first; context actions help speed; no undo. |
| Next move | Optimize edit-pizza and keyboard alternatives before cosmetic redesign. |
| Danger sign | Polishing colors while common mistakes remain slow to fix. |
| Definition of done | A trained operator completes common orders quickly and fixes mistakes safely. |

## 5.17 Accessibility

| Lens | Answer |
|------|--------|
| Canonical | A product-quality requirement, not optional polish. |
| Current truth | Some AccessibleNames/mnemonics; screen-reader/high-contrast/keyboard-only verification incomplete; cart actions are context-menu-only. |
| Next move | Run keyboard-only, screen-reader, high-DPI, high-contrast manual passes; add keyboard paths to cart actions. |
| Danger sign | Relying only on mouse context menus for essential actions. |
| Definition of done | Every critical flow has a keyboard path and clear focus order. |

## 5.18 Data model

| Lens | Answer |
|------|--------|
| Canonical | Evolve only for real workflows; stay backward-compatible. |
| Current truth | Orders/lines/settings/schema-history/payment-refs/notes exist; no pizza-group/audit/draft/staff tables. |
| Next move | Add grouping carefully; add audit/drafts only when their workflows are ready. |
| Danger sign | Adding tables because they sound production-like. |
| Definition of done | Migrations idempotent, legacy rows load safely, upgrade paths tested. |

## 5.19 Engineering architecture

| Lens | Answer |
|------|--------|
| Canonical | Services own meaning; forms orchestrate UI. |
| Current truth | Many good service seams; Form1 still knows too much; ReceiptWriter is UI-free (good). |
| Next move | Extract grouping/edit services around product seams, not abstract layers. |
| Danger sign | Large rewrites or UI-first business rules. |
| Definition of done | Critical behavior is unit-testable without brittle WinForms tests. |

## 5.20 Testing and QA

| Lens | Answer |
|------|--------|
| Canonical | Automated tests protect logic; manual QA protects real usability. |
| Current truth | Automated quality strong; manual operator/hardware/visual proof incomplete. |
| Next move | Add manual QA scripts and a simulated operator day as release gates. |
| Danger sign | Claiming readiness based only on 592 tests. |
| Definition of done | Each release has automated evidence, manual evidence, and known-gap notes. |

## 5.21 Release and distribution

| Lens | Answer |
|------|--------|
| Canonical | A non-developer should eventually install, configure, run, backup, restore. |
| Current truth | Portable ZIP + release pipeline strong; installer and owner-friendly first-run are gaps. |
| Next move | Add first-run setup before auto-update; installer after core flows stabilize. |
| Danger sign | Auto-update before rollback/install basics are understood. |
| Definition of done | Package, checksum, notes, setup guide, smoke test, rollback path exist. |

## 5.22 Real shop readiness

| Lens | Answer |
|------|--------|
| Canonical | Human proof is the gate between prototype and credible early MVP. |
| Current truth | No real operator field day has been done. |
| Next move | Run a simulated full business day, then a real observed session if possible. |
| Danger sign | Saying "shop-ready" without human evidence. |
| Definition of done | One operator completes the core day; every issue logged and prioritized. |

## 5.23 Competition

| Lens | Answer |
|------|--------|
| Canonical | Beat commercial POS in the narrow local-first lane, not by copying them. |
| Current truth | Beats paper/Excel on structure and SaaS on no-subscription/offline; loses on integrations/support. |
| Next move | Position honestly: local-first, zero-budget, pizza-specific, single-terminal. |
| Danger sign | Comparing against enterprise POS breadth. |
| Definition of done | The story is compelling because scope is clear and evidence-backed. |

## 5.24 Roadmap and moonshots

| Lens | Answer |
|------|--------|
| Canonical | Moonshots guide direction but are dangerous as immediate work. |
| Current truth | Roadmap converges on grouping, edit, audit, backup health, first-run, real operator proof. |
| Next move | Keep moonshots as parking-lot items until MVP gates are met. |
| Danger sign | Letting AI-generated "world-class" ideas become uncontrolled backlog. |
| Definition of done | Every next item has a user, evidence need, and definition of done. |

## 5.25 Brutal readiness

| Lens | Answer |
|------|--------|
| Canonical | The product gets stronger by stating limitations clearly. |
| Current truth | Not production POS; weakest areas are field validation, audit, payment scope, install, recovery. |
| Next move | Publish a readiness level with every release. |
| Danger sign | Hiding gaps behind test counts. |
| Definition of done | A skeptic can see exactly what is proven, partial, missing, and planned. |

# 6. The Critical Architecture Fork: Explicit PizzaGroup

## 6.1 The current problem

A pizza is not a single domain object. The cart represents it as a base pizza line plus
separate sibling topping lines. This is fine for display, receipts, and simple
persistence, but fragile for serious edit-pizza, group duplication, quantity changes,
reporting, KDS, and draft recovery. The symptom is concrete: reporting already identifies
toppings through a string/layout heuristic (`NOT LIKE '  %'`) - using display shape as
domain meaning.

## 6.2 Final decision

Choose explicit PizzaGroup / GroupId over UI-side sibling reconciliation.

| Option | Benefits | Costs | Decision |
|--------|----------|-------|----------|
| A: explicit PizzaGroup | Clear domain model, easier edit, safer duplicate/quantity, better reporting, future KDS/drafts, pure tests, less Form1 logic. | Careful migration/mapping; one new abstraction. | Recommended. |
| B: UI-side reconciliation | Faster first patch; fewer immediate model changes. | Fragile, hard to test, spreads rules into Form1, future rework. | Reject for serious Phase 3B-2. |

## 6.3 Target conceptual model

```
PizzaGroup
  Id: Guid
  Size: PizzaSize
  Crust: CrustType
  Quantity: int
  BasePizzaLine: CartLine or PizzaBase
  Modifiers: IReadOnlyList<PizzaModifier>
  Notes: line-level and/or group-level
  BasePrice: decimal
  ModifierTotal: decimal
  GroupSubtotal: decimal
  PriceDifference(previous, edited): decimal

PizzaModifier
  Id: Guid
  Name: string
  Kind: Topping | RemovedTopping | ExtraTopping | PremiumTopping | HalfTopping | Future
  Price: decimal
  Quantity: int
  Side: Whole | Left | Right | Future
  Notes: string optional
```

## 6.4 Minimal first implementation shape

Do not implement every future modifier type now. The first safe implementation uses
GroupId while preserving current line persistence and display. Create the seam, do not
rebuild the product.

1. Add optional GroupId to CartLine or an equivalent grouping layer in CartStateService.
2. Create a PizzaGroup projection/builder service that converts current base+topping
   lines into grouped views.
3. Add operations for duplicate group, remove group, edit group, and group price
   difference.
4. Keep current ListView display compatible (base line plus indented topping rows).
5. Only add an OrderLines.GroupId migration when persistence/history/reporting need it;
   if added, make it nullable and idempotent.
6. Keep legacy orders readable forever: null GroupId means standalone/legacy behavior.

## 6.5 Migration strategy if GroupId is persisted

```
Migration 0006_AddOrderLineGroupId
- Add nullable GroupId TEXT/GUID column to OrderLines if not exists.
- Do not backfill legacy grouping unless a safe deterministic rule exists.
- Baseline schema must include GroupId after the migration is introduced.
- Tests required:
  1. Fresh database contains GroupId.
  2. Pre-0006 database upgrades idempotently.
  3. Legacy rows with null GroupId still load.
  4. Saving grouped orders writes stable GroupId to base and modifier lines.
  5. Reports do not depend on indentation/leading spaces after GroupId exists.
```

## 6.6 Service-first rule

Form1 may read controls, open dialogs, and refresh the list. It must not own pizza
meaning. Any code deciding "these topping lines belong to this pizza" belongs in a service
or domain mapper with tests.

# 7. Phase 3B-2 Implementation Plan

The highest-value next product move. Do it slowly, test-first, service-first. The goal is
not only an edit dialog - it is a stable pizza domain model that makes future features
safer.

## 7.1 Objective

Let the operator edit a previously added pizza as one logical object (size, crust,
toppings, quantity, notes) with safe Save/Cancel and live price difference, while
preserving receipt/history/money consistency.

## 7.2 Read-only design pass

Before coding, produce a short design note; no production changes.

- Read CartLine, CartStateService, ICartStateService, CartEditSession, CartService, Form1
  cart rendering, LineNotesDialog, ReceiptWriter, OrderSubmissionService,
  CheckoutWorkflowService (both record builders), OrderRepository, reports, tests.
- Find every line-scoped assumption and every place toppings are inferred via strings or
  indentation.
- Confirm CartLine.Toppings is unused vs. partially used.
- Map the exact money flow for line totals and group totals.
- Propose the smallest grouping seam with file-by-file impact.

## 7.3 Implementation waves

| Wave | Name | Definition |
|------|------|------------|
| 0 | Read-only design pass | No code changes; plan, risks, touched files, test list. |
| 1 | Domain/service grouping | GroupId/projection/builder behind services; group-construction tests. |
| 2 | Group operations | Duplicate/remove/quantity/edit-session by group; preserve line behavior for non-pizza items. |
| 3 | Persistence/report compatibility | If needed, nullable OrderLines.GroupId migration; legacy rows readable. |
| 4 | Edit dialog UX | Modal like LineNotesDialog; safe Save/Cancel; live price difference. |
| 5 | Manual QA + release proof | Full suite, GUI script, receipt/history/report checks, release notes. |

## 7.4 Required tests

- Build grouped pizza with base + topping lines.
- Legacy loose lines still render/persist as before.
- Duplicate grouped pizza duplicates base/toppings/notes/quantity/prices coherently.
- Increasing group quantity does not detach toppings or break totals.
- Editing size/crust/toppings changes expected price and cancels without mutation.
- Receipt shows edited composition correctly.
- History reconstructs edited composition correctly.
- Reports count base pizzas/toppings by model facts (not indentation) once GroupId exists.
- Migration 0006 (if introduced) is idempotent and backward-safe.
- Form1 smoke proves dialog opening + row targeting without brittle mouse assumptions
  (use internal apply seam, as with notes' ApplyLineNotes).

## 7.5 Manual QA script

1. Start with a clean or known demo database.
2. Add one medium normal-crust pizza with two toppings and one note.
3. Open edit-pizza from the cart.
4. Change size/crust/toppings/quantity/note; verify live price difference.
5. Cancel; verify the cart is unchanged.
6. Open edit again; make the same changes; save.
7. Verify cart display, live total, confirmation, receipt, history detail, report totals.
8. Duplicate the edited pizza; verify base + toppings duplicate together.
9. Decrease/remove group; verify no orphan topping remains.
10. Run checkout with promo; verify money chain stays canonical.

## 7.6 Acceptance gate

Phase 3B-2 is not done when the dialog appears. It is done when grouped edit behavior is
testable, legacy-safe, receipt-safe, history-safe, report-safe, and manually verified.

# 8. 30/60/90-Day and Long-Range Roadmap

## 8.1 Sequencing rule

Grouping must come before draft/crash recovery. Persisting drafts of the current
loose-sibling-line cart would preserve a representation the product already knows is not
the right long-term model (this resolves the one real divergence between the two prior
answer banks - in favor of grouping-first).

## 8.2 30-day plan

Reprioritized 2026-06-06 (money-correctness before more UI). The PizzaGroup service seam
(Phase 3B-2a, v2.75.0) and the topping-quantity pricing fix (v2.76.0) are DONE. Remaining:

| Priority | Work | Outcome |
|----------|------|---------|
| DONE | PizzaGroup service seam (3B-2a, v2.75.0) | In-memory GroupId + group-aware cart duplicate/quantity/remove. Shipped. |
| DONE | Topping-quantity pricing fix (v2.76.0) | Toppings scale with pizza quantity; money correct end to end. Shipped. |
| DONE | Stability pass (v2.77.0, 2026-11-30) | Audit fixes: cart-only checkout money, visible save failure, collision-safe IDs, DeliveryMinutes, report GST, CSV safety, restore/startup/PIN/receipt robustness. Validated locally. |
| 1 | Manual QA baseline | Run + document current core workflow, especially topped-pizza quantity scaling. |
| DONE | Phase 3B-2b edit-pizza modal MVP (v2.78.0) | `EditPizzaDialog` + `PizzaGroupBuilder` + `CartStateService.ReplaceGroup`: size/crust/toppings/quantity, live Was/Now/Difference, safe Save/Cancel. Shipped. |
| DONE | Cart is the source of truth (v2.79.0) | No phantom default pizza after "Add Pizza to Cart"; Confirm appends instead of rebuilding, so Review edits survive; repeat drinks/sides merge. |
| 3 | Simulated operator session | One mock "busy counter" run; capture defects automated tests cannot. |
| 4 | Regression + release note | Document evidence, gaps, next known risks. |

## 8.3 60-day plan

| Priority | Work | Outcome |
|----------|------|---------|
| 1 | Draft/crash recovery (after grouping) | Serialize a stable grouped cart; restore on restart. |
| DONE | Void audit (v2.80.0) | Reason + timestamp on void/remove; no hard delete in the UI. Staff identity still future. |
| DONE | Receipt reprint (v2.80.0) | Reprint from history with shop name/address/phone/GST number. |
| DONE | Backup-health panel (v2.80.0) | Last backup, count, folder tooltip, stale warning in Settings and the main status bar. |
| DONE | EOD/cash close (v2.81.0) | Float + cash sales vs counted, over/short, saved cash-ups; void/discount summary on End of Day and the Z-report. |
| 6 | First-run setup | Owner-friendly setup: pricing, shop details, backup folder, PIN. |

## 8.4 90-day plan

| Priority | Work | Outcome |
|----------|------|---------|
| 1 | Installer / owner-friendly package | Reduce friction beyond portable ZIP. |
| 2 | Touch/speed pass | Measure click count + operator time for common orders. |
| 3 | Accessibility audit | Keyboard-only, screen-reader, high-DPI, high-contrast passes. |
| 4 | Simulated full business day | Run one operator through a full day; capture defects. |
| 5 | Portfolio case study | Problem, architecture, tradeoffs, evidence, limitations. |

## 8.5 Six-month direction

- Stabilize early-MVP workflow through operator evidence.
- Replace destructive delete with owner-only archive/delete + audit-first voiding.
- Strengthen receipt/thermal confidence if hardware use is expected.
- Add staff identity only if void/discount/manager workflow requires it.
- Improve reporting: hourly sales, promo impact, tax summary, top pizza/topping analysis.

## 8.6 Twelve-month direction

- Consider a real small-shop pilot after a simulated day + support readiness.
- Consider limited hardware integrations only after receipt/printer/cash-drawer needs are
  clear.
- Consider online ordering, KDS, inventory, or payments only after the single-terminal POS
  is genuinely strong and the support burden is understood.

# 9. Product Requirements Specification

## 9.1 Functional requirements

| ID | Requirement | Description | Status / timing |
|----|-------------|-------------|-----------------|
| FR-001 | Pizza order creation | Size, crust, toppings, quantity, notes. | Existing + 3B-2 improvement |
| FR-002 | Grouped pizza editing | Edit full pizza as one object after adding. | Next critical requirement |
| FR-003 | Safe cancel | Canceling edit leaves cart unchanged. | Required for trust |
| FR-004 | Live price difference | Edit dialog shows price impact before save. | Use CartEditSession.PriceDifference |
| FR-005 | Group duplicate | Duplicate base/toppings/quantity/notes together. | After grouping |
| FR-006 | Group quantity | Quantity applies coherently to pizza + modifiers. | After grouping |
| FR-007 | Cart line operations | Non-pizza lines keep increase/decrease/duplicate/note/remove. | Regression protected |
| FR-008 | Checkout validation | Validate customer/payment; block invalid submission. | Existing, keep tested |
| FR-009 | Canonical money | All totals through one money truth service. | Never duplicate |
| FR-010 | Promo handling | Apply consistently; explain invalid states. | Governance later |
| FR-011 | Receipt generation | Items, notes, discount, net, GST, total, reference/change. | Existing |
| FR-012 | Receipt reprint | History regenerates/reprints receipt. | Next owner feature |
| FR-013 | Order history | Details, notes, payment, status, exports. | Existing + audit |
| FR-014 | Void audit | Record reason + timestamp; later actor identity. | High owner-trust item |
| FR-015 | Non-destructive archive | Prefer void/archive over delete. | Roadmap |
| FR-016 | Reports | EOD, sales, payment split, top items, tax/discount visibility. | Existing + cash close |
| FR-017 | Cash reconciliation | Enter counted cash; compare to expected. | 60-day |
| FR-018 | Settings-backed pricing | Update prices without code. | Existing |
| FR-019 | Backup health | Show backup date/path/count/warnings. | 60-day |
| FR-020 | Draft recovery | Restore in-flight grouped cart after close/crash. | After grouping |
| FR-021 | First-run setup | Configure shop, pricing, PIN, backup, receipt details. | 60-day |
| FR-022 | Staff PIN gate | Sensitive actions require recent auth. | Existing + role future |
| FR-023 | Staff identity | If roles added, actions record actor. | Future |
| FR-024 | Accessibility paths | Every critical action has a keyboard alternative. | Required before MVP claim |

## 9.2 Non-functional requirements

| ID | Requirement | Definition |
|----|-------------|------------|
| NFR-001 | Reliability | No submitted order lost because receipt/reporting/UI refresh fails. |
| NFR-002 | Recoverability | Backups, restore, eventually drafts understandable + tested. |
| NFR-003 | Performance | Common local workflows feel instant on ordinary Windows hardware. |
| NFR-004 | Maintainability | Business rules in services with tests, not Form1 event handlers. |
| NFR-005 | Compatibility | Legacy orders/databases remain readable after migrations. |
| NFR-006 | Security honesty | Local-machine trust language; no enterprise-security claims. |
| NFR-007 | Accessibility | Keyboard-only, screen-reader, high-DPI, high-contrast manually reviewed. |
| NFR-008 | Auditability | Money, voids, discounts, destructive actions explainable. |
| NFR-009 | Release repeatability | Build/test, coverage, smoke, artifact, checksum, notes every release. |
| NFR-010 | User clarity | Non-technical owner understands setup, backup, restore, EOD outputs. |

# 10. Data Model and Migration Strategy

## 10.1 Current model truth

Persists Orders + OrderLines, with Settings and SchemaHistory. Migrations: settings,
status/PIN, discount fields, payment reference, order-line notes (0001-0005). Saves
replace lines transactionally (no duplication). Legacy nulls load safely.

## 10.2 Data model evolution priority

1. In-memory/service-level PizzaGroup concept.
2. Optional persisted GroupId only when receipt/history/reporting/draft benefits require
   it.
3. Draft order table or draft file after grouping is stable.
4. VoidAudit table before serious owner-trust claims.
5. Staff identity table only after per-actor audit is needed.
6. Menu price history only after reporting needs historical price analysis.

## 10.3 Tables to avoid adding too early

- Inventory tables before owner workflow + stock rules are clear.
- Customer loyalty tables before basic lookup + privacy rules are clear.
- Payment transaction tables before actual payment integration exists.
- KDS/status tables before kitchen workflow is validated.
- Multi-register sync tables before single-terminal MVP is proven.

## 10.4 Idempotent migration checklist

1. Check whether target column/table/index exists before creating it.
2. Fresh baseline schema includes the latest structure.
3. Old-database upgrade is tested from a pre-migration fixture.
4. Running the migrator twice is safe.
5. Legacy nulls/missing fields load into safe defaults.
6. Rollback strategy documented if the migration is not reversible.

# 11. UX, Operator Speed, Accessibility, and Receipts

## 11.1 UX principles

1. Common actions must be fast.
2. Dangerous actions must be confirmed or gated.
3. Mistakes must be recoverable where possible.
4. The operator must always know what is in the order.
5. The owner must always know what happened to money and orders.
6. Keyboard alternatives are required for essential context-menu actions.

## 11.2 Operator speed metrics

| Metric | Definition | Target / use |
|--------|------------|--------------|
| Common pizza order time | First click/key to ready-for-payment. | Under 20s for trained operator after UI maturity. |
| Edit mistake time | Discovering wrong pizza to corrected cart. | Under 10s for simple topping/size change. |
| Click count | Clicks/keystrokes for top common orders. | Reduce after functionality is safe. |
| Training time | New user time to complete first order. | Use real observation. |

## 11.3 Accessibility audit plan

- Keyboard-only: complete order, edit pizza, checkout, receipt, history, backup, settings
  without a mouse.
- Screen-reader smoke: labels, dialogs, list rows, buttons, error messages understandable.
- High-DPI: no clipped controls, hidden buttons, broken dialogs.
- High-contrast: status + required fields are not color-only.
- Focus order: modal dialogs start in the right control; tab order is logical.

## 11.4 Receipt roadmap

1. Protect current canonical money + note formatting.
2. Add history reprint/regenerate flow.
3. Add configurable shop name, address, phone, GST number, footer text.
4. Add kitchen-copy receipt format.
5. Validate 58mm/80mm thermal layout if actual printer use is expected.

# 12. Money, Tax, Discounts, Checkout, and Payment Scope

## 12.1 Permanent money rule

Exactly one source of money truth. All totals flow through the same service and order:
subtotal -> discount -> net -> GST -> total. If a future feature cannot be tested across
cart, checkout, receipt, persistence, history, and reports, it should not ship.

## 12.2 Known sharp edge: FREESHIP

FREESHIP is a 100% discount (`AppConfig.PromoCodes["FREESHIP"] = 1.00`). Useful evidence
that the money engine handles zero totals; dangerous as an ungated operational promo.
Before real owner use, discount governance must decide whether 100% discounts require
manager approval, expiry, usage limit, or removal from normal operation.

## 12.3 Payment scope

The product captures payment method + references only. It does NOT process real card/EFTPOS
transactions. This is acceptable if stated clearly. Do not imply PCI/payment processing.
Real payment integration is a major future product, legal, operational, and support
decision - not a simple coding task.

## 12.4 Future money features and required gates

| Feature | Required before shipping |
|---------|--------------------------|
| Refunds | Reverse GST + revenue correctly; preserve audit; never delete sale evidence. |
| Delivery fee | Decide tax treatment; line vs service charge; test across all money surfaces. |
| Surcharges | Define taxability; show clearly on receipt; no hidden fees. |
| Manager discounts | Require PIN/role, reason, audit, reporting. |
| Promo expiry/usage cap | Add data model, validation, reporting, tests. |
| Price overrides | Manager-gated only; audit reason; never silently mutate historical menu price. |

# 13. Owner Trust: Audit, Staff, Voids, Backup, Restore, and Recovery

## 13.1 Owner-trust hierarchy

1. Money truth: already strong.
2. History truth: strong for saved orders, weaker for destructive actions.
3. Backup truth: implemented, needs health visibility.
4. Staff trust: PIN exists, identity/audit does not.
5. Recovery truth: submitted orders durable, in-flight carts not yet durable.

## 13.2 Void and delete policy

Normal operations prefer void/archive over delete. True deletion should be rare,
owner-only, probably outside ordinary daily workflow. A void preserves the original order
and records reason, timestamp, and eventually actor identity.

## 13.3 Draft/crash recovery after grouping

Highly valuable, but after the pizza-group model. The stored draft must represent the
stable grouped cart, not the old loose-sibling-line representation - otherwise the product
creates avoidable migration and rework risk.

## 13.4 Backup-health panel definition

| Element | Definition |
|---------|------------|
| Last successful backup | Date/time visible in settings or status area. |
| Backup folder | Path visible and copyable. |
| Backup count | Number available + retention rule. |
| Warning state | Warn if no backup, last backup stale, or backup failed. |
| Restore help | Clear note that restore creates a safety copy first. |

# 14. Testing, QA, Real-Operator Day, and Release Gates

## 14.1 Test pyramid

- Unit: money, promo, cart state, grouping, validation, formatting, receipt text,
  reports, migrations.
- Service/integration: checkout workflow, repository save/load, backup/restore,
  history/report reconciliation.
- WinForms smoke: dialog creation, row targeting, key event paths, non-brittle UI.
- Manual GUI QA: layout, operator flow, keyboard navigation, receipt options, settings,
  backup.
- Human operator test: simulated day, eventually a real shop pilot.

## 14.2 Manual full-regression checklist

- [ ] Fresh launch and first-run/default state works.
- [ ] Add simple pizza order.
- [ ] Add multi-pizza order with different toppings.
- [ ] Add drinks, water, sides, dips.
- [ ] Increase/decrease quantities.
- [ ] Duplicate line and grouped pizza.
- [ ] Add/edit notes with quick chips and free text.
- [ ] Edit full pizza after Phase 3B-2.
- [ ] Apply valid promo and invalid promo.
- [ ] Cash payment with change.
- [ ] Non-cash payment with masked reference.
- [ ] Receipt save/copy/print/skip.
- [ ] Order history search/filter/sort/view details.
- [ ] Void/archive flow with PIN/audit after implemented.
- [ ] Reports: sales, EOD, payment split, top items, CSV.
- [ ] Settings price change affects new orders only as intended.
- [ ] Backup manual and auto status.
- [ ] Restore with safety copy.
- [ ] Migration from old database fixture.
- [ ] Keyboard-only path for critical workflow.

## 14.3 Simulated full business day script

1. Prepare demo menu, initial settings, backup location, PIN, known test database.
2. Operator takes 10 simple, 5 complex pizza, 3 changed-mind, 2 promo, 2 canceled/voided
   orders.
3. Include one app-close or crash-recovery scenario after the draft feature exists.
4. Include one backup check and one restore rehearsal on a copy.
5. Close the day: EOD report, payment split, cash reconciliation, void/discount review,
   CSV export.
6. Record time, confusion, mistakes, missing features, defects, owner questions.
7. Convert findings into severity-ranked backlog: blocker, high, medium, low, later.

## 14.4 Release gate

| Gate | Requirement |
|------|-------------|
| Build | Clean build passes before tests. |
| Tests | Full suite passes; coverage gate passes; no ignored critical tests. |
| Migration | Fresh and upgrade database scenarios pass. |
| Manual QA | Current release checklist signed off or gaps documented. |
| Artifact | Portable package or installer smoke-tested. |
| Checksum | SHA256 produced and verified. |
| Docs | README, changelog, handoff, and this strategy doc updated where relevant. |
| Known gaps | Release notes state limitations honestly. |

# 15. Risk Register and No-Regret Mitigations

| ID | Risk | Impact | Likelihood | Mitigation |
|----|------|--------|------------|------------|
| R-001 | Implicit pizza grouping causes edit/duplicate/report bugs. | High | High | Introduce explicit PizzaGroup service seam before edit UI. |
| R-002 | Draft recovery serializes wrong cart model. | High | Medium | Build drafts only after grouping. |
| R-003 | Ungated 100% promo (FREESHIP) undermines owner trust. | Medium | Low (mitigated v2.81.0) | Done: promos >= 50% re-ask the staff PIN; discounts listed per code on the Z-report. |
| R-004 | Delete destroys audit evidence. | High | Low (mitigated v2.80.0) | Done: "Remove Order" keeps the row with reason/time; no UI path erases orders. |
| R-005 | Form1 grows and business logic leaks back in. | Medium | High | Service-first rule + code-review checklist. |
| R-006 | Tests pass but UI is confusing under pressure. | High | Medium | Manual operator QA + simulated day. |
| R-007 | Owner cannot install/setup without a developer. | Medium | High | First-run guide + installer after core flows. |
| R-008 | Backups exist but owner does not trust them. | Medium | Medium | Backup-health panel + restore rehearsal. |
| R-009 | Security is overclaimed. | High | Low | State local-machine trust model everywhere. |
| R-010 | Feature creep destroys focus. | High | Medium | Use non-goals + roadmap gates. |
| R-011 | Two OrderLineRecord builders drift apart. | Medium | Low (mitigated v2.77.0) | Done: both delegate to `OrderRecordMapper`. Keep it the only mapping. |

# 16. Agent Handoff Prompts

## 16.1 Universal context prompt

```
You are working on Pizza Express NZ, a C# WinForms local-first pizza POS.
Baseline: v2.74.0, commit 2d41289, 592/592 tests, 96.7% package coverage.
Truth: serious prototype / strong portfolio project moving toward early MVP credibility; not production POS.
Core rule: Make the pizza domain honest, keep the app local-first, prove every critical flow, and never call it production-ready until real operator evidence exists.
Do not chase cloud, payments, inventory, KDS, multi-register, or generic restaurant features before the single-terminal pizza workflow is excellent.
Current architecture issue: a pizza is a base pizza line plus sibling topping lines. Phase 3B-2 must introduce explicit PizzaGroup / GroupId behind services before serious edit-pizza UI.
Build/test note: scripts/Run-Tests.ps1 runs vstest on the prebuilt DLL (it does not build). Use dotnet build first, then Run-Tests.ps1. pwsh is not installed; use Windows PowerShell.
```

## 16.2 Phase 3B-2 read-only design prompt

```
Perform a read-only design pass for Phase 3B-2. Do not edit production code yet.
Inspect CartLine, CartStateService, ICartStateService, CartEditSession, CartService, Form1 cart rendering, LineNotesDialog, ReceiptWriter, OrderSubmissionService, CheckoutWorkflowService (BOTH OrderLineRecord builders), OrderRepository, reports, migrations, and related tests.
Find every line-scoped assumption and every place topping rows are inferred via strings/indentation (e.g. GetTopItems NOT LIKE '  %').
Propose the smallest safe PizzaGroup / GroupId design that keeps legacy orders readable, preserves current receipt/history behavior, and keeps business rules out of Form1.
Return: touched files, model options, migration need yes/no, tests to add, risks, recommended implementation waves.
```

## 16.3 Implementation prompt

```
Implement Phase 3B-2 in small verified waves.
Rules:
- Service/domain layer first, UI second.
- No draft/crash recovery yet.
- No cloud/payments/inventory/KDS/multi-register work.
- No Form1 sibling-reconciliation business logic.
- Keep legacy orders readable.
- Keep money truth unchanged.
- Add tests before UI exposure where possible.
- Run build, full tests, coverage, and manual QA notes before claiming done.
```

## 16.4 Review prompt

```
Review the current changes against the lifetime strategy doc. Check:
1. Did the change move business meaning out of Form1?
2. Did it preserve MoneyTruthService as the single money source?
3. Did it keep legacy orders/databases readable?
4. Did it avoid scope creep into cloud/payments/inventory/KDS/multi-register?
5. Did it include automated tests and a manual QA note?
6. Did it state remaining gaps honestly?
Return blockers, risks, missing tests, and recommended next patch.
```

# 17. Lifetime Checklists and Decision Templates

## 17.1 New feature decision template

| Question | Answer to fill in |
|----------|-------------------|
| User | Operator, owner, maintainer, reviewer, or future customer? |
| Problem | What real pain does this solve? |
| Evidence | Observed, inferred, or imagined? |
| Scope | Smallest version that proves value. |
| Architecture seam | Which service/model owns it? |
| Money impact | Does it affect subtotal/discount/net/GST/total? |
| Data impact | Migration needed? Can legacy data still load? |
| QA impact | Which automated + manual tests prove it? |
| Rollback | Can it be disabled/reverted safely? |
| Non-goal check | Does it violate local-first/single-terminal/no-bloat strategy? |

## 17.2 Architecture decision record template

```
ADR-NNN: <Decision title>
Status: Proposed | Accepted | Rejected | Superseded
Date: YYYY-MM-DD
Context: <What problem forced this decision?>
Options:
  A. <Option A>
  B. <Option B>
Decision: <Chosen option>
Reasons:
  - <Reason 1>
  - <Reason 2>
Consequences:
  Positive: <Positive consequence>
  Negative / tradeoff: <Tradeoff>
Evidence required: <Tests / QA / field proof>
Review trigger: <When this decision should be revisited>
```

## 17.3 MVP readiness checklist

- [ ] PizzaGroup-based edit-pizza works and is manually verified.
- [ ] Draft/crash recovery works for grouped carts.
- [ ] Void/archive audit exists with reason and timestamp.
- [ ] Owner can complete first-run setup without developer help.
- [ ] Owner can inspect backup status and understand restore.
- [ ] EOD close report supports payment split, GST, voids, discounts, cash reconciliation.
- [ ] Receipt reprint from history exists.
- [ ] Keyboard-only critical path is possible.
- [ ] Simulated full business day completed and defects triaged.
- [ ] Readiness label is honest: early MVP credible, not production POS.

## 17.4 Production readiness checklist

- [ ] Real shop/operator field use completed with documented results.
- [ ] Support and maintenance process exists.
- [ ] Installer/update/rollback process exists.
- [ ] Hardware/printer confidence exists or hardware scope is explicitly excluded.
- [ ] Security/trust model documented and not overclaimed.
- [ ] Staff identity/audit strong enough for expected use.
- [ ] Payment integration is real and compliant or explicitly out of scope.
- [ ] Data recovery rehearsed from backups and migrated databases.
- [ ] Known limitations published and accepted.

# 18. Final Master Plan and Permanent Operating Rules

## 18.1 The final master plan

1. Freeze the product identity: local-first, single-terminal, pizza-specific,
   zero-subscription POS prototype moving toward early MVP.
2. Protect current strengths: money truth, tests, migrations, receipts, reporting,
   backups, PIN, release pipeline, honest docs.
3. Fix the core domain: introduce explicit PizzaGroup / GroupId behind services.
4. Build the next critical operator recovery flow: edit full pizza via a modal dialog with
   live price difference and safe Save/Cancel.
5. Only after grouping, add draft/crash recovery for grouped carts.
6. Increase owner trust: void audit, manager-gated destructive actions, backup-health
   panel, receipt reprint, EOD cash close.
7. Increase usability: first-run setup, keyboard alternatives, operator-speed pass,
   accessibility audit.
8. Prove human readiness: simulated full business day, then a real observed operator
   session if possible.
9. Only then discuss broader features such as KDS, inventory, payments, online ordering,
   or multi-register support.

## 18.2 Permanent operating rules

- If a feature weakens local-first simplicity, reject or defer it.
- If a feature changes money, test it everywhere money appears.
- If a feature changes data, make migration idempotent and legacy-safe.
- If a feature changes pizza meaning, keep it out of Form1 and inside services/domain code.
- If a workflow is dangerous, make it confirmed, gated, auditable, or reversible.
- If a claim is not proven, label it PARTIAL, NO, FUTURE, or UNVERIFIED.
- If a human has not used it under realistic conditions, do not call it shop-ready.
- If an AI agent suggests broad features, bring it back to the roadmap gates.

## 18.3 Final north-star statement

The world-class version of Pizza Express NZ is not the POS with the most features. It is
the POS that knows exactly what it is: a reliable, honest, local-first pizza ordering
system that gets the order right, gets the money right, preserves the evidence, recovers
from mistakes, respects the owner, and proves its readiness one workflow at a time.

# Appendix A. Canonical Source Summary

Synthesized from the product brief, two answer banks (Codex and Claude Code), the ChatGPT
master plan, and the final reconciliation - all reconciled against the live code at
v2.74.0. The sources agree on the baseline, the honest tier, the pizza-group architecture
fork, the local-first strategy, and the need for real operator evidence before
production-readiness claims.

## A.1 Agreed source consensus

- The app is a serious prototype / strong portfolio project, not production POS.
- Strongest proof areas: money truth, migrations, SQLite persistence, receipts,
  reporting, backup, PIN hardening, tests, CI, release packaging.
- Biggest gaps: edit-pizza, pizza grouping, draft/crash recovery, void/delete audit,
  first-run/install polish, real operator validation.
- Central design problem: a pizza is currently a base line plus sibling topping lines.
- Central architecture decision: explicit PizzaGroup / GroupId before serious edit-pizza
  UI.
- Final sequencing: grouping first, edit-pizza second, drafts third.

## A.2 Glossary

| Term | Meaning |
|------|---------|
| PizzaGroup | A logical pizza object: base pizza properties + related modifiers/toppings. |
| GroupId | Stable nullable identifier linking base + modifier lines of one pizza group. |
| Form1 | Main WinForms UI class; should orchestrate UI, not own business meaning. |
| MoneyTruthService | Canonical service for subtotal, discount, net, GST, total. |
| Early MVP credible | Serious, testable, human-validated local product; still not production-grade commercial software. |
| Production-ready | Field-validated, supportable, recoverable, installable, secure within scope, honest about payment/hardware limits. |

## A.3 Document provenance and the five overlapping files

This canonical file reconciles and supersedes:
- `docs/CHATGPT_PRODUCT_BRIEF.md` - the verified product brief.
- `docs/CHATGPT_PRODUCT_ANSWERS.md` - Codex answer bank #1.
- `docs/CHATGPT_WORLD_CLASS_QUESTION_BANK_ANSWERS.md` - Codex answer bank #2.
- `docs/PRODUCT_QUESTION_BANK_ANSWERS.md` - Claude Code (code-verified) answer bank.
- The ChatGPT lifetime master plan (provided as a DOCX/MD).

Keep them for history if desired, but treat THIS file as the single current source of
truth. Update it after every release, migration, and field test.
