# Pizza Express NZ - ChatGPT Product Brief

Last verified from this workspace: 2026-06-05

This document is a durable, paste-ready briefing for discussing Pizza Express NZ
with ChatGPT, Claude, another coding agent, a recruiter, a reviewer, or a product
strategist. It explains what the product is, what it is not, how it works, what
has been shipped, what matters technically, and where the next product ideas
should start.

Use this document when you want to ask:

- "What should this product become next?"
- "How can I explain this project in an interview?"
- "What would make this closer to a real MVP?"
- "What UX should we design next?"
- "What should the roadmap be?"
- "How do I compare this against serious POS/order-management software?"
- "What should another AI agent know before touching the repo?"

---

## 1. Paste-Ready Context Prompt

If you want to start a fresh ChatGPT conversation, paste this first:

```text
You are helping me reason about a real repository: Pizza Express NZ, a C#
WinForms desktop POS/order-management system for Windows.

Current verified state:
- Version: v2.74.0
- Repository state: master == origin/master == 2d41289
- Latest release: v2.74.0 published on GitHub
- Build/Test workflow: green, run 26994173879
- Release workflow: green, run 26994177571
- Tests: 592/592 passing
- Coverage: 96.7% line-rate on the WindowsFormsApplication3 package, gated at 75%
- Release artifact: PizzaExpress-2.74.0-portable.zip + .sha256

Stack:
- C# WinForms
- .NET Framework 4.8
- SQLite + Dapper
- MSTest + NSubstitute
- GitHub Actions on Windows
- Zero-budget/open-source/local-only constraint

Honest product tier:
- Serious prototype / strong portfolio project moving toward early MVP credibility.
- Not production-grade small-business POS yet.
- Not cloud POS, not multi-register, not payment-gateway-integrated, not inventory/KDS.

What it does:
- Builds pizza orders with sizes, crusts, toppings, drinks, water, sides, dips.
- Supports quantity changes, multiple pizza lines, cart line duplicate/increase/decrease.
- Supports cart line notes: quick chips + free text, rendered in order review,
  receipt, and persisted history.
- Uses canonical money calculation: subtotal -> discount -> net -> GST -> total.
- Supports promo codes, payment references, receipts, order history, reports,
  settings-backed pricing, staff PIN, database backups, and portable releases.

Important design constraint:
- The cart currently models a pizza as a base pizza line plus sibling topping
  lines. This matters for future edit-pizza work because the edit-session API
  is line-scoped, while a pizza with toppings is a logical group.

Please be evidence-based, do not overclaim production readiness, and help me
think like a product-minded engineer building a credible zero-budget desktop POS.
```

---

## 2. One-Paragraph Product Description

Pizza Express NZ is a local-first Windows desktop POS and ordering system for a
pizza shop. It is built with C# WinForms on .NET Framework 4.8 and uses SQLite +
Dapper for local persistence. It supports pizza/cart building, checkout, promo
discounts, GST, receipts, order history, reporting, settings-backed prices, staff
PIN protection, payment-reference safety, rolling database backups, portable ZIP
releases, and a growing set of cart-state features. It is best described as a
serious prototype / strong portfolio project with real engineering maturity, not
yet production-grade small-business POS software.

---

## 3. Honest Current Status

### Verified Current State

- Current version: `v2.74.0`
- Current commit: `2d412897795c670367c3a7198049937d9e00e466`
- Short commit: `2d41289`
- Branch sync: `master == origin/master`
- Latest release tag: `v2.74.0`
- Build/Test CI run: `26994173879`, success
- Release CI run: `26994177571`, success
- Automated tests: `592/592`
- Coverage: `96.7%` line-rate on the `WindowsFormsApplication3` package
- Coverage gate: `75%`
- Release package: `PizzaExpress-2.74.0-portable.zip`
- Checksum sidecar: `PizzaExpress-2.74.0-portable.zip.sha256`

### Honest Tier

Best label today:

```text
Serious prototype / strong portfolio project moving toward early MVP credibility.
```

Do not call it:

