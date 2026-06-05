# CLAUDE.md

Claude Code handoff for this repository.

## Read First

- Start with `AGENTS.md` for the full repo operating rules.
- Read `PROJECT_HANDOFF.md` before making claims about current CI/release status.
- Read `docs/LIFETIME_PRODUCT_STRATEGY.md` before making roadmap, architecture,
  product, V4, or "what next" decisions. It is the canonical lifetime strategy.
- This file is a short Claude-focused summary of the current architecture, the latest high-value changes, and the safest next steps.

## Project Summary

- Project: Pizza Express NZ POS / ordering system
- Stack: C# WinForms on .NET Framework 4.8
- Persistence: SQLite + Dapper
- Tests: MSTest + NSubstitute
- Coverage: `dotnet-coverage collect` wrapping `vstest.console.exe`
- Constraints: zero-budget, no paid tools/services, no blind rewrites

## Architecture

- `WindowsFormsApplication3/Form1.cs`
  Main POS workflow and UI orchestration.
- `WindowsFormsApplication3/Forms/`
  Secondary UI: settings, order history, sales report, end-of-day, PIN login.
- `WindowsFormsApplication3/Services/`
  Business logic, pricing, validation, receipts, repositories.
- `WindowsFormsApplication3/Models/`
  Domain and persistence models.
- `WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs`
  SQLite bootstrap + idempotent schema migrations.

## Important Current Truths

- US-30 pizza quantity selection is implemented.
- US-31 ordering multiple different pizzas is implemented through `_stagedPizzas` and `btnAddPizzaToCart`.
- Non-cash checkout uses a reference/promo field only. Do not add full card-number storage.
- Runtime settings affect pizza, topping, canned drink, water, side, and delivery pricing/behavior.
- Staff PINs are PBKDF2-protected; legacy plaintext PINs upgrade on successful login; recent staff auth is reused for Settings plus history void/delete actions.
- CSV/print export content builders are extracted as `internal static` methods and covered by unit tests.
- `Form1` has an `internal` constructor overload with `showReceiptDialogs = false` used by smoke tests.
- `WinFormsTestHelper` has `DialogAutoCloser` (title-fragment + IDOK/IDYES/WM_CLOSE; also `respondNo: true` overload sending IDNO for YesNo dialogs) and `DialogButtonClicker` (finds child button by text, sends BM_CLICK) for modal-dialog testing.
- `Clipboard.SetText()` is unreliable in headless CI; never write tests that depend on it succeeding.
- `CheckoutWorkflowService` owns customer assembly, promo application, standard payment processing, order assembly, order-record assembly, and delivery-minutes resolution. `Form1` only reads controls and calls this service.
- `ICheckoutWorkflowService` + `CheckoutWorkflowService` live in `Services/`; tested via `CheckoutWorkflowServiceTests.cs` (16 tests).
- `ICartStateService`/`CartStateService` is the cart backend; `Form1` drives the cart through it (Confirm rebuilds CartState, renders `lvOrder` from it with `CartLine.Id` in `lvi.Tag`, Remove/Clear/Submit/status bar all go through CartState). Phase 3A surfaced quantity steppers (Increment/Decrement, Decrease greyed at qty 1) and DuplicateLine as `lvOrder` right-click items; right-click selects the row under the cursor via a `MouseDown` handler. Phase 3B-1 surfaced cart line notes: a right-click "Edit notes..." item opens `LineNotesDialog` (chips from `AppConfig.NoteChips` + free text), applied via `SetNoteChips`/`SetFreeTextNote`; notes render as an indented `lvOrder` sub-row, print on the receipt, and persist to history via the `OrderLines.Notes` column (migration 0005). `NoteFormatter` is the single canonical "chips - free text" formatter. Phase 3B-2a added an in-memory `CartLine.GroupId` pizza-group seam: cart duplicate/quantity/remove now act on the whole pizza group (base + topping siblings) via `CartStateService` group ops (`RemoveGroup`/`DuplicateGroup`/`IncrementGroup`/`DecrementGroup`) + `...LineOrGroup` dispatch + `CanDecrementLineOrGroup`; `Form1` stays thin (assigns GroupId, calls dispatch, queries grey-out). GroupId is in-memory only (never persisted). v2.76.0 (Phase 3B-2a topping pricing) made toppings scale with pizza quantity: topping `CartLine.Quantity` = pizza quantity, `IncrementGroup`/`DecrementGroup` keep base + toppings synchronized, and the public primitives (`Increment`/`Decrement`/`DuplicateLine`/`RemoveLine`) route to group ops when a line has a `GroupId` (so `...LineOrGroup` are now thin aliases and the primitives are not footguns). Money flows through `OrderItem.TotalPrice`; `MoneyTruthService` unchanged. Edit-session / edit-pizza UI (BeginEdit/SaveEdit) is still not surfaced -- deferred to Phase 3B-2b. Wiring tested via `Form1CartWiringTests.cs` (14 STA smoke tests).
- Portable release package includes a SHA256 sidecar and is published automatically on tag push.

