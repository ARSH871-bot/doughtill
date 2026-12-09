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
- US-31 ordering multiple different pizzas is implemented through `btnAddPizzaToCart`, which adds straight into the cart (`_stagedPizzas` was removed in v2.79.0).
- Non-cash checkout uses a reference/promo field only. Do not add full card-number storage.
- Runtime settings affect pizza, topping, canned drink, water, side, and delivery pricing/behavior.
- Staff PINs are PBKDF2-protected; legacy plaintext PINs upgrade on successful login; recent staff auth is reused for Settings and history void; "Remove Order" always re-asks the PIN (`TimeSpan.Zero`).
- v2.80.0 owner trust: `OrderStatuses` (Active/Voided/Removed); `IOrderRepository.VoidOrder(id, reason)` / `RemoveOrder(id, reason)` stamp `Orders.StatusReason`/`StatusChangedAt` (migration 0006); no UI path calls `Delete`; `Search(..., includeRemoved)` hides Removed by default; `OrderHistoryForm.ReasonPrompt` is the test seam for `ReasonDialog`. `ShopDetails.FromSettings` (ShopName/ShopAddress/ShopPhone/GstNumber) heads every receipt via `ReceiptWriter(ShopDetails)`; `ReceiptWriter.BuildReprint(OrderRecord)` + History "Reprint Receipt"; `ReceiptPrinter` holds print/save/copy/guard. `DatabaseBackupService.GetBackupStatus` -> `BackupStatus` drives the Settings status line and `Form1._backupWarningLabel` (only when `dataDirectory` is passed; tests pass none).
- CSV/print export content builders are extracted as `internal static` methods and covered by unit tests.
- `Form1` has an `internal` constructor overload with `showReceiptDialogs = false` used by smoke tests.
- `WinFormsTestHelper` has `DialogAutoCloser` (title-fragment + IDOK/IDYES/WM_CLOSE; also `respondNo: true` overload sending IDNO for YesNo dialogs) and `DialogButtonClicker` (finds child button by text, sends BM_CLICK) for modal-dialog testing.
- `Clipboard.SetText()` is unreliable in headless CI; never write tests that depend on it succeeding.
- `CheckoutWorkflowService` owns customer assembly, promo application, standard payment processing, order assembly, order-record assembly, and delivery-minutes resolution. `Form1` only reads controls and calls this service.
- `ICheckoutWorkflowService` + `CheckoutWorkflowService` live in `Services/`; tested via `CheckoutWorkflowServiceTests.cs`.
- `ICartStateService`/`CartStateService` is the cart backend; `Form1` drives the cart through it (Confirm rebuilds CartState, renders `lvOrder` from it with `CartLine.Id` in `lvi.Tag`, Remove/Clear/Submit/status bar all go through CartState). Phase 3A surfaced quantity steppers (Increment/Decrement, Decrease greyed at qty 1) and DuplicateLine as `lvOrder` right-click items; right-click selects the row under the cursor via a `MouseDown` handler. Phase 3B-1 surfaced cart line notes: a right-click "Edit notes..." item opens `LineNotesDialog` (chips from `AppConfig.NoteChips` + free text), applied via `SetNoteChips`/`SetFreeTextNote`; notes render as an indented `lvOrder` sub-row, print on the receipt, and persist to history via the `OrderLines.Notes` column (migration 0005). `NoteFormatter` is the single canonical "chips - free text" formatter. Phase 3B-2a added an in-memory `CartLine.GroupId` pizza-group seam: cart duplicate/quantity/remove now act on the whole pizza group (base + topping siblings) via `CartStateService` group ops (`RemoveGroup`/`DuplicateGroup`/`IncrementGroup`/`DecrementGroup`) + `...LineOrGroup` dispatch + `CanDecrementLineOrGroup`; `Form1` stays thin (assigns GroupId, calls dispatch, queries grey-out). GroupId is in-memory only (never persisted). v2.76.0 (Phase 3B-2a topping pricing) made toppings scale with pizza quantity: topping `CartLine.Quantity` = pizza quantity, `IncrementGroup`/`DecrementGroup` keep base + toppings synchronized, and the public primitives (`Increment`/`Decrement`/`DuplicateLine`/`RemoveLine`) route to group ops when a line has a `GroupId` (so `...LineOrGroup` are now thin aliases and the primitives are not footguns). Money flows through `OrderItem.TotalPrice`; `MoneyTruthService` unchanged. Edit-session / edit-pizza UI (BeginEdit/SaveEdit) is still not surfaced -- deferred to Phase 3B-2b. Wiring tested via `Form1CartWiringTests.cs` (STA smoke tests).
- Portable release package includes a SHA256 sidecar and is published automatically on tag push.
- v2.77.0 stability pass: checkout money comes only from `CartStateService.GetTotals` (Review boxes are display-only; Review-tab edits call `OnReviewCartEdited` which re-totals and resets the validated payment; Submit re-checks `_validatedTotalDue`). A failed save shows "Order Not Saved" and produces no receipt. `OrderRecordMapper` is the single Order -> OrderRecord mapping with collision-safe IDs (`IOrderRepository.Exists`); receipts print the Order ID. `OrderSummary.TotalGst` (summed stored Tax) drives report GST. `CsvText` formats all CSV cells. Restore rejects non-SQLite files; `Program.InitializeDataStore` turns an unreadable DB into a recovery message.

## Current Verified Handoff