- Full production POS
- Multi-terminal POS
- Cloud restaurant platform
- Payment processor
- Inventory system
- Kitchen display system
- Enterprise-grade retail stack

It is impressive for a zero-budget WinForms project because it has real tests,
CI, release packaging, migrations, backups, security hardening, receipts,
reports, and truthful documentation. It is still not production-grade because it
lacks live payment integration, multi-station sync, real staff roles, inventory,
audit-grade operations, installer polish, field validation with real operators,
and production support processes.

---

## 4. Product Scope

### In Scope Today

- Single-workstation Windows POS
- Local SQLite database
- Local settings and pricing
- Pizza order composition
- Cart review and editing actions
- Checkout and payment-reference capture
- Promo code discounting
- Receipt generation
- Order history
- Sales and end-of-day reporting
- Admin/settings screen
- Staff PIN trust boundary
- Daily and manual database backup/restore
- Portable ZIP distribution

### Out Of Scope Today

- Cloud sync
- Multi-register concurrency
- Kitchen Display System (KDS)
- Inventory / stock decrement
- Supplier management
- Refund/dispute workflows
- Tax filing workflow
- Real EFTPOS/card payment gateway
- Customer loyalty accounts
- Online ordering
- Mobile app
- Installer/MSI
- Role-based staff permissions beyond local PIN gates

---

## 5. Core User Personas

### Counter Operator

Needs:

- Fast item entry
- Clear cart
- Easy quantity edits
- Minimal mistakes under pressure
- Receipts and payment status

Current support:

- Tabbed order -> confirm -> payment flow
- Live totals
- Cart line increase/decrease/duplicate
- Cart line notes
- Keyboard shortcuts
- Receipt options

Remaining gaps:

- Edit full pizza after adding it
- Better touch-friendly layout
- Real-world operator testing
- Possible inline order modifiers for speed

### Store Owner / Manager

Needs:

- Price control
- Order history
- Sales reports
- End-of-day summary
- Backup/recovery
- Staff trust boundary

Current support:

- Settings-backed prices
- Reports
- History, search, sort, void/delete
- Staff PIN
- Backup/restore

Remaining gaps:

- Deeper audit trails
- Role-based permissions
- Installer and first-run polish
- Export/report review by actual shop owner

### Maintainer / Reviewer

Needs:

- Build/test instructions
- Clear architecture
- Safe migrations
- Honest docs
- CI/release evidence

Current support:

- README
- AGENTS.md
- CLAUDE.md
- PROJECT_HANDOFF.md
- CHANGELOG.md
- FIRST-RUN.md
- GitHub Actions
- Test suite

Remaining gaps:

- Some docs can drift after release unless updated immediately
- Form1 remains large
- Manual GUI testing still needed for visual flows

---

## 6. Product Capabilities By Area

### Order Composition

The product supports:

- Pizza sizes: Small, Medium, Large, Extra Large
- Crusts: Normal, Cheesy, Sausage
- Toppings
- Drinks
- Water
- Sides/dips
- Multi-pizza ordering
- Quantity changes
- Cart line duplication
- Cart line notes

Important implementation truth:

- The cart is currently line-oriented.
- A pizza with toppings is represented as a base pizza line plus sibling topping
  lines.
- This is acceptable for display and persistence today.
- It creates a real design problem for future "edit pizza with toppings" work.

### Cart Review

Current cart review features:

- `lvOrder` list view
- Stable `CartLine.Id` in `ListViewItem.Tag`
- Right-click line actions:
  - Increase quantity
  - Decrease quantity
  - Duplicate
  - Edit notes
  - Remove
- Right-click selects the row under cursor
- Notes render as indented sub-rows

Current cart model:

- `CartLine`
- `CartStateService`
- `ICartStateService`
- Stable GUID line IDs
- In-memory cart state
- Edit-session API exists but is not surfaced in UI

### Notes

Shipped in v2.74.0.

What notes support:

