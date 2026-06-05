# Pizza Express NZ - Full Product Answers And Strategy Document

Last updated: 2026-06-05

Companion to: `docs/CHATGPT_PRODUCT_BRIEF.md`

Purpose: This document answers, in one place, the major strategic, technical,
product, UX, architecture, QA, release-readiness, and portfolio questions raised
by the Pizza Express NZ product brief. It is written so you can paste sections
into ChatGPT, use it to guide future agents, prepare for an interview, or decide
the next implementation phase.

Evidence note: This document is based on the current repo state and verified
release facts recorded for v2.74.0:

- `master == origin/master == 2d41289`
- Latest release: `v2.74.0`
- Build/Test run: `26994173879`, green
- Release run: `26994177571`, green
- Tests: `592/592`
- Coverage: `96.7%` line-rate on the `WindowsFormsApplication3` package
- Release artifact: `PizzaExpress-2.74.0-portable.zip` + `.sha256`

I did not re-run the full test suite while writing this document. The quality
claims here refer to the already-verified v2.74.0 release evidence.

---

## 1. What Is This Product, Honestly?

Pizza Express NZ is a local-first Windows desktop POS and ordering system for a
pizza shop. It is built in C# WinForms on .NET Framework 4.8, stores data in
SQLite through Dapper, ships as a portable ZIP, and has a serious automated test
suite plus GitHub Actions release workflows.

The most honest label is:

```text
Serious prototype / strong portfolio project moving toward early MVP credibility.
```

It is not a toy anymore. It has too much real engineering around persistence,
migrations, money correctness, release packaging, testing, backups, receipts,
reports, staff PIN handling, and documentation to be dismissed as a simple class
assignment.

It is also not production-grade small-business POS software yet. Production POS
software normally needs live payment integration, real staff roles, audit trails,
multi-register behavior, inventory, hardware integration, installer/update
experience, field-tested UX, support procedures, and operational recovery
workflows. Pizza Express NZ has a credible local foundation, but it does not yet
have those production operating capabilities.

The right way to talk about it is:

```text
Pizza Express NZ is a mature, zero-budget, local-first POS prototype that shows
production-minded engineering discipline without pretending to be a full
commercial POS platform.
```

---

## 2. What Should This Product Become Next?

The product should become a stronger local-first MVP candidate before trying to
become a broader restaurant platform. The next goal should not be "add every POS
feature." It should be "make the existing single-workstation pizza-shop workflow
feel trustworthy, fast, complete, and maintainable."

Best next direction:

```text
Become a credible single-terminal pizza shop POS MVP.
```

That means prioritizing:

- Faster and clearer operator workflow
- Better cart editing
- Safer local data handling
- Better installation/first-run experience
- Stronger auditability for destructive actions
- More realistic end-of-day operation
- Cleaner internal domain model

It should not become cloud-first yet. A cloud rewrite would create risk, cost,
and architectural churn before the local desktop workflow is fully proven.

It should not chase payments immediately unless the product is ready to make a
clear distinction between payment reference capture, sandbox proof, and live
money processing.

It should not add inventory before the order/cart model is clean enough to
support real modifiers, edit flows, and grouped pizza lines.

The next product version should feel like:

```text
A local POS an owner could trial on a spare Windows machine for demo/training
orders and believe the engineering behind it is serious.
```

---

## 3. What Would Make This Closer To A Real MVP?

The smallest set of changes that would most improve early MVP credibility:

1. Finish the edit-pizza workflow.
2. Improve first-run/install experience beyond a raw portable ZIP.
3. Add audit-grade handling for void/delete/restore actions.
4. Strengthen operator-facing manual QA and release checklists.
5. Improve UX polish around cart, receipt, and history workflows.

### 1. Finish Edit Pizza

Why it matters:

Operators need to correct orders quickly. If a customer changes from Medium to
Large or adds/removes toppings, the operator should not need to remove and
rebuild the pizza manually.

What blocks it:

The cart currently stores a pizza as a base line plus sibling topping lines.
Editing "a pizza" therefore requires editing a logical group, not just one line.

MVP impact:

High. This is one of the most obvious workflow gaps for a pizza POS.

### 2. Better Install / First-Run Experience

Why it matters:

Portable ZIP is functional, but non-technical users benefit from clearer
first-run guidance, a shortcut, known data path, runtime checks, and simple
recovery instructions.