## Current Verified Handoff

- Current working version: `v2.76.0` (Phase 3B-2a topping pricing: toppings scale with pizza quantity, money-correct end to end). Validated locally (Release 611/611, coverage 96.7% on WindowsFormsApplication3, portable package smoke passed); committed to local master, NOT yet pushed -- the push to master + tag v2.76.0 is user-gated. Implementation commits `96dadd2`..`ae5461a` (plus quantity smoke `05462cc`); spec/plan under `docs/superpowers/`.
- Previous published version: `v2.75.0` (Phase 3B-2a: in-memory pizza-group seam), published at `9703b41`; Build/Test run `27013631143` + Release run `27013631964` green; assets published.
- Quality evidence (v2.76.0, local): 611/611 tests passing; coverage 96.7% line-rate on the WindowsFormsApplication3 package against the 75% threshold; portable package smoke passed.
- `v2.44.0` failed because clipboard-dependent receipt-dialog smoke coverage timed out in headless CI. Do not reintroduce clipboard-dependent smoke tests.
- Coverage plateau reached: remaining uncovered code is Main() entry point, SaveFileDialog/OpenFileDialog blocks, print preview code, and auto-generated Settings class - all legitimately untestable in headless CI.
- Next task: Phase 3B-2 should begin with a read-only PizzaGroup/GroupId design pass. Do not code the edit-pizza UI until the base-line-plus-sibling-toppings model is resolved.
- Lesson: never call `form.Show()` + `PerformClick()` on buttons in `OrderHistoryForm` in a test that doesn't need the window visible - use reflection to invoke private methods directly.

## Validation Commands

Preferred:

```powershell
dotnet restore WindowsFormsApplication3.sln
dotnet build WindowsFormsApplication3.sln --configuration Debug
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 611 tests passing. Coverage gate: 75% line-rate on WindowsFormsApplication3 (currently 96.7%).

Coverage validation:

```powershell
dotnet tool install --global dotnet-coverage
.\scripts\Run-Tests.ps1 -Configuration Debug -ResultsDirectory ".\TestResults" -LogFileName "results.trx" -CollectCoverage -CoverageOutput ".\TestResults\coverage.xml"
.\scripts\Check-Coverage.ps1 -CoverageXml ".\TestResults\coverage.xml" -PackageFilter "WindowsFormsApplication3" -MinLineRate 0.75
```

Release validation:

```powershell
dotnet build WindowsFormsApplication3.sln --configuration Release --no-restore -v minimal
.\scripts\Run-Tests.ps1 -Configuration Release
.\scripts\Package-PortableRelease.ps1 -Configuration Release
.\scripts\Test-PortablePackage.ps1 -PackagePath .\artifacts\PizzaExpress-*-portable.zip
```

## Next Best Improvements

Meaningful next areas:

- Complete the user-owned manual GUI check for v2.74 notes: right-click `Edit notes...`, chip/free-text editing, indented `lvOrder` sub-row, receipt note line, and Order History detail note.
- Start Phase 3B-2 with a read-only design pass for PizzaGroup/GroupId, because the cart currently represents one pizza as a base line plus sibling topping lines.
- Continue shrinking `Form1.cs` only where it reduces real product risk or makes Phase 3B-2 easier.
- Improve install experience beyond the portable ZIP when user-facing distribution becomes the priority.

## Guardrails For Future Claude Sessions

- Do not rewrite the stack.
- Keep business logic moving out of UI code, not the reverse.
- Keep docs, tests, issues, and behavior synchronized.
- Any pricing, promo, persistence, or reporting change must be validated end to end:
  - live total
  - order review
  - receipt
  - persisted history
  - reporting/summary
- Do not add non-ASCII characters to PowerShell scripts or YAML files.
- Do not include Co-Authored-By trailers in git commit messages.
