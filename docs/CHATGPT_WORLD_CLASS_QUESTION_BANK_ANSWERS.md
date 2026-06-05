# Pizza Express NZ - World-Class Question Bank Answers

Last verified from this workspace: 2026-06-05

Companion documents:

- `docs/CHATGPT_PRODUCT_BRIEF.md`
- `docs/CHATGPT_PRODUCT_ANSWERS.md`
- `PROJECT_HANDOFF.md`
- `AGENTS.md`
- `CLAUDE.md`

Purpose:

This document answers the full product question bank for Pizza Express NZ in a
structured, evidence-aware way. It is designed for use in a fresh ChatGPT
conversation, a product strategy session, an interview, a roadmap discussion, or
a future coding-agent handoff.

It does not pretend that a finite document can literally answer every possible
future question. Instead, it gives the current best answer to every major angle
raised in the question bank: product vision, users, POS workflow, pizza builder,
architecture, cart, checkout, money, receipt, history, reporting, security,
backup, UX, accessibility, data model, testing, release, real-shop readiness,
competition, roadmap, moonshots, readiness, and the master next decision.

Current verified baseline:

- Version: `v2.74.0`
- Commit: `2d412897795c670367c3a7198049937d9e00e466`
- Short commit: `2d41289`
- Branch state: `master == origin/master`
- Latest GitHub release: `v2.74.0`
- Build/Test workflow: `26994173879`, green
- Release workflow: `26994177571`, green
- Tests: `592/592`
- Coverage: `96.7%` line-rate on the `WindowsFormsApplication3` package
- Coverage gate: `75%`
- Release artifact: `PizzaExpress-2.74.0-portable.zip` plus `.sha256`

Evidence note:

This document uses the verified v2.74.0 release state. It does not claim that
new tests were run while writing this document.

---

## 0. The Core Truth

Pizza Express NZ is now a serious, local-first, Windows desktop POS prototype
for a small pizza shop. It is not a toy, but it is also not production-grade
commercial POS software.

The most honest label is:

```text
Serious prototype / strong portfolio project moving toward early MVP credibility.
```

The best next ambition is:

```text
Become the strongest credible single-terminal, local-first pizza shop POS MVP.
```

The best product strategy is:

```text
Keep winning on reliability, clarity, local-first operation, zero subscription
cost, pizza-specific workflow, truthful engineering, and incremental maturity.
Do not chase cloud, payments, inventory, or multi-register complexity before the
single-terminal pizza workflow is excellent.
```

The next architectural fork is:

```text
Should pizza become an explicit grouped domain object, or should the UI keep
reconciling base pizza lines plus sibling topping lines?
```

The recommended answer:

```text
Introduce an explicit pizza group concept behind services before building a
serious edit-pizza workflow.
```

---

## 1. The One Big Product Question

### Best Answer

Pizza Express NZ should become the best zero-budget, local-first pizza shop POS
for a single independent store that wants reliability, simplicity, owner
control, and no subscription dependency.

The product should not try to beat Square, Toast, Lightspeed, or other mature
commercial platforms on breadth. It should beat them on:

- Offline-first confidence
- Simple pizza-specific workflow
- No subscription cost
- Transparent local data
- Owner-controlled backups
- Clear receipts and reports
- Honest maintainability
- Strong portfolio-quality engineering

### Product Identity

Primary identity:

```text
Local-first pizza shop POS / ordering system.
```

Secondary identities:

- Strong portfolio project
- Responsible WinForms modernization case study
- Teaching repo for incremental refactoring
- Zero-budget POS prototype

It should not primarily be framed as a generic restaurant platform yet.

### What "World's Best" Means Here

For this project, "world's best" should mean:

- Best local-first single-terminal pizza POS prototype
- Best zero-budget production-style WinForms portfolio project
- Best honest example of evolving legacy desktop UI without a rewrite
- Best small-shop operator flow within current stack constraints

It should not mean:

- Most features
- Cloud SaaS
- Enterprise POS
- Payment processor
- Inventory suite
- Multi-location restaurant OS

### First Optimization Target

Optimize first for:

```text
Counter operator speed and shop-owner trust.
```

Developer/recruiter value follows naturally if the product becomes more
operator-real and architecturally cleaner.