MVP impact:

High trust gain, moderate engineering effort.

### 3. Audit-Grade Operations

Why it matters:

Voids, deletes, restores, and settings changes are sensitive actions. The app
has PIN gates, but a stronger MVP should record who did what, when, and why.

MVP impact:

High trust gain for owner/operator scenarios.

### 4. Manual QA Pack

Why it matters:

Some WinForms visual flows cannot be fully trusted through headless tests. A
serious MVP needs a repeatable manual QA script for each release.

MVP impact:

Medium to high. It increases reviewer trust and catches real UX issues.

### 5. Operator UX Polish

Why it matters:

The app is functional, but a real counter workflow needs speed and clarity under
pressure.

MVP impact:

Medium. It matters after correctness is strong.

---

## 4. What UX Should We Design Next?

The next UX to design is:

```text
Phase 3B-2: Edit pizza size/crust/toppings/qty with live price difference.
```

This is the right next UX because cart line notes are now complete end to end,
and quantity/duplicate actions already exist. The remaining operator pain is
editing a composed pizza after it has entered the cart.

### Why This Needs Design First

The current cart line model is line-based:

- Base pizza line
- Separate sibling topping lines
- Drinks/sides as their own lines

But a real operator thinks in grouped items:

- "This pizza"
- "Its size"
- "Its crust"
- "Its toppings"
- "Its quantity"
- "Its notes"

The edit UI must bridge that mismatch.

### Recommended UX Shape

Use a modal edit dialog for a selected pizza group.

The dialog should show:

- Current size
- Current crust
- Current quantity
- Current toppings
- Current notes, if they remain line-level
- Original price
- New price
- Difference, such as `+ $3.75` or `- $1.50`
- Save / Cancel

Why modal:

- Matches existing `LineNotesDialog` and `ReceiptOptionsDialog` pattern
- Keeps Form1 from growing a permanent complex panel
- Gives clean cancel semantics
- Easier to test with internal seams
- Better for a bounded correction workflow

Do not start with an inline panel unless the team first commits to a broader
touch-first redesign. Inline panels are slick but increase state complexity.

---

## 5. Should Phase 3B-2 Use A Pizza Group Model Or UI-Side Reconciliation?

Short answer:

```text
Prefer an explicit pizza group model.
```

This is the most important architecture decision for the next phase.

### Option A: Explicit Pizza Group Model

Concept:

Represent a pizza and its toppings as one logical editable unit, even if display
or persistence still expands it into multiple lines where needed.

Possible shape:

```text
CartPizzaGroup
  GroupId
  BaseLineId
  ToppingLineIds
  Size
  Crust
  Quantity
  Toppings
  Notes
  OriginalTotal
  DraftTotal
  PriceDifference
```

Pros:

- Matches the operator's mental model
- Makes edit-pizza behavior maintainable
- Centralizes grouping logic
- Avoids spreading sibling-line rules through Form1
- Creates a foundation for future sticky cart/draft recovery
- Makes live price difference easier to reason about

Cons:

- More design work up front
- Requires careful migration from current line-only thinking
- Must decide how groups render, save, duplicate, and remove

Best use:

- If edit-pizza is meant to become a durable product feature.

### Option B: UI-Side Sibling Reconciliation

Concept:

Keep the backend line-scoped. When editing a pizza, Form1 finds the selected base
line plus nearby topping siblings, builds a temporary edit view, then writes
changes back by adding/removing/updating lines.

Pros:

- Smaller initial backend change
- Faster patch if the feature must ship quickly
- Avoids introducing another domain model right away

Cons:

- High risk of Form1 complexity growth
- Grouping rules become implicit and fragile
- Harder to test without UI
- Future changes repeat the same grouping problem
- Can break when display order changes

Best use:

- If the goal is a short-lived prototype patch, not a maintainable MVP feature.

### Recommendation

Use an explicit group concept. It does not need to rewrite persistence or the
whole cart immediately. It can start as a service-level grouping abstraction:

```text
CartStateService lines -> PizzaGroupResolver -> editable pizza group DTO
```

Then Form1 can open an edit dialog using the DTO and apply changes through a
service method. This keeps grouping logic out of the UI.

### Practical Migration Path

