# Cloud Phase 0 (the safety net) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** before anything else is deployed to Azure, build and prove the safety net that makes it impossible to forget a
running resource or pass NZ$10 in a month: lab expiry, two independent reapers, refusing policies, a cost check before
every lab, a budget backstop with emergency stop, and a private daily summary.

**Architecture:** one .NET 10 library holds every decision as pure, tested logic (is this a lab, has it expired, does this
lab fit the budget, what goes in the summary); thin adapters talk to Azure (Resource Manager, Cost Management, the public
Retail Prices API, email) behind interfaces; three hosts reuse the library: the `pe-lab` command, an Azure Functions app
(Reaper A, emergency stop, daily summary) and a console mode for GitHub Actions (Reaper B). Infrastructure is Bicep at
subscription scope. Tasks 1-6 need no Azure access; Task 7 is the owner-and-controller proof.

**Tech Stack:** .NET 10 (LTS), C# latest, MSTest + NSubstitute, Azure SDK for .NET (Azure.Identity, Azure.ResourceManager.*),
Azure Functions isolated worker on the Flex Consumption plan, Bicep, PowerShell 5.1 scripts, GitHub Actions with OIDC.

**Spec:** `docs/superpowers/specs/2026-12-22-azure-cloud-design.md` (approved 2026-12-22; sections 6, 11, 12, 13, 14, 15).

## Global Constraints