---

## 2. Product Vision Questions

### One-Sentence Promise

```text
Pizza Express NZ is a local-first Windows POS that helps a small pizza shop take
orders quickly, calculate totals correctly, print receipts, preserve history,
and recover data without subscriptions or cloud dependence.
```

### Why Use It Instead Of Paper, Excel, Or Generic POS?

Compared with paper:

- It calculates totals, GST, discounts, and change.
- It stores order history.
- It produces receipts and reports.
- It reduces manual arithmetic mistakes.

Compared with Excel:

- It has a real ordering workflow.
- It has structured validation.
- It has receipt and reporting flows.
- It has migrations and backup behavior.

Compared with Square/Lightspeed/Toast:

- It has no subscription dependency.
- It is local-first.
- It is customizable.
- It is pizza-specific.

But commercial systems are still stronger for payments, hardware, staff roles,
inventory, support, and field-tested reliability.

### Unfair Advantage

The strongest unfair advantage is:

```text
Local-first simplicity plus pizza-specific workflow plus zero subscription cost.
```

The engineering unfair advantage for portfolio/interview use is:

```text
Production-minded discipline inside a humble WinForms stack.
```

### Niche Or General?

Stay pizza-first for now. Do not generalize into cafes/bakeries/takeaways until
the pizza domain is modeled properly. A generic POS before a clean pizza model
would create more complexity and less product identity.

---

## 3. Customer And User Questions

### Counter Operator

The operator needs speed, clarity, and safe recovery from mistakes.

Current strengths:

- Can add pizzas, drinks, sides, notes, quantity changes, duplicate lines.
- Can review cart before checkout.
- Can use receipts and order history.
- Can rely on canonical totals.

Current gaps:

- Cannot yet edit a full pizza group after adding it.
- The UI is still classic tabbed WinForms, not optimized for touch-heavy rush
  operation.
- Manual GUI verification is still needed for some visual flows.

Best next operator feature:

```text
Edit pizza size/crust/toppings/qty with live price difference.
```

### Store Owner / Manager

The owner needs trust, control, reports, recovery, and simple setup.

Current strengths:

- Settings-backed pricing
- Sales and end-of-day reports
- Order history
- Staff PIN
- Backup/restore
- Portable release package

Current gaps:

- No staff identity per action
- No append-only audit table
- Delete still exists as a destructive action
- No installer
- No real operator field trial

Best next owner-trust features:

- Void audit table
- Manager-level approval for destructive actions
- First-run setup improvements
- Better daily close / cash reconciliation

### Developer / Maintainer

The maintainer needs clear boundaries and proof.

Current strengths:

- Services for money, cart state, checkout, submission, receipt, repository
- Idempotent migrations
- Extensive tests
- CI and release workflows
- Handoff docs

Current gaps:

- `Form1.cs` still owns too much orchestration.
- Pizza grouping is implicit.
- Some docs can drift after release unless updated immediately.

Best next developer move:

```text
Design pizza grouping as a domain concept before surfacing edit-pizza UI.
```

---

## 4. Core POS Workflow Questions

### Fastest Ideal Flow

The ideal operator flow should become:

```text
Select pizza -> select crust/toppings -> quantity -> add/confirm -> payment ->
receipt -> next order.
```

For common orders, the goal should be:

```text
Under 20 seconds for a trained operator.
```

For complex orders, the goal should be:

```text
Always clear what is in the order and what changed.
```

### Current Workflow Quality

Current workflow is credible but not yet excellent:

- Order composition works.
- Confirmation works.
- Payment works.
- Receipt/history/reporting work.
- Cart line actions are improving.
- Notes now flow end to end.

Weakness:

- Editing a previously added pizza is the next major missing operator recovery
  flow.

### Paused / Draft Orders

Draft order support is not implemented yet. It is a good future feature, but not
before edit-pizza and pizza grouping. Draft recovery matters more once the cart
model can represent complex pizza groups safely.

### Order Status

Current status support exists around active/voided style order handling, but a
full production order lifecycle is not present.

Future useful states:

- Draft
- Submitted
- Paid
- Preparing
- Ready
- Collected
- Voided
- Refunded

Do not add these until the UI and reporting actually use them.

