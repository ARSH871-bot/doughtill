# AGENTS.md

## Purpose

Repository guidance for humans and coding agents working on Pizza Express NZ.

If account/session context is lost, read `PROJECT_HANDOFF.md` first for current
verified repo/CI/release state, then read `docs/LIFETIME_PRODUCT_STRATEGY.md` before
making roadmap, architecture, product, or "what next" decisions.

This project is a production-style, zero-budget, Windows-only desktop POS built with:

- C# WinForms on .NET Framework 4.8
- SQLite + Dapper for persistence
- MSTest + NSubstitute for tests
- `dotnet-coverage collect` wrapping `vstest.console.exe` for .NET Framework coverage
- GitHub Actions free-tier workflows only

Do not rewrite the stack. Prefer incremental improvements that preserve existing behavior unless fixing a bug or reconciling a documented inconsistency.

## Architecture Overview

- `WindowsFormsApplication3/Form1.cs`
  Main POS workflow UI. Keep orchestration here, but move business rules into services when logic becomes reusable or hard to test.
- `WindowsFormsApplication3/Forms/`
  Secondary UI surfaces: settings, order history, sales report, end-of-day, PIN login.
- `WindowsFormsApplication3/Services/`
  Business logic and infrastructure-facing services. This is the default home for pricing rules, promo logic, validation, receipts, and repository behavior.
- `WindowsFormsApplication3/Models/`
  Domain/data-transfer models used across UI and services.
- `WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs`
  SQLite schema bootstrap + idempotent migrations. Safe on first launch and on repeat runs.
- `PizzaExpress.Tests/Tests/`
  Regression suite. Add tests for every bug fix or business-rule change.

## Non-Negotiable Constraints

- Free tools only. No paid APIs, hosted services, monitoring, scanners, or CI add-ons.
- No blind rewrites or stack swaps.
- Preserve local-data compatibility where practical.
- Keep changes reviewable and incremental.
- If docs, tests, issues, and runtime behavior disagree, fix the mismatch.

## Coding Standards

- Prefer small service-oriented refactors over moving more logic into WinForms event handlers.
- Keep SQL parameterized. Do not build SQL from user input.
- Keep SQLite operations transactional when multiple tables must stay in sync.
- Enable or preserve foreign-key safety when opening SQLite connections.
- Use `AppConfig` as the fallback source of truth for default values, with settings overrides where the product already supports runtime configuration.
- Avoid hardcoded claims in UI/docs that are likely to drift, especially exact test counts.
- Add XML docs for new public members when they materially help maintainability.

## Validation Commands

Run from the repository root.

Preferred local flow:

```powershell
dotnet restore WindowsFormsApplication3.sln
dotnet build WindowsFormsApplication3.sln --configuration Debug
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Coverage validation used by CI:

```powershell
dotnet tool install --global dotnet-coverage
.\scripts\Run-Tests.ps1 -Configuration Debug -ResultsDirectory ".\TestResults" -LogFileName "results.trx" -CollectCoverage -CoverageOutput ".\TestResults\coverage.xml"
.\scripts\Check-Coverage.ps1 -CoverageXml ".\TestResults\coverage.xml" -PackageFilter "WindowsFormsApplication3" -MinLineRate 0.75
```

Constrained/offline fallback used in this repo when restore is unavailable:

```powershell
dotnet build WindowsFormsApplication3\WindowsFormsApplication3.csproj --no-restore --configuration Debug -v minimal
dotnet build PizzaExpress.Tests\PizzaExpress.Tests.csproj --no-restore --configuration Debug -v minimal
.\scripts\Run-Tests.ps1 -Configuration Debug -ResultsDirectory ".\TestResults" -LogFileName "results.trx"
```

## Release / PR Checklist

- Build succeeds locally.
- Automated tests pass locally.
- New or changed business logic has regression coverage.
- UI behavior changes include manual verification notes.
- `CHANGELOG.md` has an `[Unreleased]` entry.
- `README.md`, `USER_STORIES.md`, and contributor guidance are updated if behavior or setup changed.
- GitHub Actions workflow paths still match the repository layout.

## Docs Synchronization Rules

- `docs/LIFETIME_PRODUCT_STRATEGY.md` is the canonical lifetime strategy and
  supersedes older overlapping strategy/question-bank docs. If it disagrees with
  code/tests/migrations/release artifacts, the code evidence wins and the document
  must be corrected.
- Do not hardcode test totals unless you validated and updated every place that mentions them.
- Keep README feature lists truthful to the current app, not aspirational.
- Keep `USER_STORIES.md` aligned with actual implementation status.
- Keep changelog entries focused on real shipped behavior, not intent.

## Safe Refactoring Rules

- Favor extracting logic into `Services/` over reworking designer files.
- Do not rename persisted SQLite columns without a migration path.
- Re-saving an order must not duplicate child rows.
- Promo/discount changes must be validated across:
  receipt output, persisted totals, history, summary reporting, and payment/change calculations.
- Pricing changes must be validated across:
  live total, order review, receipt, persistence, and settings.

## Product-Specific Notes

- US-30 pizza quantity selection and US-31 multi-pizza ordering are implemented and should stay regression-covered.
- Non-cash checkout uses a reference/promo entry field; do not introduce full card-number storage.
- Staff PINs are PBKDF2-protected, legacy plaintext values should be upgraded rather than preserved, and sensitive actions should reuse or require recent staff authorization instead of bypassing the PIN model.
- Local data lives under `%APPDATA%\\PizzaExpress`.

## Current Handoff State

This section is a pointer only; `PROJECT_HANDOFF.md` is the authoritative current
state and `docs/LIFETIME_PRODUCT_STRATEGY.md` is the authoritative long-term
strategy. Trust fresh git/test/CI evidence over any summary here.

- Published: `v2.78.0` (Phase 3B-2b edit pizza; owner-approved; PR #51, master build
  `46354022268` and Release `46354031271` green; assets published; 683/683 tests, coverage
  96.5% vs the 75% gate). Previous: `v2.77.0` (PR #45, Release `46345682502`). Future
  commit/push/tag stay owner-gated.
- v2.78.0 adds "Edit pizza..." via `EditPizzaDialog` + `PizzaGroupBuilder` +
  `CartStateService.ReplaceGroup`; pizzas carry their own recipe (`PizzaChoice`).
- Published `v2.79.0` (owner-approved; PR #53, master build `46402229457`, Release `46402248329`
  green): the cart is the only record of the order; Confirm appends new selections.
- Published `v2.80.0` (owner trust; PR #54, master build `47806489710`, Release `47806506352` green):
  reasoned void, "Remove Order" instead of hard delete, shop details/GST on receipts, reprint, backup status.
- Working version `v2.82.0` (screen fit, display only) on branch `feat/v2.82-screen-fit`, validated
  locally with `scripts/Validate-Release.ps1` (TBD-TESTS/TBD-TESTS tests; coverage TBD-COVERAGE%).
  `v2.81.0` and `v2.82.0` are both local, unpushed commits (no PR, no tag); shipping is owner-gated.
  Responsive layout lives in `Form1.Layout.cs`; the app is System DPI aware (`app.manifest`); secondary
  windows derive from `Forms/ScaledForm`. Never run two WinForms test processes at once.
- Previous working version `v2.81.0` (cash-up), validated locally
  (747/747 tests; coverage 96.5%): promo codes are a discount (no "Promo Card"
  payment); 50%+ promos need the PIN; End of Day cash-up with saved history (migration 0007) and
  voids/discounts summary. Commit/push/tag are owner-gated.
- v2.77.0 fixed checkout money (cart is the only money source; Review-tab edits invalidate a
  validated payment), made save failures visible, made order IDs collision-safe and printed on
  receipts, fixed the DeliveryMinutes setting, report GST, CSV safety, and restore/startup/
  legacy-PIN/receipt robustness. No schema change. `OrderRecordMapper` is the single record mapping.
- Known infra noise: the Build/Test badge can show red when only the artifact-upload steps fail on GitHub storage quota -- build/tests/coverage/release are unaffected. Read the run log, not the badge.
- Historical note: `v2.44.0` failed on a clipboard-dependent receipt-dialog smoke test timeout in CI; `v2.44.1` replaced it with a Skip-button dialog test. Do not reintroduce clipboard-dependent smoke tests.