- Published: `v2.78.0` Phase 3B-2b edit pizza (owner-approved; PR #51 CI `46353287189`, master `f291d22` build `46354022268`, Release `46354031271` all green; 683/683 tests, coverage 96.5% vs 75% gate; assets published 2026-11-30). Previous: `v2.77.0` stability pass (PR #45, Release `46345682502`). Future commit/push/tag stay owner-gated. Design: `docs/superpowers/specs/2026-11-30-phase-3b-2b-edit-pizza-design.md`; plan: `docs/superpowers/plans/2026-11-30-v2.78-edit-pizza.md`.
- v2.78.0: "Edit pizza..." (right-click or double-click a pizza row) opens `EditPizzaDialog`; `Form1.ApplyPizzaEdit` builds lines with `PizzaGroupBuilder` and calls `CartStateService.ReplaceGroup` then `OnReviewCartEdited`. Pizza base lines carry `Size`/`Crust`/`Toppings` (`PizzaChoice`); topping names come from `AppConfig.Toppings`.
- Published: `v2.79.0` "cart is the source of truth" (owner-approved; PR #53 CI `46401302937`, master `f5cfa05` build `46402229457`, Release `46402248329` all green; 697/697, 96.6%; assets published 2026-11-30).
- Published: `v2.80.0` owner trust (owner-approved; PR #54 CI `47804757602`, master `587743b` build `47806489710`, Release `47806506352` all green; 726/726, 96.3%; assets published 2026-12-07).
- Published: `v2.81.0` end-of-day cash-up (owner-approved; PR #55 CI `48209718380` green, fast-forwarded to master `2fb49f9`, master build `48211670288`, tag `v2.81.0` Release `48211674807` all green; 747/747, 96.5%; assets published 2026-12-09).
- Published: `v2.82.0` screen fit (owner-approved; PR #56 stacked on #55, CI `48209724270` green, fast-forwarded to master `5f986bb`, master build `48211728506`, tag `v2.82.0` Release `48211733097` all green, marked Latest; 867/867 Debug + Release, 96.6% vs 75% gate; `PizzaExpress-2.82.0-portable.zip` + `.sha256` published 2026-12-09). v2.82.0 is display only: responsive layout in `Form1.Layout.cs` (pinned action bar per tab, owner toolbar in the header, `ScaleToDpi`), System DPI aware (`app.manifest`, `AutoScaleMode.Dpi`), secondary windows derive from `Forms/ScaledForm`; guarded by `LayoutFitTests`/`DpiAwarenessTests`/`SecondaryWindowFitTests`/`UxPolishTests` (never run two WinForms test processes at once; `PE_SCREENSHOT_DIR` writes PNGs). Design: `docs/superpowers/specs/2026-12-08-screen-fit-design.md`. v2.81.0 detail: Promo codes are a discount (`txtPromoCode`/`btnApplyPromo`/`lblPromoStatus` on the checkout tab, `_appliedPromoCode` survives cart edits); "Promo Card" is no longer a payment method; promos >= `AppConfig.ManagerApprovalDiscountRate` (0.50) re-ask the PIN; `EndOfDayForm(repo, day, settings, cashUps)` cash-up panel + `CashUpRepository` (migration 0007, Settings `CashFloat`); `IOrderRepository.GetStatusSummary`/`GetDiscountBreakdown` feed the voids/discounts summary and Z-report. Design: `docs/superpowers/specs/2026-12-07-cash-up-design.md`.
- v2.79.0 detail: `_stagedPizzas` is gone: "Add Pizza to Cart" adds straight to `_cartState`; Confirm validates cart + new selections, then appends (`AddLine` for pizzas, `AddOrMergeLine` for drinks/sides) and calls `ResetOrderTabSelections()` + `OnReviewCartEdited()`. `_pizzaPending` (true on a brand-new order or any pizza-control change; false after add/Confirm) decides whether the on-screen pizza is added. Design: `docs/superpowers/specs/2026-11-30-cart-is-truth-design.md`.
- Local toolchain on this PC: no Visual Studio; per-user .NET SDK 9.0.321 at `%LOCALAPPDATA%\Microsoft\dotnet` (set `DOTNET_ROOT` + prepend to `PATH`); vstest from the Microsoft.TestPlatform package at `%LOCALAPPDATA%\PizzaExpressDevTools\testplatform` via `Run-Tests.ps1 -VsTestPath` or `VSTEST_CONSOLE_PATH`.
- `v2.44.0` failed because clipboard-dependent receipt-dialog smoke coverage timed out in headless CI. Do not reintroduce clipboard-dependent smoke tests.
- Coverage plateau reached: remaining uncovered code is Main() entry point, SaveFileDialog/OpenFileDialog blocks, print preview code, and auto-generated Settings class - all legitimately untestable in headless CI.
- Next task: draft/crash recovery or first-time setup, the P2 small-screen backlog (drink quantity boxes, 44 px touch targets, always-visible order summary, PerMonitorV2, contrast pass), and the owner's simulated shop day.
- Lesson: never call `form.Show()` + `PerformClick()` on buttons in `OrderHistoryForm` in a test that doesn't need the window visible - use reflection to invoke private methods directly.
- Lesson: after restoring a file with `Copy-Item`, touch it before rebuilding; MSBuild skips compiling a file whose timestamp is older than the last build output.

## Validation Commands

Preferred:

```powershell
dotnet restore WindowsFormsApplication3.sln
dotnet build WindowsFormsApplication3.sln --configuration Debug
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 867 tests passing. Coverage gate: 75% line-rate on WindowsFormsApplication3 (currently 96.6%). `.\scripts\Validate-Release.ps1` runs the whole validation (builds, tests, coverage, package smoke, screenshots) in one go with per-step logs.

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

Meaningful next areas (see `PROJECT_HANDOFF.md` Next Best Work):

- Owner's manual GUI check of the v2.74-v2.82 flows (see `PROJECT_HANDOFF.md` Next Best Work item 1).
- Draft/crash recovery, first-time setup, keyboard-only/accessibility pass.
- Simulated operator day (strategy doc section 14.3) before any early-MVP claim.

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