---

## 5. Pizza Builder Questions

### What Is A Pizza?

Today:

```text
A pizza is represented as a base cart line plus sibling topping lines.
```

Recommended future:

```text
A pizza should become an explicit group with base properties and child
modifiers.
```

Future conceptual model:

```text
PizzaGroup
  Id
  Size
  Crust
  Quantity
  Toppings[]
  Notes
  BasePrice
  ModifierPrice
  LineTotal
```

### Why Grouping Matters

Without grouping, these become fragile:

- Edit toppings
- Duplicate full pizza
- Increase quantity of full pizza with toppings
- Receipt reconstruction
- Reporting pizza/topping counts
- Kitchen display
- Price-difference preview
- Draft restore

### Recommended Phase 3B-2 Direction

Build Phase 3B-2 around:

```text
Explicit pizza group model behind services first, UI second.
```

Do not make Form1 responsible for reconstructing pizza groups from visual list
rows. That would spread domain logic into the UI.

### Topping Rules

Future topping model should support:

- Normal toppings
- Extra toppings
- Removed toppings
- Premium toppings
- Potential half-pizza toppings
- Free/included toppings

Do not implement all of these at once. Design the model so they can be added
later.

---

## 6. Critical Architecture Fork Questions

### Option A: Explicit Pizza Group Model

Pros:

- Clear domain model
- Easier edit-pizza flow
- Safer duplication
- Better receipt/history reconstruction
- Better reporting
- Better future KDS
- Less Form1 logic

Cons:

- Requires careful migration/path design
- Requires mapping to existing display rows
- Adds a new abstraction

### Option B: UI-Side Sibling Reconciliation

Pros:

- Faster first patch
- Less model change initially
- Can preserve current list display

Cons:

- Fragile
- Spreads grouping rules into Form1
- Harder to test
- Easy to break with future features
- Harder to persist/reconstruct accurately

### Recommendation

Use Option A, but introduce it incrementally.

Best sequence:

1. Add grouping concept in cart/domain layer.
2. Keep current `lvOrder` display compatible.
3. Add tests for grouping, duplicate, quantity, notes, totals.
4. Add edit dialog.
5. Only then consider persistence changes if needed.

---

## 7. Cart And Checkout Questions

### Current Cart Strengths

- Stable `CartLine.Id`
- `CartStateService`
- Increase/decrease
- Duplicate
- Remove
- Notes
- Canonical totals
- Service-backed state

### Current Cart Gaps

- No persisted draft cart
- No parked orders
- No multiple open orders
- No explicit pizza group
- No edit-pizza UI

### Checkout Strengths

- Customer validation
- Payment validation
- Promo handling
- Canonical money
- Payment reference masking
- Receipt generation
- Persistence

### Checkout Gaps

- No real payment gateway
- No post-submit payment adjustment workflow
- No refund workflow
- No manager approval for discounts/overrides

### Recommended Next Cart Work

Do not jump to parked orders or drafts first. Finish edit-pizza grouping first.
Drafts become more valuable after the cart model is ready to serialize complex
orders safely.

---

## 8. Money, Tax, And Discount Questions

### Current Answer

The money foundation is one of the strongest parts of the project.

Canonical flow:

```text
subtotal -> discount -> net -> GST -> total
```

Current source of truth:

- `MoneyTruthService`
- `OrderTotals`

Important guarantees:

- Discounts are pre-tax.
- GST applies to net.
- Receipt follows canonical money order.
- Promo wiring was corrected after Phase 0.
- Totals are protected by tests.

### Remaining Money Questions

Future work should decide:

- Are delivery fees taxable?
- Can discounts stack?
- Can discounts expire?
- Can manager-only discounts exist?
- Can refunds reverse GST correctly?
- Should price overrides exist?

Recommended rule:

```text
Never add a money feature unless it is tested across cart, checkout, receipt,
persistence, history, and reporting.
```

---

## 9. Receipt Questions

### Current Receipt Quality

Receipts are credible:

- Show items
- Show notes
- Show discount/net/GST/total correctly
- Show payment reference when present
- Can be saved/copied/printed/skipped
- Are tested separately from UI where possible

### Receipt Gaps

