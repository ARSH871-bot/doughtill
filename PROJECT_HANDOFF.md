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

Verified on 2026-06-06 from this workspace.

- Working version: `v2.76.0` (Phase 3B-2a topping pricing: toppings scale with pizza quantity, money-correct end to end). Validated locally; NOT yet pushed -- the push to master + tag `v2.76.0` is user-gated this session.
- Current `master`: ahead of `origin/master` (local commits: topping-pricing spec/plan + 4 TDD implementation tasks `96dadd2`..`ae5461a` + quantity smoke `05462cc` + release prep). Latest PUBLISHED tag is `v2.75.0` (published at `9703b41`; Build/Test `27013631143` + Release `27013631964` green; assets published).
- Tests: `611/611` passing (Debug and Release).
- Coverage gate: passed (75% threshold, 96.7% line-rate on the WindowsFormsApplication3 package).
- Release artifact: `PizzaExpress-2.76.0-portable.zip` + `.sha256` produced by the release workflow on tag push; smoke-tested locally.
- v2.76.0 changes money (toppings scale with pizza quantity) but adds no schema/migration; the `CartLine.GroupId` seam stays in-memory only. Validated end to end (build -> live total/review subtotal -> receipt -> persisted history). Legacy persisted topping rows (`Quantity 0`) load with stored price unchanged.
- Coverage plateau: remaining gaps are Main(), SaveFileDialog/OpenFileDialog blocks, print preview, auto-generated Settings -- all untestable headlessly.

## Public Release State

- Latest published tag: `v2.75.0` (published at `9703b41`, assets published, both CI runs green). `v2.76.0` is validated locally but not yet tagged/pushed.
- Product download: `PizzaExpress-2.75.0-portable.zip` from the v2.75.0 GitHub release (not the source-code ZIP). The v2.76.0 ZIP + sha256 will be produced by the release workflow once the tag is pushed.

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
- `WindowsFormsApplication3/Services/OrderSubmissionService.cs` coordinates order persistence and receipt generation.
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

1. Complete the user-owned manual GUI check for v2.74 notes: right-click `Edit notes...`, chip/free-text editing, indented `lvOrder` sub-row, receipt note line, and Order History detail note.
2. Start Phase 3B-2 with a read-only PizzaGroup/GroupId design pass. Do not code edit-pizza UI until the base-line-plus-sibling-toppings model is resolved.
3. Keep shrinking `Form1.cs` only where it reduces real product risk or makes the next product slice easier.
4. Improve install experience beyond the portable ZIP when distribution becomes the priority.
5. Add focused tests only where they raise trust; avoid brittle WinForms automation that depends on clipboard, printer, or OS dialogs.

## Agent Guardrails

- Verify before claiming green.
- Do not trust badges, changelog entries, or prior chat summaries without checking code, tests, and workflows.
- Use `rg` / `rg --files` for search.
- Use `apply_patch` for manual edits.
- Do not revert unrelated dirty files.
- Do not add non-ASCII characters to PowerShell scripts or YAML files.
- Do not add `Co-Authored-By` trailers unless explicitly requested.