- Work in the worktree `C:\Users\vhora\pe-cloud`, branch `feat/cloud-phase0` (from master). Never touch
  `WindowsFormsApplication3/`, `PizzaExpress.Tests/` or `WindowsFormsApplication3.sln`. Cloud code lives under `cloud/`
  with its own `cloud/PizzaExpress.Cloud.sln`, `cloud/global.json` (SDK 10.0.x; the root pins 9.0), `cloud/Directory.Build.props`
  (Nullable enable, latest C#, warnings as errors; it must NOT import the root props, which force C# 7.3) and
  `cloud/Directory.Packages.props` (central versions for cloud only).
- .NET 10 SDK: if missing, install per-user side by side with `dotnet-install.ps1 -Channel 10.0` into
  `%LOCALAPPDATA%\Microsoft\dotnet` (the 9.0 SDK stays); log to a file.
- No Azure calls in Tasks 1-6 (no sign-in exists); every Azure dependency is behind an interface with a fake in tests.
  `az bicep build` and Bicep linting run locally (installing the Bicep CLI is allowed). No deployments.
- Constants (one `GuardSettings` class, values verbatim): lab resource group prefix `rg-pe-lab-`; tags `project=pizza-express`,
  `tier` in {`core`, `guard`, `lab`}, `expires` = ISO-8601 UTC ending in `Z`; default lab length 2 h, maximum 8 h; Reaper A
  every 15 min; Reaper B hourly; heartbeat stale after 2 h; daily summary at 20:00 `Pacific/Auckland` (daylight saving
  aware); budget NZ$10/month with actual alerts at 25/50/75/90% and forecast at 100%; emergency labs-off at 60% actual,
  core-off at 80% actual; lab allowance NZ$5/month; region `australiaeast`; currency NZD.
- Never delete anything that fails ANY lab check; never delete a resource group without `project=pizza-express`.
- Public repo: no secrets, keys, subscription/tenant/client IDs, or emails in files. Real values come from git-ignored
  local parameter files or GitHub repository variables/secrets. Add the ignore rules first.
- ASCII only in `.ps1`, `.yml`, `.bicep`, `.md`. Commits have NO `Co-Authored-By` trailer. Never push, merge or tag (owner).
- Every build, test and Bicep command logs to a file; read only tails (<= 15 lines).
- Test command for Tasks 1-3: `dotnet test cloud/PizzaExpress.Cloud.sln -c Release --logger "console;verbosity=minimal"`.

## Review Focus

1. Look-alike resource groups (`rg-pe-lab` without the dash, prefix but missing or differently-cased tags, `expires` in local
   time, with an offset, empty, or unparseable, `tier=core` with the lab prefix): never deleted, always reported. Tests in Task 1.
2. Time edges: expiry exactly now; the NZ daylight-saving changeover days for the 20:00 summary (it is sent once, at 20:00
   local, on both changeover days). Tests in Tasks 1 and 3.
3. Retail Prices API: prices must be requested in NZD, results are paged, a missing price fails closed (lab refused).
   Tests in Tasks 1 and 2.
4. A delete that fails (lock, protected backup items, throttling) is retried, verified and reported, never silently
   skipped. Tests in Task 2/3.
5. The emergency stop called twice at once, or while a reaper runs: idempotent, no double emails, no exceptions. Test in Task 3.

---

### Task 1: Scaffolding and the Guard core (pure logic)

**Files:** create `cloud/global.json`, `cloud/Directory.Build.props`, `cloud/Directory.Packages.props`, `cloud/.gitignore`
additions in the root `.gitignore` (`cloud/**/*.local.json`, `cloud/**/*.local.bicepparam`, `local.settings.json`),
`cloud/PizzaExpress.Cloud.sln`, `cloud/src/PizzaExpress.Cloud.Guard/` (`GuardSettings.cs`, `LabRules.cs`, `LabPlan.cs`,
`CostGate.cs`, `Summary.cs`), `cloud/tests/PizzaExpress.Cloud.Guard.Tests/`.

**Interfaces (produces):**
- `record ResourceGroupInfo(string Name, IReadOnlyDictionary<string,string> Tags, string? ProvisioningState)`
- `enum LabVerdict { NotOurs, Core, Guard, LabActive, LabExpired, Malformed }`
- `static LabVerdict LabRules.Classify(ResourceGroupInfo rg, DateTimeOffset now, out string reason)`
- `static DateTimeOffset LabRules.ExpiryFor(DateTimeOffset now, TimeSpan requested)` (throws when > 8 h or <= 0)
- `record ReapPlan(IReadOnlyList<string> Delete, IReadOnlyList<(string Name,string Reason)> Report)`;
  `static ReapPlan LabRules.Plan(IEnumerable<ResourceGroupInfo> groups, DateTimeOffset now)`
- `record PriceLine(string MeterId, string Sku, string Unit, decimal UnitPriceNzd)`;
  `record LabCostEstimate(decimal TotalNzd, IReadOnlyList<string> Missing)`;
  `static CostDecision CostGate.Check(LabCostEstimate estimate, decimal monthToDateNzd, decimal labSpentThisMonthNzd)`
  -> `Allowed` / `RefusedOverAllowance` / `RefusedMissingPrice` with a message.
- `static string Summary.Build(SummaryInput input)` (plain text: running labs with expiry in NZ time, month-to-date and
  forecast in NZD, reaper heartbeats, paid Defender plans, alert-rule count, non-project resource groups with cost).
- `static bool Summary.IsDue(DateTimeOffset nowUtc, DateOnly? lastSentNzDate)` (true once per NZ day at or after 20:00).

- [ ] Step 1: install the .NET 10 SDK if missing; create the scaffolding; `dotnet build` of an empty solution succeeds.
- [ ] Step 2: tests first (fail): `Classify_ExactLab_Expired`, `Classify_ExactLab_Active`, `Classify_NoDashPrefix_NotOurs`,
  `Classify_PrefixButMissingProjectTag_Malformed`, `Classify_TagCaseDiffers_Malformed`, `Classify_ExpiresWithOffset_Malformed`,
  `Classify_ExpiresUnparseable_Malformed`, `Classify_CoreTierWithLabPrefix_Malformed`, `Classify_OtherProject_NotOurs`,
  `Classify_ExpiresExactlyNow_Expired`, `Plan_DeletesOnlyExpiredLabs_ReportsMalformed`, `ExpiryFor_Default2h`,
  `ExpiryFor_Over8h_Throws`, `CostGate_FitsAllowance_Allowed`, `CostGate_OverAllowance_Refused` (labSpent 4.20 + estimate
  1.00 > 5.00), `CostGate_MonthToDatePlusEstimateOver10_Refused`, `CostGate_MissingPrice_Refused`,
  `Summary_IsDue_Before2000Nz_False`, `Summary_IsDue_At2000Nz_True_OncePerDay`, `Summary_IsDue_DstStartAndEndDays_OncePerDay`
  (2027-04-04 and 2027-09-26), `Summary_ListsMalformedAndForeignGroups`.
- [ ] Step 3: implement; Step 4: tests pass; Step 5: commit `cloud: guard core logic and scaffolding`.

### Task 2: Azure adapters (behind interfaces, faked in tests)

**Files:** `cloud/src/PizzaExpress.Cloud.Guard/Azure/` (`IResourceGroups`, `ICostQuery`, `IPriceList`, `IDefenderPlans`,
`IHeartbeats`, `INotifier` + Azure implementations), tests.

**Interfaces (produces):** `IResourceGroups.ListAsync()`, `DeleteAsync(name)` (deletes, then polls until gone; returns
`DeleteResult { Deleted, Failed(reason) }`; retries throttling 3 times with backoff), `CreateLabAsync(name, expiresUtc)`
(creates the group with the three tags, refuses names without the prefix); `ICostQuery.MonthToDateNzdAsync()`,
`LabSpendThisMonthNzdAsync()` (cost of resource groups named `rg-pe-lab-*`; resource tags are not inherited from the group - R-C9), `NonProjectGroupCostsAsync()`; `IPriceList.PriceAsync(serviceName,
armSkuName, meterName, region)` using `https://prices.azure.com/api/retail/prices?currencyCode='NZD'&$filter=...` with
paging via `NextPageLink`, returning null when not found; `IDefenderPlans.PaidPlansOnAsync()`; `IHeartbeats` (record and
read last run per reaper; Azure Table storage in the guard storage account); `INotifier.SendAsync(subject, text)` (Azure
Communication Services Email with an Azure-managed domain, managed identity).
- [ ] Step 1: tests first: `PriceList_RequestsNzdAndFollowsPaging` (fake HTTP handler, 2 pages), `PriceList_Missing_ReturnsNull`,
  `Delete_FailsThenSucceeds_RetriedAndVerified`, `Delete_StillPresentAfterPolling_ReportedFailed`,
  `CreateLab_WithoutPrefix_Refused`, `CreateLab_WritesThreeTags`; an opt-in live test class `[TestCategory("AzureLive")]`
  that is skipped unless `PE_CLOUD_LIVE=1`.
- [ ] Step 2-4: run (fail), implement with the Azure SDK and `DefaultAzureCredential`, run (pass).
- [ ] Step 5: commit `cloud: Azure adapters for the guard`.

### Task 3: Hosts - `pe-lab` command, Functions app, GitHub reaper mode

**Files:** `cloud/src/PizzaExpress.Cloud.Lab/` (console), `cloud/src/PizzaExpress.Cloud.Functions/` (isolated worker), tests.

**Interfaces (produces):** `pe-lab up <name> [--hours N] [--estimate <lab-costs.json>]` (cost gate first, then create),
`pe-lab down <name>`, `pe-lab status`, `pe-lab reap --once [--dry-run]` (Reaper B), `pe-lab check-account` (read-only
report: subscriptions, offer, currency, roles, spending limit, Defender plans). Functions: `ReaperTimer` (`0 */15 * * * *`,
runs the plan, deletes, records heartbeat, emails on any failure or stale heartbeat of Reaper B; once an hour it also reads
month-to-date cost itself and triggers labs-off at 60% and core-off at 80% on its own - ruling R-C6 - so the emergency
stop never depends only on the budget alert reaching the function), `EmergencyStop` (HTTP,
function-key auth, body `{ "level": "labs" | "core" }`: labs = delete every lab now; core = also stop the core apps; idempotent
with a lease so concurrent calls do one run), `DailySummaryTimer` (every 15 min, sends when `Summary.IsDue`).
- [ ] Step 1: tests first: `ReaperTimer_HourlyCostCheck_At60Percent_DeletesLabs`, `ReaperTimer_HourlyCostCheck_At80Percent_StopsCore`,
  `ReaperTimer_CostDataUnavailable_StillReapsByTime`, `Up_RefusedByCostGate_CreatesNothing`, `Up_Allowed_CreatesTaggedGroup`, `Reap_DryRun_DeletesNothing`,
  `Reap_DeleteFailure_NotifiesOnce`, `Emergency_TwiceConcurrently_OneRun`, `Summary_SentOnceAtNz2000`, `StaleHeartbeat_Reported`.
- [ ] Step 2-4: run (fail), implement, run (pass). Step 5: commit `cloud: pe-lab command and guard functions`.

### Task 4: Infrastructure as code (Bicep)

**Files:** `cloud/infra/guard.bicep` (targetScope `subscription`), `cloud/infra/modules/*.bicep`, `cloud/infra/guard.example.bicepparam`
(placeholders only), `cloud/infra/policies/*.json`, `cloud/infra/lab-costs.json` (per-lab meter list for the cost gate).
- Resource groups `rg-pe-guard` and `rg-pe-core` (tags; `CanNotDelete` lock on both).
- Policy: custom definitions and a subscription assignment - deny `Microsoft.Resources/subscriptions/resourceGroups` named
  `rg-pe-lab-*` without a valid `expires` tag; deny Azure Firewall, Application Gateway, virtual network gateways,
  ExpressRoute, Front Door, Bastion SKUs other than Developer, VM sizes outside an allow-list of small B-series, premium
  and ultra disks; allowed locations `australiaeast` (and `global` for global resources).
- Policy, allow-list first (R-C10): the built-in "Allowed resource types" policy at the subscription with a curated list of
  every type Phases 0-6 use; anything else is refused, which also blocks unknown cost traps such as the Private Link
  "Fixed Private Endpoint T1" (NZ$25.55/hour) and the per-network "Standard Service Endpoint" (NZ$0.18/hour) meters
  found in the price list; research which settings create those two meters and deny them explicitly when found. Also
  deny Container Apps dedicated workload profiles, environment private endpoints and planned maintenance (cost-facts.md).
- Budget NZ$10/month at subscription scope with the thresholds; action group (email from a parameter; Azure Function action to
  `EmergencyStop`); cost anomaly alert.
- Guard storage account (tables for heartbeats and leases), Functions app on Flex Consumption with a system-assigned
  managed identity, role assignment that lets it delete resource groups in this subscription (Contributor at subscription
  scope; the delete lock protects core and guard), Azure Communication Services + Email with an Azure-managed domain, a
  small Log Analytics workspace with a daily cap.
- [ ] Step 1: `az bicep build` and `az bicep lint` clean; PSRule for Azure run locally (free) with findings fixed or justified
  in a comment; a test script `cloud/infra/Test-Infra.ps1` asserts the policy JSON denies each listed type.
- [ ] Step 2: commit `cloud: guard infrastructure (Bicep, policies, budget)`.

### Task 5: Bootstrap scripts and the explained lab notes

**Files:** `cloud/bootstrap/Check-Account.ps1` (runs `pe-lab check-account`, which also tests Cost Management access and warns that a
new subscription can take up to 48 hours before cost data and budgets work - ruling R-C7), `cloud/bootstrap/New-ProjectSubscription.md`
(portal steps for creating the dedicated subscription, with screenshots described in words), `cloud/bootstrap/Initialize-GitHubOidc.ps1`
(idempotent: app registration, federated credentials for `repo:ARSH871-bot/pizza-ordering-system:ref:refs/heads/master` and
`...:environment:azure-guard`, role assignment at the project subscription; prints the IDs to put in GitHub variables, writes
nothing to the repo), `cloud/bootstrap/Deploy-Guard.ps1` (first deploy with `what-if` shown first and a confirmation),
`cloud/labs/phase-0-guardrails.md` (design section 13 shape: objectives, cost, what each automated step creates and why,
where to see it in the portal, how it was checked, optional by-hand steps, exam traps, five practice questions, teardown),
`docs/cloud/progress.md`, `docs/cloud/cost-ledger.md`, and a dated note in `docs/LIFETIME_PRODUCT_STRATEGY.md` (spec 15).
- [ ] Step 1: PowerShell parse check and ASCII check of every script; `Initialize-GitHubOidc.ps1 -WhatIf` prints its plan
  without calling Azure. Step 2: commit `cloud: bootstrap scripts and phase 0 lab notes`.

### Task 6: GitHub Actions workflows

**Files:** `.github/workflows/cloud-ci.yml` (pull requests touching `cloud/**`: build, test, `az bicep build`/lint, PSRule),
`cloud-guard-deploy.yml` (manual; environment `azure-guard` with required reviewer; OIDC; `what-if` then deploy; Functions
zip deploy; smoke check that the reaper heartbeat appears), `cloud-reaper.yml` (`cron: '17 * * * *'` and manual; OIDC; runs
`pe-lab reap --once`; records its heartbeat), `cloud-lab.yml` (manual `up`/`down` with inputs).
- [ ] Step 1: `actionlint` (free) clean on the four files; the existing `build-and-test.yml` unchanged. Step 2: commit
  `cloud: GitHub workflows for guard deploy, reaper and labs`.

### Task 7: Proof (controller with the owner) - Phase 0 is done only when all pass

- [ ] Owner: `az login`; `Check-Account.ps1` report reviewed; dedicated subscription created; `Initialize-GitHubOidc.ps1`;
  `Deploy-Guard.ps1`. The budget and cost-based proofs wait until 48 hours after the subscription is created (R-C7);
  the time-based reaper proofs do not wait.
- [ ] Reaper A deletes a 10-minute test lab by itself; with Reaper A disabled, Reaper B deletes another (after the owner
  merges the Phase 0 pull request, because scheduled workflows run only from the default branch).
- [ ] Policy refuses a lab without `expires` and a Standard Bastion; `pe-lab up` refuses a lab whose estimate breaks the
  allowance; `EmergencyStop` (labs) deletes two running test labs; the action group's test notification and the daily
  summary reach the owner privately.
- [ ] Results recorded in `cloud/labs/phase-0-guardrails.md` (proof section) and `docs/cloud/cost-ledger.md`; the month's
  spend checked in Cost Management.