- Not optimized for thermal printer width
- No separate kitchen copy
- No template customization
- No reprint workflow strongly surfaced
- No legal/business footer configuration

### Best Receipt Improvements

1. Add receipt reprint from order history.
2. Add configurable shop details/footer.
3. Add kitchen copy format.
4. Add thermal-width formatting mode.

Do not add fancy receipt customization before basic reprint and printer-format
confidence.

---

## 10. Order History Questions

### Current History Strengths

- Persisted order history
- Search/filter/sort
- View details
- Void/delete
- CSV export
- Notes visible in details
- Payment references loaded

### Major Trust Gap

Delete is risky in operational software.

Best future direction:

```text
Move toward void/archive/audit-first behavior, and make true deletion rare or
owner-only.
```

### Recommended History Improvements

1. Add `VoidAudit` table.
2. Record reason for void/delete.
3. Record staff identity if/when staff accounts exist.
4. Add reprint receipt.
5. Make destructive actions manager-gated.

---

## 11. Reporting Questions

### Current Reporting Strengths

- Sales reports exist.
- End-of-day reports exist.
- CSV/text builders are tested.
- Voided orders are excluded from revenue where appropriate.

### What Owners Actually Need

Most useful owner reports:

- Daily gross/net/GST
- Payment split
- Voids/discounts
- Top pizzas/sides/drinks
- Hourly sales pattern
- Cash expected vs cash received
- Promo impact

### Recommended Next Reporting Work

Do not build a huge analytics dashboard yet.

Best next reporting feature:

```text
End-of-day close report with cash reconciliation and visible void/discount
summary.
```

This has more owner value than advanced charts.

---

## 12. Staff, Security, And Trust Questions

### Current Trust Model

Current model:

```text
Local-machine trust with optional staff PIN gates.
```

Current strengths:

- PBKDF2 PIN storage
- Legacy plaintext upgrade
- Lockout/throttling
- Re-auth for sensitive actions where implemented
- Masked payment references

### Not Present Yet

- Individual staff accounts
- Staff roles
- Per-action identity audit
- Encrypted database
- Append-only audit log

### Recommended Security Direction

Do not overbuild enterprise security.

Best next trust features:

1. Staff profile/PIN identity, if scope allows.
2. Void audit with reason.
3. Manager-only destructive actions.
4. Clear local data/security explanation in UI/docs.

The product should honestly say:

```text
This is a local desktop POS with local trust boundaries, not a hardened
multi-user security platform.
```

---

## 13. Backup, Restore, And Disaster Questions

### Current Backup Strengths

- Daily rolling auto-backup
- Manual backup
- Restore with safety copy
- DB size helper
- Backup/restore UI in settings
- Tests around backup service

### Remaining Disaster Gaps

- No user-visible backup health dashboard
- No warning if backups fail repeatedly
- No restore wizard
- No corruption repair
- No off-machine backup automation

### Best Next Backup Improvement

Add a simple backup health panel:

- Last backup date/time
- Backup folder path
- Number of backups
- Restore instructions
- Warning if no backup exists

This would raise owner trust without paid services.

---

## 14. UX And Operator Speed Questions

### Current UX Truth

The app is usable, but still classic WinForms. It is not yet a premium,
touch-first POS interface.

Current operator-speed wins:

- Cart line right-click actions
- Notes modal
- Live totals
- Keyboard shortcuts
- Context-menu row targeting

Current operator-speed gaps:

- Full pizza editing
- Common combos
- Repeat last order
- Quick favorite orders
- Touch layout
- Guided vs expert mode

### Best UX Principle

```text
Every operator action should either be fast, reversible, or clearly confirmed.
```

Actions that should be fast:

- Add common item
- Increase quantity
- Duplicate
- Add note
- Clear field

Actions that should be confirmed/gated:

- Void
- Delete
- Restore DB
- Change settings
- Apply manager discount

---

## 15. Accessibility Questions

### Current State

Accessibility has improved:

- Mnemonics
- Keyboard shortcuts
- Labels
- Decorative image handling
- Some smoke tests

But full accessibility is not proven:

- No full screen-reader audit
- No high-contrast certification
- No full keyboard-only operator trial
- No low-vision field test

### Best Accessibility Direction