1. Add tests around current pizza/topping line order.
2. Create a `CartPizzaGroup` or `EditablePizzaGroup` DTO.
3. Create a resolver that groups a base pizza with its topping siblings.
4. Add tests for grouping edge cases.
5. Add service method to apply edited group back to cart lines.
6. Add edit dialog.
7. Wire Form1.
8. Add end-to-end smoke tests.

This avoids a dangerous rewrite while moving the model toward the product truth.

---

## 6. What Should The Roadmap Be?

Recommended roadmap from v2.74.0:

### v2.75.0 - Phase 3B-2 Design Foundation

Goal:

- Introduce a pizza grouping abstraction and design edit-pizza UX.

Deliverables:

- Spec for pizza grouping
- Tests for grouping base line + topping siblings
- Decision on group DTO shape
- No major UI yet unless design is settled

Risk:

- Medium. This is an architecture seam.

### v2.76.0 - Edit Pizza Dialog

Goal:

- Let operator edit size/crust/toppings/quantity with live price difference.

Deliverables:

- Modal edit dialog
- Save/cancel behavior
- Live price difference
- CartState update
- Tests for pricing and group replacement

Risk:

- Medium to high. Must avoid money drift and Form1 bloat.

### v2.77.0 - Manual QA And Operator Polish

Goal:

- Make the app easier to trust visually and operationally.

Deliverables:

- Manual QA checklist
- Operator workflow doc
- Keyboard shortcut review
- Visual consistency pass on cart/order review/payment

Risk:

- Low to medium.

### v2.78.0 - Audit Trail For Sensitive Actions

Goal:

- Improve owner trust around void/delete/restore/settings actions.

Deliverables:

- `VoidAudit` or broader `ActionAudit` table
- Reason capture for void/delete
- Staff auth timestamp/identity if available
- History/audit viewer or export

Risk:

- Medium. Requires DB migration and UX choices.

### v2.79.0 - Install Experience

Goal:

- Make the product easier for a non-developer to run.

Deliverables:

- Installer or shortcut setup
- Improved first-run guide
- Runtime check
- Data location/help screen

Risk:

- Medium. Tooling can create CI complexity.

### v2.80.0+ - Draft Recovery / Sticky Cart

Goal:

- Reduce lost-order risk.

Deliverables:

- Draft order persistence
- Recovery prompt
- `OrderDrafts` table
- Tests for crash/restart recovery

Risk:

- Medium to high, but strong MVP value.

---

## 7. Next 5 Product Increments Ranked

Scoring:

- User value: 1 low, 5 high
- Engineering risk: 1 low, 5 high
- Testability: 1 hard to test, 5 easy to test

| Rank | Increment | User Value | Risk | Testability | Why |
|---|---|---:|---:|---:|---|
| 1 | Edit pizza group with live price difference | 5 | 4 | 3 | Core operator correction workflow |
| 2 | Sensitive action audit trail | 4 | 3 | 4 | Owner trust for void/delete/restore |
| 3 | Installer/first-run polish | 4 | 3 | 2 | Makes product feel real to non-dev users |
| 4 | Draft recovery/sticky cart | 4 | 4 | 3 | Prevents lost orders |
| 5 | Manual QA/operator workflow pack | 3 | 1 | 5 | Raises release trust and reviewer confidence |

Recommended order:

1. Edit pizza group
2. Audit trail
3. Install/first-run
4. Draft recovery
5. Manual QA pack can happen alongside any release

Why not payment gateway next:

- Payment gateway work is high trust/high risk.
- It can create security and compliance implications.
- The product should first make local order handling and edit flows excellent.

Why not inventory next:

- Inventory depends on item modeling.
- Pizza grouping and modifiers should be cleaned first.

---

## 8. How Does This Compare Against Serious POS Software?

### Against Student Projects

Pizza Express NZ is far above a typical student POS project.

Reasons:

- Real persistence
- Safe migrations
- CI
- Portable releases
- Coverage gate
- Hundreds of tests
- Receipt/reporting flows
- Staff PIN hardening
- Backup/restore
- Honest documentation

Typical student projects stop at CRUD screens and happy-path ordering. This repo
has real operational thinking.

### Against Strong Portfolio Projects

It is competitive with strong portfolio projects.

Strengths:

- Incremental architecture
- Evidence-based releases
- Test coverage
- Clear changelog
- Domain-specific workflows
- Good constraints

Weaknesses:

- WinForms UI is not visually modern
- Form1 is still large
- No live deployment demo because it is desktop
- No installer yet
- Some manual GUI validation remains

