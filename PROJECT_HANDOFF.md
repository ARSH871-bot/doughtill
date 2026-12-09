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

- Published: `v2.77.0` stability pass (owner approved "Ship fully" on 2026-11-30). PR #45 CI run
  `46344853280` green (658/658, 96.6%); rebase-merged to `master` at `77f1fcc`; master Build/Test
  run `46345656550` green; tag `v2.77.0` Release run `46345682502` green; assets
  `PizzaExpress-2.77.0-portable.zip` + `.sha256` published 2026-11-30. (`v2.76.0` was published
  2026-06-05; older text saying it was unpushed was stale.)
- Published: `v2.78.0` Phase 3B-2b edit pizza (owner approved "Ship fully" on 2026-11-30). PR #51 CI
  run `46353287189` green (683/683, 96.5%); rebase-merged to `master` at `f291d22`; master
  Build/Test run `46354022268` green; tag `v2.78.0` Release run `46354031271` green; assets
  `PizzaExpress-2.78.0-portable.zip` + `.sha256` published 2026-11-30. Design:
  `docs/superpowers/specs/2026-11-30-phase-3b-2b-edit-pizza-design.md`; plan:
  `docs/superpowers/plans/2026-11-30-v2.78-edit-pizza.md`. Future releases: commit/push/tag stay
  owner-gated.
- Published: `v2.79.0` "cart is the source of truth" (owner approved "Ship fully" on 2026-11-30).
  PR #53 CI run `46401302937` green (697/697, 96.6%); rebase-merged to `master` at `f5cfa05`;
  master Build/Test run `46402229457` green; tag `v2.79.0` Release run `46402248329` green; assets
  published 2026-11-30. Fixed the uninvited default pizza after "Add Pizza to Cart" + Confirm and
  Review-tab edits being undone by "Order Again" + Confirm.
- Published: `v2.80.0` owner trust (owner approved "Ship fully" on 2026-12-07). PR #54 CI run
  `47804757602` green (726/726, 96.3%); rebase-merged to `master` at `587743b`; master Build/Test run
  `47806489710` green; tag `v2.80.0` Release run `47806506352` green; assets published 2026-12-07.
- Published: `v2.81.0` end-of-day cash-up. PR #55 CI run `48209718380` green (747/747, 96.5%);
  fast-forwarded to `master` at `2fb49f9`; master Build/Test run `48211670288` green; tag `v2.81.0`
  Release run `48211674807` green; GitHub Release published 2026-12-09.
- Published: `v2.82.0` screen fit. PR #56 (stacked on #55) CI run `48209724270` green; fast-forwarded to
  `master` at `5f986bb`; master Build/Test run `48211728506` green; tag `v2.82.0` Release run
  `48211733097` green; GitHub Release published 2026-12-09 and marked Latest; assets
  `PizzaExpress-2.82.0-portable.zip` + `.sha256`. Validated with `scripts\Validate-Release.ps1`. Design:
  `docs/superpowers/specs/2026-12-08-screen-fit-design.md`; plan:
  `docs/superpowers/plans/2026-12-08-v2.82-screen-fit.md`. `v2.81.0` design:
  `docs/superpowers/specs/2026-12-07-cash-up-design.md`; plan:
  `docs/superpowers/plans/2026-12-07-v2.81-cash-up.md`.
- Tests: `867/867` passing (Debug and Release).
- Coverage gate: passed (75% threshold, 96.6% line-rate on the WindowsFormsApplication3 package).
- Portable package smoke: passed locally for `PizzaExpress-2.82.0-portable.zip`.
- v2.82.0 (display only; no money/cart/checkout/persistence change): responsive layout built in
  `Form1.Layout.cs` (`BuildResponsiveLayout`; header with logo + owner toolbar, three tabs with a pinned
  action bar, `ScaleToDpi`/`LayoutScale`); System DPI aware via `WindowsFormsApplication3/app.manifest`
  and `AutoScaleMode.Dpi`; all secondary windows derive from `Forms/ScaledForm` (scaled, capped to the
  working area, `FinishLayout()` at the end of each constructor); `KeyboardHelpDialog` extracted from
  `Form1`; status-bar wording, contrast and tab order polish. Guarded by `LayoutFitTests`,
  `DpiAwarenessTests`, `SecondaryWindowFitTests`, `UxPolishTests`; set `PE_SCREENSHOT_DIR` to write PNGs.
  Never run two WinForms test processes at once.
- v2.81.0: promo codes are a discount applied before payment (no more "Promo Card" payment method; old
  orders still load); 50%+ promos (FREESHIP) need the staff PIN; End of Day cash-up (float, cash sales,
  expected, counted, over/short, note; saved in `CashUps`, migration `0007_AddCashUps`, Settings
  `CashFloat`); voids/removed/discounts summary on End of Day and the Z-report.
- v2.80.0: void needs a reason; "Remove Order" replaces hard delete (reason, PIN always re-asked,
  status `Removed`, hidden unless "Show removed", excluded from reports); shop name/address/phone/GST
  number on receipts; Order History "Reprint Receipt"; backup status in Settings + main-window warning.
  Migration `0006_AddOrderStatusAuditAndShopDetails` (Orders.StatusReason, Orders.StatusChangedAt,
  shop-detail settings); legacy databases load.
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

- Latest published tag: `v2.82.0` (assets published, PR + master + Release runs green).
- Product download: `PizzaExpress-2.82.0-portable.zip` from the v2.82.0 GitHub release (not the
  source-code ZIP). v2.81.0 was published as its own release the same day.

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

1. Manual GUI check of v2.74-v2.82 flows (now also: all three tabs on the owner 1920x1200 at 125% display with the action buttons in view, promo box + Apply, FREESHIP PIN, cash-up save/reload): Review-tab edit after Pay, "Order Not Saved" (e.g. read-only DB), receipt Order ID, Settings DeliveryMinutes, restore of a non-DB file, Edit pizza, Add Pizza to Cart then Confirm (no extra pizza), Order Again + Confirm keeps Review changes, void with reason, Remove Order + Show removed, shop details/GST on a receipt, Reprint Receipt, backup status line and warning.
2. Simulated operator day (strategy doc 14.3) as the early-MVP gate, closing the day with the new cash-up.
3. Draft/crash recovery for an unfinished order; first-time setup screen; keyboard-only/accessibility pass.
4. Small-screen follow-ups (P2 backlog from the v2.82.0 screen-fit work): drink quantities as NumericUpDown like the pizza Qty; touch-size targets (>= 44 px); an always-visible order summary on Place Your Order; PerMonitorV2 DPI awareness; a WCAG AA contrast pass.

## Agent Guardrails

- Verify before claiming green.
- Do not trust badges, changelog entries, or prior chat summaries without checking code, tests, and workflows.
- Use `rg` / `rg --files` for search.
- Use `apply_patch` for manual edits.
- Do not revert unrelated dirty files.
- Do not add non-ASCII characters to PowerShell scripts or YAML files.
- Do not add `Co-Authored-By` trailers unless explicitly requested.