1. Manual keyboard-only test script.
2. Screen-reader pass on main workflow.
3. High-DPI/high-contrast review.
4. Ensure context-menu actions have keyboard alternatives.
5. Ensure note/edit dialogs have clear focus order.

Accessibility should improve without rewriting WinForms.

---

## 16. Data Model Questions

### Current Data Model Strengths

- Orders and order lines persist.
- Settings persist.
- Schema history exists.
- Migrations are idempotent.
- Payment reference and notes were added through migrations.
- Legacy rows normalize safely.

### Current Data Model Gaps

- Pizza grouping is implicit.
- Toppings are sibling lines.
- No audit tables.
- No staff identity table.
- No draft order table.
- No customer table.
- No menu price history.

### Recommended Data Model Evolution

Add only what supports the next real workflow.

Priority order:

1. Pizza grouping concept in memory/domain.
2. Draft order model only after grouping.
3. Void audit table.
4. Staff identity if manager controls grow.
5. Menu price history only if reporting needs it.

Do not add tables just because they sound production-like.

---

## 17. Engineering Architecture Questions

### Strongest Architecture Moves Already Made

- `MoneyTruthService`
- `CartStateService`
- `CheckoutWorkflowService`
- `OrderConfirmationService`
- `LiveTotalService`
- `OrderSubmissionService`
- `ReceiptOptionsDialog`
- `LineNotesDialog`
- `NoteFormatter`
- Repository/migration hardening

### Biggest Remaining Risk

```text
Form1 still knows too much.
```

But the solution is not a rewrite. The solution is focused extraction around
real product seams.

### Next Best Architecture Extraction

For Phase 3B-2:

- Extract pizza grouping/edit model into services.
- Let Form1 read controls and open dialogs.
- Keep pricing and grouping rules outside Form1.

Good architecture principle:

```text
Form1 should orchestrate UI. Services should own meaning.
```

---

## 18. Testing And QA Questions

### Current Automated Proof

- 592 tests
- Package coverage gate
- Release package smoke
- Migration tests
- Service tests
- Repository tests
- WinForms smoke tests

### What Automated Tests Cannot Fully Prove

- Real operator speed
- Mouse feel
- Visual layout comfort
- Printer behavior
- Screen-reader behavior
- Real shop pressure
- Hardware reliability

### Manual QA Must-Haves

Manual QA should cover:

- Add pizza
- Multi-pizza order
- Quantity increase/decrease
- Duplicate
- Notes
- Promo
- Payment
- Receipt
- History
- Reports
- Settings
- Backup/restore
- Migration upgrade

Best QA mindset:

```text
Automated tests prove data and behavior paths. Manual QA proves operator trust.
```

---

## 19. Release And Distribution Questions

### Current Release Quality

Release quality is strong for a zero-budget project:

- GitHub release on tag push
- Portable ZIP
- SHA256 sidecar
- Package smoke test
- CI build/test/coverage

### Main Distribution Gap

Portable ZIP is acceptable for technical users, but less friendly for shop
owners.

Next distribution improvements:

1. Better first-run guide in app.
2. Installer exploration with free tooling.
3. Version/about screen clarity.
4. Backup/data-location explanation in UI.
5. Sample/demo mode.

Do not add auto-update yet. It adds trust and security complexity.

---

## 20. Real Shop Readiness Questions

### Current Readiness

The app is ready for:

- Demo use
- Portfolio review
- Technical evaluation
- Simulated shop day
- Local trial with non-critical/demo orders

It is not yet ready for:

- Unsupervised real business operation
- Live payment operation
- Multi-staff accountability
- Multi-terminal operation
- Hardware-dependent production checkout

### Evidence Needed For Early MVP Claim

To honestly call it an early MVP, gather:

- Manual GUI QA pass
- One full simulated business day
- Owner/operator feedback
- Installer/first-run validation on clean Windows machine
- Recovery test from backup
- Receipt print test on real or simulated printer
- Report reconciliation after a mock day

---

## 21. Competitive Questions

### What Commercial POS Does Better

- Payments
- Hardware
- Support
- Multi-terminal
- Cloud sync
- Inventory
- User roles
- Refunds
- Compliance
- Field-tested UX

### What Pizza Express NZ Can Do Better