### Against Serious Open-Source POS Repos

It is not at the same level as mature open-source POS systems.

Reasons:

- No inventory
- No roles/permissions
- No hardware integrations
- No multi-register sync
- No plugin ecosystem
- No tax/accounting export maturity
- No live payment workflow

But it is much cleaner than many abandoned open-source POS repos because it has
CI, tests, docs, and recent release discipline.

### Against Early Indie/Startup MVPs

It is close to early MVP credibility for a local-only niche demo, but not for a
real shop rollout.

It could be demoed as:

```text
A single-terminal local POS prototype for a pizza shop workflow.
```

It should not yet be sold as:

```text
Mission-critical production POS for live businesses.
```

---

## 9. Is It Ready To Be Called An Early MVP?

Answer:

```text
Almost, but not quite. It is a serious MVP candidate, not a fully ready MVP.
```

### Directly Supported By Evidence

- Source and release are synced at v2.74.0.
- CI Build/Test is green.
- Release workflow is green.
- Portable ZIP is published.
- 592 automated tests pass.
- Coverage gate passes.
- SQLite persistence exists.
- Database migrations exist through 0005.
- Cart line notes persist end to end.
- Money calculation is canonical.
- Order history, reports, receipts, settings, backup/restore exist.

### Strong Inference

- It is reliable enough for demo/training use.
- It is maintainable enough for future incremental development.
- It is credible as a portfolio project.
- It is approaching local-first MVP quality.

### Not Yet Proven

- Real operator speed under pressure.
- Real shop first-run experience.
- Full assistive-tech accessibility.
- Long-term data durability in real use.
- Installer quality.
- Multi-hour/multi-day operational behavior.
- Hardware/printer/payment terminal behavior.

### Verdict

It can honestly be described as:

```text
A strong local-first MVP candidate with production-style engineering practices.
```

It should not yet be described as:

```text
Production-ready small-business POS.
```

---

## 10. What Are The Top Architecture Risks?

### 1. Form1 Still Owns Too Much Workflow

Why it matters:

Large WinForms event handlers are hard to reason about and easy to regress.

Best fix:

Continue extracting focused services and internal seams. Do not rewrite the UI.

### 2. Pizza Is Not Yet A First-Class Group

Why it matters:

Editing a pizza with toppings requires grouped behavior, but the current cart is
line-based.

Best fix:

Add a pizza group resolver/model before implementing edit-pizza.

### 3. Cart Display Lines And Domain Lines Are Still Close Together

Why it matters:

The UI needs display rows, but domain logic needs stable cart objects. Mixing the
two can cause subtle bugs.

Best fix:

Keep `CartStateService` as source of truth and treat `lvOrder` as rendering only.

### 4. SQLite Schema Growth Needs Discipline

Why it matters:

Each migration must work for fresh and existing DBs.

Best fix:

Every migration must update baseline create table and add upgrade tests.

### 5. Manual GUI Paths Remain Partly Untested

Why it matters:

Headless CI cannot fully validate every visual interaction.

Best fix:

Add manual release checklist and test internal logic where possible.

### 6. Security Model Is Local And Limited

Why it matters:

PIN protection is useful but not a full permission system.

Best fix:

Add action audit before adding complex roles.

### 7. No Installer Or Update Strategy

Why it matters:

ZIP releases are fine for developers but less friendly for shop owners.

Best fix:

Evaluate free installer options only after the app workflow is stable.

### 8. Payment Is Reference-Only

Why it matters:

Users may misunderstand non-cash payment as real processing.

Best fix:

Keep UI wording explicit: reference only, no card processing.

### 9. Reporting Is Useful But Not Business-Complete

Why it matters:

Real owners need exports, reconciliation, and sometimes tax/accounting workflows.

Best fix:

Improve reporting after core operator workflow is stable.

### 10. Documentation Can Drift

Why it matters:

This repo has many handoff docs. Stale state can mislead agents.

Best fix:

Update handoff docs immediately after release verification.

---

## 11. Why Not Rewrite The Stack?

Do not rewrite because the current stack is not the bottleneck yet.

The current stack already supports:

- Local desktop UI
- SQLite persistence
- Receipts
- Reports
- Settings
- Backups
- Tests
- CI
- Portable releases

A rewrite would risk:

- Losing working behavior
- Recreating known bugs
- Weakening test coverage
- Burning time on infrastructure
- Creating an unfinished modern shell around less product truth

The better engineering move is:

```text
Keep extracting business logic from Form1 into services while preserving the
WinForms app and validating each change.
```

This is also the stronger portfolio story. It shows judgment, not fashion-chasing.

---

## 12. How Was Money Calculation Centralized?

Before v2.68.0, money logic had drift risk. Some paths could calculate GST before
discount or pass gross totals where pre-tax subtotal was needed.

The fix introduced:

- `MoneyTruthService`
- `OrderTotals`
- Canonical subtotal/discount/net/GST/total calculation
- Shared rounding behavior
- Updates to `Order`, `PromoEngine`, `CheckoutWorkflowService`,
  `OrderConfirmationService`, `LiveTotalService`, and `ReceiptWriter`

Canonical rule:

```text
subtotal -> discount -> net -> GST on net -> total
```

Why this matters:

- Receipts match persisted totals.
- Promo behavior is explainable.
- Reporting does not drift from checkout.
- Future UI can ask for totals without reimplementing money math.

This is one of the strongest engineering improvements in the repo.

---

## 13. How Did Migrations Become Safer?

Migration safety improved by making database setup work for both:

- Brand-new databases
- Existing databases being upgraded

Important rules now used:

- Baseline `CREATE TABLE` includes current columns.
- Each new schema feature also has an idempotent migration.
- Migrations are recorded in `SchemaHistory`.
- Tests verify fresh and upgrade paths.

Example:

`v2.74.0` added `OrderLines.Notes`.

Safe behavior:

- Fresh DB creates `OrderLines.Notes`.
- Existing pre-0005 DB gets `Notes` via migration `0005_AddOrderLineNotes`.
- Legacy rows load notes as empty string.

Why this matters:

Local-first apps live or die by data safety. Users forgive rough UI more easily
than lost or corrupted local data.

---

## 14. How Was Release Packaging Fixed?

The release process evolved from fragile/broken artifact assumptions into a
proper portable package flow.

Current release behavior:

- Build Release
- Run tests
- Package full Release output, not just the EXE
- Write SHA256 sidecar
- Smoke-test package launch
- Upload ZIP and checksum to GitHub Release

Why this matters:

A WinForms EXE alone is not necessarily runnable. The portable ZIP must include
required runtime files and dependencies. The smoke test proves the artifact is
not merely built, but actually launchable.

Current release artifact:

```text
PizzaExpress-2.74.0-portable.zip
PizzaExpress-2.74.0-portable.zip.sha256
```

This is a serious open-source credibility signal.

---

## 15. How Were Flaky WinForms Tests Stabilized?

Main lessons:

- Use STA helpers for WinForms tests.
- Avoid relying on OS clipboard behavior in CI.
- Avoid real mouse/dialog behavior when an internal seam can test the logic.
- Use dialog auto-close helpers carefully.
- Prefer reflection/internal methods for deterministic smoke coverage.
- Run the full test suite, not only filtered tests, before release.

Historical example:

`v2.44.0` had a clipboard-dependent receipt dialog test that timed out in
headless CI. `v2.44.1` replaced it with a Skip-button path, restoring stability.

Phase 3A lesson:

Index-based context-menu tests broke when new items were inserted. The fix was
to use named menu items.

Phase 3B-1 lesson:

The note UI was tested through an internal apply seam instead of depending on a
real mouse click.

This shows mature QA thinking: test behavior, not fragile mechanics.

---

## 16. How Was Cart State Separated From UI?

Earlier versions leaned more heavily on `Form1` and `ListView` state.

The newer architecture uses:

- `CartLine`
- `CartStateService`
- `ICartStateService`
- Stable GUID line IDs
- `lvOrder` as a rendered view
- `ListViewItem.Tag` carrying the `CartLine.Id`

This enables:

- Remove by ID
- Increment/decrement by ID
- Duplicate by ID
- Edit notes by ID
- Future edit session by ID/group

Why this matters:

UI rows are unstable. Domain IDs are stable. Moving behavior toward
`CartStateService` reduces bugs from display order, row insertion, and context
menu changes.

---

## 17. How Were Notes Carried End To End?

v2.74.0 implemented cart line notes across the full flow:

```text
LineNotesDialog
  -> CartStateService.SetNoteChips / SetFreeTextNote
  -> CartLine.NoteChips / FreeTextNote
  -> NoteFormatter.Format
  -> lvOrder note sub-row
  -> OrderItem.Notes
  -> ReceiptWriter note line
  -> OrderLineRecord.Notes
  -> OrderLines.Notes
  -> OrderHistoryForm detail note line
```

Important design choice:

`NoteFormatter` is the single source of truth for display/persisted note string.

Why this matters:

The same note string appears in order review, receipt, persistence, and history.
That prevents subtle drift such as receipt saying one thing and history showing
another.

Notes are additive:

- No notes means no new row/line.
- Notes do not affect pricing.
- Legacy rows load safely.

---

## 18. How Were Docs Kept Truthful?

The project uses multiple durable context files:

- `README.md`
- `CHANGELOG.md`
- `PROJECT_HANDOFF.md`
- `AGENTS.md`
- `CLAUDE.md`
- `FIRST-RUN.md`
- `docs/CHATGPT_PRODUCT_BRIEF.md`
- This answers document

Good doc behavior:

- Versions/test counts updated after verification
- Release run IDs recorded
- Known limitations stated clearly
- Hype avoided
- Future phases marked as future, not implemented
- Manual verification gaps named

Known risk:

Docs can drift quickly when releases happen often. The rule should be:

```text
After every release, update the handoff docs in the same session.
```

---

## 19. How Can I Explain This Project In An Interview?

Use this story:

```text
Pizza Express NZ started as a C# WinForms pizza-ordering app. I evolved it into
a serious local-first POS prototype without rewriting the stack. I added
SQLite/Dapper persistence, idempotent migrations, canonical money calculation,
order history, reporting, receipts, backup/restore, staff PIN hardening,
portable release packaging, GitHub Actions CI, coverage gating, and hundreds of
regression tests. The main engineering theme was incremental modernization:
move business logic out of UI code, keep behavior verified, avoid paid services,
and keep documentation truthful.
```

Strong interview angles:

- You resisted a rewrite.
- You improved architecture incrementally.
- You centralized money logic.
- You fixed release packaging.
- You stabilized flaky WinForms tests.
- You added migration safety.
- You created real handoff docs.
- You were honest about limitations.

If asked "Is it production-ready?":

```text
No. It is a serious local-first MVP candidate and strong portfolio project, but
not production-grade POS. It lacks live payments, inventory, multi-register
sync, real roles, hardware integrations, and field validation.
```

That answer is stronger than pretending.

---

## 20. Portfolio Case Study Draft

### Title

Evolving a WinForms Pizza POS into a Production-Style Local-First Prototype

### Problem

The project needed to become more than a class-style ordering form. It needed
real persistence, reliable calculations, release packaging, backup/restore,
tests, and maintainable architecture without changing stack or adding paid
services.

### Constraints

- Keep C# WinForms
- Keep .NET Framework 4.8
- Keep local SQLite
- Use free/open-source tooling
- Preserve behavior
- Avoid blind rewrites

### Actions

- Centralized money logic in `MoneyTruthService`
- Added/strengthened SQLite migrations
- Built order history, reports, backups, settings, receipts
- Hardened PIN handling
- Extracted services from Form1
- Added CartStateService
- Added cart line actions and notes
- Fixed release packaging
- Added CI and coverage gate
- Grew tests to 592 passing
- Kept docs synchronized

### Result

The app became a credible local-first POS prototype with a verified release
pipeline and high regression coverage. It is still not production-grade POS, but
it demonstrates mature engineering judgment.

### What I Learned

- Incremental refactoring beats rewrite theater.
- Money logic must have one source of truth.
- Desktop UI tests need careful seams.
- Local data safety matters.
- Honest docs are part of engineering quality.

---

## 21. Manual QA Checklist For v2.74.0

### Startup

- Launch portable release.
- Confirm app opens without crash.
- Confirm data path works under `%APPDATA%\PizzaExpress`.
- Confirm no unexpected first-run errors.

### Basic Pizza Order

- Select size.
- Select crust.
- Select toppings.
- Set quantity.
- Confirm order.
- Verify subtotal/GST/total.

### Multiple Pizzas

- Add first pizza to cart.
- Add second different pizza.
- Confirm both appear.
- Verify totals.

### Cart Line Actions

- Right-click line.
- Confirm right-click selects row under cursor.
- Increase quantity.
- Decrease quantity.
- Confirm decrease disabled at quantity 1.
- Duplicate line.
- Remove line.