- Quick chips from `AppConfig.NoteChips`
- Free-text note
- Modal `LineNotesDialog`
- Canonical formatting through `NoteFormatter`
- Display as indented `lvOrder` sub-row
- Persisted in `OrderLines.Notes`
- Printed on receipt
- Displayed in order history detail

Current chip list:

- No onion
- Extra hot
- Light cheese
- Well done
- Cut in squares
- Allergy alert

Canonical note string:

```text
No onion, Extra hot - ring on arrival
```

Rules:

- Chips are joined with `, `
- Free text is appended after ` - `
- Separator is ASCII hyphen with spaces, not an em dash
- Empty notes produce no row/line
- Notes do not affect price

### Checkout

Checkout supports:

- Customer details
- Payment method selection
- Cash amount paid / change calculation
- Non-cash reference capture
- Promo code application
- Payment validation
- Order submission
- Receipt generation
- Persistence

Payment methods are reference-based only. The app does not process real card
transactions.

### Money Calculation

Canonical V4 money truth is implemented:

```text
subtotal -> discount -> net -> GST -> total
```

Important services/models:

- `MoneyTruthService`
- `OrderTotals`
- `Order`
- `PromoEngine`
- `CheckoutWorkflowService`
- `OrderConfirmationService`
- `LiveTotalService`
- `ReceiptWriter`

Important rule:

- Discounts apply before GST.
- GST is calculated on net amount after discount.
- Money rounding uses the canonical money service.

### Promo Codes

Known promo codes:

- `PIZZA10`
- `PIZZA20`
- `FREESHIP`

Promo logic operates on pre-tax subtotal after the Phase 0/Phase 1 money fixes.

### Receipts

Receipt behavior:

- Receipt text is generated by `ReceiptWriter`
- Receipt options dialog supports save/copy/print/skip
- Notes print as indented lines under items
- Payment reference is printed when present
- Canonical money line order is:
  - Subtotal
  - Discount, when present
  - Net, when discount present
  - GST
  - Total

### Order History

Order history supports:

- Loading persisted orders
- Search/filter/sort
- View details
- Void order
- Delete order
- CSV export
- Notes in order detail

Voided orders are excluded from summary revenue where appropriate.

### Reporting

Reporting includes:

- Sales report
- End-of-day report
- Payment split
- Top items
- CSV/text export builders

Reports are covered by tests around pure content builders where UI dialogs would
be brittle in headless CI.

### Settings

Settings support:

- Pricing updates
- Delivery settings
- PIN setup/update
- Backup/restore controls
- DB size display

Prices feed into services such as `CartService` and live totals.

### Backup / Restore

Backup behavior:

- Daily rolling auto-backup
- Keeps recent backups
- Manual backup
- Restore with safety copy
- View auto-backups

Local data path:

```text
%APPDATA%\PizzaExpress
```

---

## 7. Architecture Map

### Main Application

```text
WindowsFormsApplication3/
  Form1.cs
  OrderHistoryForm.cs
  Forms/
  Services/
  Models/
  Infrastructure/
  Config/
```

### Main Form

`WindowsFormsApplication3/Form1.cs`

Responsibilities still in Form1:

- Main WinForms UI
- Reading controls
- Orchestrating order flow
- Calling services
- Refreshing `lvOrder`
- Handling context-menu actions
- Opening secondary dialogs

Important direction:

- Keep reducing high-risk logic in Form1.
- Do not rewrite the UI blindly.
- Extract business rules into services when they become testable seams.

### Forms

`WindowsFormsApplication3/Forms/`

Important forms:

- `LineNotesDialog`
- `ReceiptOptionsDialog`
- `SettingsForm`
- `PinLoginForm`
- `SalesReportForm`
- `EndOfDayForm`

`OrderHistoryForm.cs` sits at the root of the project rather than under `Forms/`.

### Services

Important service classes:

- `MoneyTruthService`
- `CartStateService`
- `CartService`
- `CheckoutWorkflowService`
- `OrderConfirmationService`
- `LiveTotalService`
- `OrderSubmissionService`
- `OrderRepository`
- `OrderValidator`
- `PromoEngine`
- `ReceiptWriter`
- `PaymentReferenceHelper`
- `PinSecurity`
- `StaffAuthSession`
- `NoteFormatter`