- No subscription
- Local-first
- Simple
- Transparent
- Customizable
- Educational
- Easier to reason about
- Works as a portfolio proof

### What Not To Copy

Do not copy:

- Bloated setup
- Cloud lock-in
- Complex pricing tiers
- Heavy admin UI
- Features that require paid services
- Enterprise workflows a small shop does not need

### What To Copy

Copy principles:

- Fast item entry
- Clear modifiers
- Easy corrections
- Reliable receipts
- Safe voids
- Good daily close
- Obvious backup/recovery
- Clean first-run setup

---

## 22. Feature Roadmap Questions

### Must-Have Next

Recommended order:

1. Phase 3B-2 pizza group/edit workflow.
2. Manual operator QA script and results doc.
3. Void audit / safer destructive actions.
4. First-run/install polish.
5. End-of-day close/cash reconciliation.

### Nice-To-Have Later

- Favorites
- Common combos
- Training mode
- Kitchen receipt
- Customer lookup
- Menu import/export
- Touch layout
- Weekly owner summary

### Dangerous Or Expensive

Avoid for now:

- Payment gateway
- Cloud sync
- Multi-register
- Online ordering
- Mobile app
- Inventory
- Accounting integration
- Auto-update

These are not bad forever. They are bad before the local core is excellent.

---

## 23. "World's Best" Extreme Questions

### Best Realistic Extreme Goal

```text
Become the best local-first, zero-subscription pizza POS prototype for a single
independent shop.
```

This would require:

- Rock-solid local database
- Crash recovery
- Clear pizza grouping
- Fast editing
- Excellent receipts
- Owner-ready reports
- Backup health
- Installer
- Manual operator proof
- Honest docs

### Long-Term Stretch Ideas

- Health-check dashboard
- Busy-period prediction
- Prep quantity suggestions
- Weekly owner summary
- Training mode
- Expert/guided modes
- Accessibility-first keyboard workflow

These are ideas, not immediate requirements.

---

## 24. Moonshot Questions

### If It Had To Run For 10 Years

It would need:

- Migration compatibility discipline
- Backup verification
- Long-term release archives
- Installer/repair flow
- Database integrity checks
- Minimal external dependencies

### If Internet Never Existed

Pizza Express NZ is already close philosophically:

- Local DB
- Local backups
- Local reports
- Local release artifact

Missing:

- Offline installer bundle
- Offline documentation
- Better local help

### If Every Mistake Cost $100

The product would need:

- Undo/review before submit
- Safer edit flow
- Strong void audit
- Clear receipt preview
- Manager approvals
- Better destructive-action friction

### If A Blind Operator Used It

It would need:

- Full keyboard path
- Screen-reader labels
- No mouse-only actions
- No color-only status
- Tested focus order
- Accessible list details

---

## 25. Brutally Honest Product Readiness Questions

### What Is Proven

Proven by code/tests/release evidence:

- Local build/release workflows
- 592 tests
- Canonical money behavior
- Cart line notes data path
- SQLite persistence
- Migrations including notes
- Receipt generation
- Order history persistence
- Backup service behavior
- Release packaging

### What Is Partly Proven

Partly proven:

- WinForms UI flows
- Operator speed
- Accessibility
- Real printer behavior
- Real shop readiness
- Destructive-action trust

### What Is Not Proven

Not proven:

- Real shop day operation
- Real staff training
- Live payment handling
- Multi-terminal use
- Inventory
- Production support
- Hardware integrations

### What Would Make It Early MVP

Minimum evidence:

- Edit-pizza workflow
- Manual operator QA
- Safer void/delete audit
- First-run setup confidence
- Realistic receipt/report validation
- One full simulated business day

### What Would Make It Production-Ready

Production-ready would require much more:

- Field trial
- Installer/support
- Hardware plan
- Payment story or explicit no-payment scope
- Staff roles/audit
- Recovery procedures
- Real owner acceptance

Do not claim production-ready before this evidence exists.

---

## 26. Best Next Product Decisions

### Decision 1: Pizza Group Model

Recommendation:

```text
Yes, introduce an explicit pizza group concept before serious edit-pizza UI.
```

Reason:

Editing a pizza is not a line-level problem once toppings are involved.