### Cart Line Notes

- Right-click line.
- Click `Edit notes...`.
- Toggle one or more chips.
- Enter free text.
- Confirm dialog.
- Verify indented note sub-row appears.
- Clear notes and confirm sub-row disappears.

### Promo

- Apply `PIZZA10`.
- Confirm discount is based on pre-tax subtotal.
- Confirm GST is calculated after discount.
- Confirm receipt totals match UI.

### Payment

- Cash: enter paid amount and confirm change.
- Non-cash: enter reference.
- Confirm card-like reference is masked.
- Confirm full card number is not stored/displayed.

### Submit / Receipt

- Submit order.
- Confirm receipt appears.
- Confirm item notes appear under item.
- Confirm totals line order.
- Test save/copy/print options where practical.

### Order History

- Open history.
- Find submitted order.
- View details.
- Confirm item notes appear.
- Search/filter/sort.
- Void order with PIN gate.
- Delete order with PIN gate if appropriate.

### Reporting

- Open sales report.
- Confirm order contributes correctly.
- Open end-of-day report.
- Confirm totals/payment split are plausible.
- Confirm notes do not affect revenue.

### Settings

- Open settings with PIN flow.
- Change a price.
- Save.
- Start new order.
- Confirm new price affects total.

### Backup / Restore

- Run manual backup.
- Confirm backup exists.
- View auto-backups.
- Restore only with safe test data.
- Confirm restore requires fresh auth where implemented.

### Migration

- Fresh DB launches successfully.
- Existing pre-0005 DB upgrades with `OrderLines.Notes`.
- Legacy rows load with blank notes.

---

## 22. What Should Another AI Agent Know Before Touching The Repo?

An agent should know:

1. This is a C# WinForms/.NET Framework 4.8 app.
2. Do not rewrite the stack.
3. Do not add paid services.
4. Do not trust docs without checking current code/test/workflow evidence.
5. Current version is v2.74.0.
6. Tests are run with `.\scripts\Run-Tests.ps1`.
7. Coverage is package-level for `WindowsFormsApplication3`.
8. Form1 is large; extract carefully, do not dump more logic into it.
9. SQLite migrations must support fresh and existing DBs.
10. Payment references must not store full card numbers.
11. Clipboard-dependent tests are unreliable in CI.
12. Context-menu tests should use item names, not indexes.
13. Phase 3B-2 needs design before code.

If the agent is continuing development, it should read:

- `PROJECT_HANDOFF.md`
- `AGENTS.md`
- `CLAUDE.md`
- `CHANGELOG.md`
- `docs/CHATGPT_PRODUCT_BRIEF.md`
- `docs/CHATGPT_PRODUCT_ANSWERS.md`

---

## 23. What Must Happen Before Production-Grade Claims?

Before calling this production-grade small-business POS, the product would need:

- Field testing with real operators
- Installer/update workflow
- More complete audit trail
- Staff roles and permissions
- Live payment integration or explicit payment-terminal workflow
- Refund/void reason workflows
- Inventory or explicit non-inventory positioning
- Hardware/printer validation
- Data recovery drills
- Support/troubleshooting process
- Accessibility validation
- Multi-day operational soak testing

Until then, say:

```text
Production-style engineering prototype, not production-grade POS.
```

---

## 24. Most Important Truths To Preserve

- The app is local-first.
- The app is Windows-only.
- The app does not process live payments.
- The app is single-workstation.
- The app has real tests and release validation.
- The app has canonical money calculation.
- The app has safe migrations through 0005.
- The app has cart line notes end to end.
- The app still needs edit-pizza design.
- The app should not be rewritten blindly.

---

## 25. Final Recommendation

The next serious move is not to add a flashy feature. The next serious move is
to solve the pizza grouping model for edit-pizza.

Recommended next prompt:

```text
Using the Pizza Express NZ product brief and answers document, design Phase
3B-2: editing a pizza's size, crust, toppings, and quantity with live price
difference. Start by comparing an explicit pizza group model against UI-side
sibling reconciliation. Recommend the smallest maintainable design that avoids
putting grouping logic into Form1.
```

Best next implementation principle:

```text
Design the domain seam first, then build the UI.
```

That is how this project keeps moving from strong prototype toward credible MVP
without collapsing back into a big WinForms god-form.
