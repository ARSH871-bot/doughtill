# Project Handoff

This file is the short "current state" handoff for Pizza Express NZ. Keep it truthful,
short, and evidence-based. For the long-term product strategy, roadmap, architecture
forks, QA gates, and future-agent prompts, read `docs/LIFETIME_PRODUCT_STRATEGY.md`.

## Project Identity

- Product: Pizza Express NZ POS / ordering system.
- Stack: C# WinForms on .NET Framework 4.8.
- Persistence: SQLite + Dapper.
- Tests: MSTest + NSubstitute.
- Coverage: `dotnet-coverage collect` wrapping `vstest.console.exe`; Coverlet paths are stale for this stack.
- Operating constraint: zero-budget only. No paid services, paid APIs, hosted monitoring, or blind rewrites.
- Honest tier: serious prototype / strong portfolio project moving toward early MVP credibility, not production-grade small-business POS yet.

## Source Of Truth Files

- `docs/LIFETIME_PRODUCT_STRATEGY.md`: canonical lifetime strategy, operating rules,
  roadmap, architecture guidance, MVP/production-readiness gates, and agent prompts.
- `PROJECT_HANDOFF.md`: current verified repo, CI, release, and next-best path.
- `AGENTS.md`: general repo rules for all coding agents.
- `CLAUDE.md`: Claude-specific short handoff. Keep it aligned with `AGENTS.md` and this file.
- `README.md`: public user/contributor overview.
- `CHANGELOG.md`: chronological project history. Verify claims before repeating them.
- `USER_STORIES.md`: story-level product intent and implemented status.

If these disagree, trust fresh code/test/workflow evidence first. Strategy docs guide
decisions; code, tests, migrations, and release artifacts are the highest truth.

## Latest Verified State

Verified on 2026-11-30 from this workspace.

- Published: `v2.76.0` is pushed, tagged and released (`master` == `origin/master` at `79779d2`;
  Build/Test run `27017178904` + Release run `27017180038` green on 2026-06-05; assets
  `PizzaExpress-2.76.0-portable.zip` + `.sha256` published). Earlier handoff text saying v2.76.0
  was "not yet pushed" was stale.
- Working version: `v2.77.0` stability pass on branch `fix/v2.77-stability-pass` (uncommitted
  until the owner approves; push/tag is owner-gated). Plan + ledger:
  `docs/superpowers/plans/2026-11-30-v2.77-stability-pass.md`.
- Tests: `658/658` passing (Debug and Release), up from 611.
- Coverage gate: passed (75% threshold, 96.6% line-rate on the WindowsFormsApplication3 package).
- Portable package smoke: passed locally for `PizzaExpress-2.77.0-portable.zip`.
- v2.77.0 changes checkout money flow (cart is the only money source; Review edits invalidate a
  validated payment) but adds no schema/migration. Legacy databases and 8-char order IDs load.
- Coverage plateau: remaining gaps are Main(), SaveFileDialog/OpenFileDialog blocks, print preview,
  auto-generated Settings -- all untestable headlessly.

## Local Toolchain (this PC, 2026-11-30)

- No Visual Studio is installed. .NET SDK 9.0.321 is installed per-user at
  `%LOCALAPPDATA%\Microsoft\dotnet` (not on PATH by default: set `DOTNET_ROOT` to it and prepend
  it to `PATH`). The test runner is the Microsoft.TestPlatform 17.12.0 package at
  `%LOCALAPPDATA%\PizzaExpressDevTools\testplatform`; pass its `vstest.console.exe` with
  `Run-Tests.ps1 -VsTestPath` or `VSTEST_CONSOLE_PATH`.
- The repository was made public on 2026-11-30 (free GitHub Actions minutes). History was scanned:
  no secrets, keys or database files were ever committed.

## Public Release State

- Latest published tag: `v2.76.0` (assets published, both CI runs green).
- Product download: `PizzaExpress-2.76.0-portable.zip` from the v2.76.0 GitHub release (not the
  source-code ZIP). v2.77.0 will be produced by the release workflow once the owner pushes the tag.

## Important Recent History

- `v2.44.0` commit `7fd812e504e1c015c5d856ac97a1c83719cb2807` failed Build/Test run `26012828961`.
- Failure: `Form1_ReceiptDialog_CopyToClipboard_ThenSkip_CompletesOrder` timed out after 180 seconds in `WinFormsTestHelper.RunInSta`.
- Root cause: clipboard-dependent WinForms smoke coverage is unreliable in headless Windows CI.
- `v2.44.1` replaced that fragile clipboard path with a Skip-button receipt dialog test and restored green CI.
- Future tests should not depend on `Clipboard.SetText()` succeeding in GitHub Actions.