### Decision 2: Phase 3B-2 UX

Recommendation:

```text
Use a modal edit-pizza dialog first.
```

Why:

- Matches current modal pattern
- Keeps Form1 smaller
- Easier to test
- Supports OK/Cancel semantics
- Can show live price difference

### Decision 3: Early MVP Proof

Recommendation:

```text
Define an "operator day" script and run it manually.
```

Include:

- 10 common orders
- Edits
- Notes
- Promo
- Cash/card reference
- Void
- Report
- Backup

### Decision 4: Destructive Actions

Recommendation:

```text
Move delete toward archive/void/audit-first behavior.
```

### Decision 5: Demo Path

Recommendation:

Create a scripted demo:

1. First launch/data location
2. Add pizza with toppings
3. Add notes
4. Duplicate/quantity edit
5. Promo
6. Payment
7. Receipt
8. History
9. Report
10. Backup

---

## 27. The Master Question

Question:

```text
What is the smallest, safest, most testable product increment that makes Pizza
Express NZ feel more like a real pizza shop POS without violating its strengths:
local-first, zero-budget, WinForms, SQLite, honest scope, and incremental
engineering discipline?
```

Answer:

```text
Design and implement Phase 3B-2: a proper edit-pizza workflow built on an
explicit pizza grouping concept, with live price difference, safe cancel/save,
receipt/history consistency, migration/backward compatibility if needed, and
manual operator QA.
```

Why this is the answer:

- Operators need to correct orders quickly.
- Pizza with toppings is currently split across sibling lines.
- The current line-scoped edit API is not enough for a full pizza edit.
- The next serious product step is not another small button; it is making the
  pizza domain honest.

The recommended design goal:

```text
When an operator edits a pizza, the app should treat the base pizza, toppings,
quantity, and notes as one understandable unit, preview the price difference,
and save or cancel without ambiguity.
```

---

## 28. Prioritized Strategy

### Next 30 Days

1. Manual GUI pass for v2.74.0 notes.
2. Phase 3B-2 design: pizza grouping vs reconciliation.
3. Implement first slice of pizza grouping behind services.
4. Add edit-pizza dialog with live price difference.
5. Full regression and manual QA.

### Next 60 Days

1. Safer void/delete audit behavior.
2. Better order-history reprint/copy flow.
3. Backup health UI.
4. End-of-day close/cash reconciliation.
5. First-run setup polish.

### Next 90 Days

1. Installer exploration.
2. Touch/operator speed pass.
3. Accessibility manual audit.
4. Simulated full business day test.
5. Portfolio case study and demo script.

---

## 29. What To Tell ChatGPT Next

Paste this for the next strategy/design session:

```text
I have Pizza Express NZ v2.74.0, a C# WinForms/.NET Framework 4.8 local-first
pizza POS with SQLite + Dapper, 592 tests, 96.7% package line coverage, green
CI/release, and a published portable ZIP. It supports cart state, canonical
money, notes, receipts, history, reports, settings, PIN, backup/restore, and
release packaging.

The next feature is Phase 3B-2: edit pizza size/crust/toppings/qty with live
price difference. The core problem is that today a pizza with toppings is a base
line plus sibling topping lines, while the edit-session API is line-scoped.

Help me design the safest, most testable implementation. Compare explicit pizza
group model vs UI-side sibling reconciliation. Recommend the architecture,
data flow, UI flow, migration/backward compatibility, tests, and manual QA.
Do not suggest a stack rewrite or paid services.
```

---

## 30. Final Answer

Pizza Express NZ should continue becoming a credible local-first pizza POS MVP,
not a bloated generic restaurant platform. The strongest next move is Phase
3B-2: make pizza editing real by introducing a domain concept that treats a
pizza and its toppings as one editable unit.

The product already has unusually strong foundations for a zero-budget WinForms
project: canonical money, tested persistence, migrations, receipts, reports,
backup/restore, staff PIN hardening, CI, release packaging, and truthful docs.
The work now is to turn those foundations into operator-grade UX and owner-grade
trust without overreaching.

If you remember only one sentence, remember this:

```text
Make the pizza domain honest, keep the app local-first, prove every critical
flow, and never call it production-ready until real operator evidence exists.
```