### Infrastructure

Important infrastructure:

- `DatabaseMigrator`
- `DatabaseBackupService`

### Models

Important models:

- `Order`
- `OrderItem`
- `OrderRecord`
- `OrderLineRecord`
- `Customer`
- `CartLine`
- `CartEditSession`
- `OrderTotals`
- `PizzaSize`
- `CrustType`

---

## 8. Data Flow

### Order Flow

```text
Operator UI
  -> Form1 reads controls
  -> CartStateService stores cart lines
  -> Form1 renders lvOrder from CartState
  -> OrderConfirmationService validates/totals review
  -> CheckoutWorkflowService handles customer/payment/promo/order assembly
  -> OrderSubmissionService saves order + builds receipt
  -> OrderRepository persists OrderRecord + OrderLineRecord
  -> SQLite stores Orders + OrderLines
```

### Notes Flow

```text
LineNotesDialog
  -> selected chips + free text
  -> Form1.ApplyLineNotes
  -> CartStateService.SetNoteChips + SetFreeTextNote
  -> CartLine.NoteChips / FreeTextNote
  -> NoteFormatter.Format
  -> lvOrder note sub-row
  -> OrderItem.Notes
  -> ReceiptWriter note line
  -> OrderLineRecord.Notes
  -> OrderLines.Notes
  -> OrderHistoryForm detail text
```

### Money Flow

```text
Cart lines / order items
  -> subtotal
  -> promo discount
  -> net
  -> GST on net
  -> total
  -> payment/change
  -> receipt
  -> persisted order
  -> history/reporting
```

---

## 9. Database

Core SQLite tables:

- `Orders`
- `OrderLines`
- `Settings`
- `SchemaHistory`

Known migrations:

- `0001_AddSettingsTable`
- `0002_AddOrderStatusAndPin`
- `0003_AddOrderDiscountFields`
- `0004_AddPaymentReference`
- `0005_AddOrderLineNotes`

Important DB safety rules:

- Migrations must be idempotent.
- Baseline table creation must match latest schema.
- Existing DBs must upgrade safely.
- Order saves must replace lines rather than duplicate lines.
- Multi-table writes should use transactions.
- Legacy null values should load safely.

---

## 10. Security And Trust

Current trust features:

- Local-only app, no cloud account
- No full card storage
- Non-cash payment references are masked/normalized
- Staff PIN uses PBKDF2
- Legacy plaintext PINs can upgrade
- Lockout/throttling exists for repeated PIN failures
- Sensitive actions use staff re-auth/recent-auth where implemented
- Local backups reduce data-loss risk

Limitations:

- No real role model
- No per-staff audit identity
- No encrypted database at rest
- No live payment gateway
- No cloud user authentication
- Local machine trust is assumed

Good framing:

```text
This is a local desktop trust model, not a hardened multi-user security platform.
```

---

## 11. Testing And Quality

Current verified quality:

- 592 automated tests
- 96.7% line-rate coverage on the production package
- Coverage gate at 75%
- GitHub Actions Build/Test workflow
- GitHub Actions Release workflow
- Portable package smoke test
- SHA256 sidecar verification

Test stack:

- MSTest
- NSubstitute
- WinForms STA smoke helpers
- `Run-Tests.ps1`
- `dotnet-coverage`
- `vstest.console.exe`

Testing lessons:

- Do not rely on `Clipboard.SetText()` in headless CI.
- Avoid brittle real-mouse UI tests when reflection/internal seams can test the
  behavior more reliably.
- Use full `Run-Tests.ps1` before claiming release readiness.
- `Run-Tests.ps1` runs tests; do not assume it replaces every build step.
- Use PowerShell correctly; do not assume `pwsh` exists in all local contexts.

---

## 12. CI And Release

CI workflows:

- `build-and-test.yml`
- `release.yml`

Release flow:

```text
Commit release prep
Create annotated tag
Push master
Push tag
Release workflow builds package
Release workflow smoke-tests package
GitHub Release gets ZIP + sha256 assets
```