## Validation Commands

Run from the repository root.

```powershell
dotnet restore WindowsFormsApplication3.sln
dotnet build WindowsFormsApplication3.sln --configuration Debug
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Coverage validation:

```powershell
dotnet tool install --global dotnet-coverage
.\scripts\Run-Tests.ps1 -Configuration Debug -ResultsDirectory ".\TestResults" -LogFileName "results.trx" -CollectCoverage -CoverageOutput ".\TestResults\coverage.xml"
.\scripts\Check-Coverage.ps1 -CoverageXml ".\TestResults\coverage.xml" -PackageFilter "WindowsFormsApplication3" -MinLineRate 0.75
```

Portable release validation:

```powershell
dotnet build WindowsFormsApplication3.sln --configuration Release --no-restore -v minimal
.\scripts\Run-Tests.ps1 -Configuration Release
.\scripts\Package-PortableRelease.ps1 -Configuration Release
.\scripts\Test-PortablePackage.ps1 -PackagePath .\artifacts\PizzaExpress-*-portable.zip
```

Remote verification:

```powershell
gh run list --workflow=build-and-test.yml --limit 5
gh run view <run-id> --log
gh release view <tag>
```

## Architecture Notes

- `WindowsFormsApplication3/Form1.cs` is still the main POS UI/workflow surface. Keep shrinking high-risk orchestration out of it, but do not rewrite the UI.
- `WindowsFormsApplication3/Services/CheckoutWorkflowService.cs` owns customer assembly, promo application, payment processing, order assembly, order-record mapping, and delivery-minute resolution.
- `WindowsFormsApplication3/Services/OrderRecordMapper.cs` is the only Order -> OrderRecord mapping and owns collision-safe order IDs (`NewUniqueId` + `IOrderRepository.Exists`).
- `Form1` submits through `CheckoutWorkflowService.BuildOrderRecord` + `IOrderRepository.Save`; `OrderSubmissionService` (persist + receipt) is tested and delegates to the mapper but is not wired into `Form1`.
- Checkout money: Review totals, Pay and Submit read `CartStateService.GetTotals`; text boxes are display-only; any Review-tab cart edit resets the validated payment (`_validatedTotalDue`).
- `WindowsFormsApplication3/Services/PaymentReferenceHelper.cs` normalizes and masks non-cash payment references.
- `WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs` owns SQLite bootstrap/migrations.
- `WindowsFormsApplication3/Infrastructure/DatabaseBackupService.cs` owns daily auto-backups, manual backup, restore, safety copy, and DB-size helpers.
- `PizzaExpress.Tests/Tests/WinFormsTestHelper.cs` contains STA/dialog helpers for smoke tests.

## Product Truths To Preserve

- US-30 pizza quantity selection is implemented.
- US-31 ordering multiple different pizzas is implemented.
- Non-cash payment stores only a masked/reference-style identifier; never store full card numbers.
- Staff PINs are PBKDF2-protected; legacy plaintext PINs should upgrade rather than remain.
- Sensitive actions use staff re-auth/recent-auth boundaries where implemented.
- Local data lives under `%APPDATA%\PizzaExpress`.
- Portable ZIP is the current delivery format; there is no installer yet.
- This is single-workstation software; no cloud sync, multi-register coordination, payment gateway, inventory, or staff role model beyond local PIN.

## Next Best Work

1. Owner review of the v2.77.0 branch, then commit, push, and tag `v2.77.0` (owner-gated).
2. Manual GUI check of v2.74 notes + v2.77 flows: Review-tab edit after Pay, "Order Not Saved" (e.g. read-only DB), receipt Order ID, Settings DeliveryMinutes, restore of a non-DB file.
3. Phase 3B-2b: edit-pizza modal dialog with live price difference on the existing GroupId seam.
4. Owner-trust slice: void reason/audit + receipt reprint from history + backup-health panel.
5. Simulated operator day (strategy doc 14.3) as the early-MVP gate.

## Agent Guardrails

- Verify before claiming green.
- Do not trust badges, changelog entries, or prior chat summaries without checking code, tests, and workflows.
- Use `rg` / `rg --files` for search.
- Use `apply_patch` for manual edits.
- Do not revert unrelated dirty files.
- Do not add non-ASCII characters to PowerShell scripts or YAML files.
- Do not add `Co-Authored-By` trailers unless explicitly requested.