Current published release:

```text
v2.74.0
```

Release artifact:

```text
PizzaExpress-2.74.0-portable.zip
PizzaExpress-2.74.0-portable.zip.sha256
```

Known historical CI caveat:

- Some older runs showed red because artifact storage quota failed upload steps.
- For current v2.74.0, both Build/Test and Release were green end to end.
- Always inspect logs rather than trusting badges alone.

---

## 13. UX Reality

The app is currently a classic WinForms desktop app, not a modern web/mobile UI.

Strengths:

- Familiar desktop controls
- Clear staged workflow
- Fast local performance
- Keyboard shortcuts
- Context-menu cart actions
- Modal dialogs for focused tasks
- Order history and reports

Weaknesses:

- Form1 remains large
- Layout is not a premium touch-first POS design
- Full assistive-tech testing has not been done
- Edit-pizza workflow is not surfaced yet
- Some workflows still require manual visual verification

Good UX direction:

- Improve operator speed without destabilizing the stack.
- Use modal dialogs for bounded edits.
- Use services for business logic.
- Keep list rows readable.
- Avoid cramming too many columns into narrow WinForms list views.

---

## 14. Roadmap Context

### Completed Recent Phases

Phase 0:

- MoneyTruthService
- Canonical money calculation

Phase 1:

- Promo and receipt money chain alignment

Phase 2:

- Form1 wired to CartStateService

Phase 3A:

- lvOrder right-click quantity steppers
- Duplicate line

Phase 3B-1:

- Cart line notes, end to end

### Next Natural Phase

Phase 3B-2:

```text
Edit pizza size/crust/toppings/qty with live price difference.
```

Core design problem:

```text
The cart currently models a pizza as a base line plus sibling topping lines.
The edit-session API is line-scoped. Editing "a pizza" needs either an explicit
pizza group abstraction or careful UI-side sibling reconciliation.
```

This should not be coded without a design pass.

---

## 15. Major Future Ideas

### Product Ideas

- Edit pizza dialog with live price difference
- Pizza group model
- Draft order autosave/recovery
- Void audit table
- Kitchen display view
- Better installer
- Touch-optimized order screen
- Shift close / cash drawer reconciliation
- Better reporting dashboard
- Customer phone lookup
- Loyalty notes
- Export/import settings
- Training/demo mode

### Engineering Ideas

- Continue shrinking Form1
- Extract pizza builder/view model
- Add explicit pizza group domain object
- Harden migration tests
- Add accessibility review pass
- Add screenshot-based manual QA checklist
- Improve release notes automation
- Add installer pipeline only if it stays free and simple

### Business Ideas

- Position as a local-first small-shop POS demo
- Use as a portfolio case study
- Build an "operator workflow" video
- Create before/after architecture diagrams
- Write a technical blog post about evolving a WinForms app responsibly
- Package as a teaching repo for incremental refactoring

---

## 16. What Strong Products Still Do Better

Serious POS/order-management products usually have:

- Multi-terminal coordination
- User accounts and staff roles
- Payment terminal integration
- Inventory
- Refunds and adjustments
- Tax and accounting exports
- Kitchen display
- Offline/online sync
- Installer/auto-update
- Hardware integrations
- Field-tested operator UX
- Support procedures

Pizza Express NZ does not have these yet. It should not pretend otherwise.

---

## 17. Interview / Portfolio Framing

Strong framing:

```text
I took a C# WinForms pizza-ordering app and evolved it into a serious local-first
POS prototype with SQLite persistence, idempotent migrations, receipt/reporting
flows, staff PIN hardening, backup/restore, GitHub Actions release packaging,
592 tests, package-level coverage gating, and a disciplined incremental
architecture. I focused on truth, reliability, testability, and zero-budget
production-style practices rather than rewriting it into a fashionable stack.
```

Avoid saying:

- "It is production-ready."
- "It is a full restaurant operating system."
- "It processes payments."
- "It supports multiple registers."
- "It has inventory."

Good interviewer talking points:

- Why not rewrite?
- How money calculation was centralized
- How migrations became safe
- How release packaging was fixed
- How flaky WinForms tests were stabilized
- How cart state was separated from UI
- How notes were carried end to end
- How docs were kept truthful

---

## 18. Suggested ChatGPT Prompts

### Product Strategy Prompt

```text
Given the Pizza Express NZ product brief, propose the next 5 product increments
that would most improve early MVP credibility without adding paid services,
cloud dependencies, or a stack rewrite. Rank by user value, engineering risk,
and testability.
```

### UX Design Prompt

```text
Design the Phase 3B-2 edit-pizza workflow for this WinForms POS. The current
cart represents a pizza as a base line plus sibling topping lines, while the
edit-session API is line-scoped. Compare an explicit pizza-group model versus
UI-side sibling reconciliation. Recommend one approach and explain the migration
path.
```

### Architecture Review Prompt

```text
Review the architecture described in this product brief as if you are a
principal engineer. Identify the top 10 remaining architecture risks, but only
recommend changes that are incremental, testable, and compatible with C#
WinForms/.NET Framework 4.8.
```

### Portfolio Story Prompt

```text
Turn this project into a compelling portfolio case study for a software
engineering interview. Emphasize engineering judgment, incremental refactoring,
testing, release readiness, and honest product limitations.
```

### QA Prompt

```text
Create a manual QA checklist for Pizza Express NZ v2.74.0. Focus on the
operator-critical flows: pizza ordering, quantity edits, duplicate, cart notes,
promo, payment, receipt, order history, reporting, settings, backup/restore,
and migration safety.
```

### Release Readiness Prompt

```text
Assess whether Pizza Express NZ is ready to be called an early MVP. Separate
what is directly supported by code/tests/release workflows from what remains
unknown or manually verified.
```

---

## 19. Agent Instructions For Future Work

If another AI agent works on this repo:

1. Read `PROJECT_HANDOFF.md`, `AGENTS.md`, `CLAUDE.md`, and this file.
2. Verify current git state before making claims.
3. Do not trust stale docs over code/tests/workflows.
4. Do not rewrite the stack.
5. Do not add paid services.
6. Do not store full payment card data.
7. Keep migrations backward-safe.
8. Add regression tests for behavior changes.
9. Use `Run-Tests.ps1`.
10. Keep docs synchronized after release.

If working on Phase 3B-2, start with design, not code.

---

## 20. Current Open Manual Verification

The automated tests cover the data path for v2.74.0 cart line notes. The
remaining user-owned visual check is:

1. Open app.
2. Add an order line.
3. Right-click the line.
4. Choose `Edit notes...`.
5. Toggle chips and enter free text.
6. Confirm indented note sub-row appears in `lvOrder`.
7. Submit order.
8. Confirm receipt shows note line under item.
9. Open Order History.
10. View Details.
11. Confirm note line appears there too.

If this manual check fails, patch as `v2.74.1`.

---

## 21. The Single Most Important Next Design Question

For Phase 3B-2:

```text
Should the product introduce an explicit pizza group model, or should the UI
keep reconciling a base pizza line plus sibling topping lines when editing a
pizza?
```

Recommendation direction:

- If edit-pizza should become serious and maintainable, prefer designing an
  explicit pizza group concept.
- If the goal is the smallest patch, UI-side reconciliation may be faster but
  risks spreading grouping logic through Form1.

Do not decide this casually. It is the next architecture fork.

---

## 22. Short Summary For Humans

Pizza Express NZ is a disciplined, zero-budget C# WinForms POS prototype that
has grown far beyond a class assignment. It has real local persistence, safe
migrations, canonical money handling, reports, receipts, backups, PIN hardening,
release packaging, high test coverage, and truthful docs. Its biggest remaining
product gap is not "more tests" but deeper operator UX and a cleaner domain model
for editing composed pizza lines. The project is credible as a strong portfolio
piece and serious local-first MVP candidate, but it should not be marketed as
production-grade restaurant software yet.
