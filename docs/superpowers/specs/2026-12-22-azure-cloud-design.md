# Pizza Express Cloud: learning AZ-104 and AZ-305 on the real product - design

Date: 2026-12-22. Owner: Arsh. Status: approved by the owner 2026-12-22 (labs automated; owner handed remaining choices to Claude).
Exam versions: AZ-104 and AZ-305 skills measured as of 17 April 2026 (re-check the live study guides before the exams).

## 1. Intent and why

The owner wants to learn every concept and topic of AZ-104 (Azure Administrator) and AZ-305 (Azure Solutions Architect)
by applying them to Pizza Express itself, not to a separate toy project, for at most **NZ$10 a month**. The owner's
explicit worry: **forgetting to stop things running in the cloud**. Solving that is a first-class requirement, built and
proven before anything else is deployed (section 6).

AZ-305 is a design exam: it tests choosing between options and justifying the choice. AZ-104 is a hands-on administrator
exam. So the project has two layers:
- **Designed big (AZ-305):** a written architecture for a chain of about 50 shops, with a decision record for every design
  area (options, choice, why, cost, risks). Paper costs nothing.
- **Built small (AZ-104):** a real, working one-shop version deployed with code, plus short time-limited labs for the
  topics that cost money to keep running.

## 2. What the cloud part does for the shop (owner handed this choice to Claude)

- **Owner dashboard (real):** the Cloud Connector (a separate companion app, section 7) sends each finished sale to a small
  cloud service; the owner signs in on a phone
  and sees today's sales, the week, and the end-of-day cash-up summaries.
- **Cloud backup (real):** the Connector uploads the till's daily backup to Azure storage; old backups move to cheaper storage tiers.
- **Online ordering (design only):** customers ordering on a website is designed in the AZ-305 document but not built:
  real customers and payments are out of scope for a learning budget.

## 3. Goals, non-goals, anti-goals

Goals
1. Every AZ-104 skill group and AZ-305 objective is covered by something built, a short lab, a design chapter, or (only
   where none of those is possible within the budget) a free Microsoft Learn sandbox exercise - tracked in a coverage
   matrix (section 9) that lists each item and how it was covered.
2. Spending stays at or under **NZ$10 in any calendar month**, with nothing left running by mistake (section 6).
3. The till keeps its promise and **is not changed at all**: it works fully offline. The cloud features live in a separate,
   optional companion app, the **Pizza Express Cloud Connector** (section 7), so a cloud failure can never block taking an
   order or payment, and the product strategy's "local core first, no cloud in the till" rule still holds (section 15).
4. Everything is code: infrastructure in Bicep, deploys through GitHub Actions with OpenID Connect (no stored Azure
   passwords or keys), every lab started and stopped by one command.
5. **Automated, and explained (owner decision 2026-12-22: "fine to keep it automated").** Every lab and phase is run by
   code; the owner does not have to click through the portal. Learning comes from the explanation that goes with each
   automated step (section 13): what it created, why, how to see it in the portal, and what the exam asks about it. Doing a
   lab by hand stays an optional extra for practice.

Non-goals: online ordering for real customers; card payments; production support for other shops; Kubernetes (AKS) kept
running; the exam itself (pair this with the free Microsoft Learn paths and practice assessments).

Anti-goals (a failure even if it works)
- Any resource left running past its expiry, or a month over NZ$10.
- Deleting anything that is not part of this project (the subscription may hold other projects).
- Any secret, key, password, connection string, subscription ID or personal email committed to the public repo.
- Breaking the till's offline behaviour, its money rules or its existing 867 tests.
- Long-lived storage keys or admin credentials stored on the shop PC.
- Customer personal information leaving the shop PC (section 12): the cloud receives only what the owner dashboard needs.
- Automation that runs without explaining what it did and why (goal 5).

## 4. Constraints

- Budget NZ$10/month (Azure bills in the account's currency; budgets are set in that currency).
- Free tiers carry everything that stays on: Container Apps consumption scaled to zero (monthly free grant 180,000
  vCPU-seconds, 360,000 GiB-seconds, 2 million requests), Azure SQL Database free offer (100,000 vCore-seconds and 32 GB a
  month, set to pause when the free amount is used), Cosmos DB free tier (with an account throughput limit so it cannot
  exceed the free amount), Bastion Developer (free), Log Analytics with a small daily cap, Storage (cents).
- Region: Australia East by default (widest service and free-offer availability); the builder confirms each service and
  free offer there, or picks New Zealand North where it is cheaper and supported.
- Repo is public: infrastructure code is fine; IDs live in GitHub repository variables, secrets in Key Vault only.
- Local tools exist: Azure CLI, Docker, .NET SDK (the cloud services target the current .NET LTS; the till stays on
  .NET Framework 4.8; shared contracts in a netstandard2.0 library).
- The owner's Azure CLI sign-in on this PC is stale (it points at a subscription Azure reports as not found): the owner
  signs in again (`az login`) before Phase 0 deploys anything.

## 5. Approaches

- **A. One project on the real product: designed big, built small, with time-limited labs (chosen).** Every topic is
  learned in the context of Pizza Express; the always-on part stays in free tiers; paid topics are short labs that delete
  themselves; the AZ-305 part is written decisions. Trade-off: a few topics (VMs, load balancer, VPN) feel bolted on, so
  they become labs on the project's own network.
- **B. Microsoft's official AZ-104 lab exercises, separate from Pizza Express.** Exact exam coverage, but not the owner's
  product and no design story. Used only to fill gaps (sandbox column of the matrix).
- **C. Build everything for real.** Rejected: Firewall, Application Gateway, VPN gateways, Front Door and AKS alone would
  exceed the budget in days.

## 6. Never forget anything running (the cost guardrails) - Phase 0, built and proven first

Layered so that no single failure lets cost run on. Cost data in Azure arrives 8-24 hours late, so **time-based expiry is
the main control and the budget is the backstop**.

1. **Every lab has an expiry.** Labs live only in resource groups named `rg-pe-lab-<name>` tagged `project=pizza-express`,
   `tier=lab`, `expires=<UTC time>`. One command starts a lab (`lab up <name> --hours N`, default 2, maximum 8) and writes
   the tag; `lab down <name>` deletes it at once; `lab status` lists everything running, its expiry and its cost so far.
2. **Two independent reapers delete expired labs.**
   - Reaper A runs inside Azure every 15 minutes (a free-tier serverless timer with a managed identity allowed to delete
     only resource groups tagged `project=pizza-express` and `tier=lab`).
   - Reaper B runs from GitHub Actions on a schedule (hourly), signed in with OIDC, doing the same check. If either one is
     broken, the other still works; each reports when the other has not run.
   - The reapers **never touch** a resource group without `project=pizza-express` (other projects are only reported).
3. **Azure Policy refuses mistakes before they cost anything** (scoped to this project's resource groups or its own
   subscription): deny lab resource groups without an `expires` tag; deny expensive resource types and sizes (Azure
   Firewall, Application Gateway, VPN and ExpressRoute gateways, Front Door, dedicated Bastion SKUs, VM sizes above a small
   B-series list, premium disks, non-free database tiers); allowed regions only.
4. **The core is free by design and cannot run away:** scale-to-zero apps with a low maximum replica count, the SQL free
   offer set to pause at its limit, Cosmos DB free tier with a throughput limit, a Log Analytics daily cap.
5. **Budget backstop (NZ$10/month), with a self-check:** Reaper A also reads month-to-date cost itself once an hour
   and applies the same 60% and 80% actions on its own, because cost data lags hours and a budget alert may not reach the
   function. The budget alerts are the second path: alerts by email at 25%, 50%, 75% and 90% of actual spend and at 100% of forecast;
   at **60% actual** an action group triggers the reapers' emergency mode (delete every lab now); at **80% actual** it also
   stops the core apps (scale to zero and stop) until the owner turns them back on. If the subscription type offers a
   spending limit (free credit subscriptions), it stays on.
6. **A daily evening summary (8 pm New Zealand time)** reaches the owner privately (email or phone, never the public repo):
   what is running, when each lab expires, month-to-date spend and the month's forecast, and any resource group in the
   subscription that is not part of this project but is costing money.
7. **Proof before trust:** Phase 0 ends only when a test lab is created, left alone, deleted by each reaper on its own, a
   policy denial is shown for an expensive resource, and a test budget alert reaches the owner.
8. **Cost check before a lab starts:** `lab up` estimates the lab's cost for its hours from Azure's public price list (the
   Retail Prices API, free, no sign-in) and refuses to start when that estimate plus month-to-date spend would pass the lab
   allowance (section 11). The estimate and the actual cost are written to the cost ledger.
9. **The reapers delete only what they can prove is a lab:** name starts `rg-pe-lab-`, AND tags `project=pizza-express`
   and `tier=lab`, AND a valid `expires` time in the past. Anything malformed is reported, never deleted. Every deletion is
   logged; the core resource group carries a delete lock, so even a reaper bug cannot remove it; the reapers run a dry-run
   mode in their tests.
10. **Deletion is verified, not assumed:** after a delete the reaper checks the group is gone; a failure (for example a
   backup vault that still holds protected items, or soft-delete retention) is retried and reported at once by email.
   Labs that create such resources ship their own teardown steps (stop protection, disable soft delete in lab vaults)
   that `lab down` and the reapers run first.
11. **Costs outside resource groups are watched too:** the daily summary checks that no paid Microsoft Defender for Cloud
   plan is on (free foundational posture only), counts alert rules (each costs a little a month), and lists any cost
   anomaly Azure detects (cost anomaly alerts are free and on).
12. **Health of the safety net itself:** each reaper records when it last ran; the other reaper and the daily summary
   report a reaper that has not run for 2 hours. (GitHub turns off scheduled workflows in a public repo after 60 days with
   no repo activity, so this check matters.)
13. **Plain truth about limits:** Azure has no hard spending cap on pay-as-you-go subscriptions; budgets alert, they do
   not stop anything. This design stops things itself (points 1-12). A dedicated subscription for this project (free to
   create on most account types) is preferred, so its budget, policies and reapers can never touch another project.

## 7. Architecture (the built, one-shop version)

```
 Shop PC: till (unchanged, offline)      Azure (rg-pe-core, free tiers)
 Cloud Connector (reads DB read-only)
 - sales sender (own outbox)    --HTTPS-> API (Container Apps, scale to zero) --> Azure SQL (free offer): sales
 - backup upload (opt-in)       --SAS --> Blob storage (backups, lifecycle tiers, soft delete, versioning)
                                          Owner dashboard (Container Apps or Static Web Apps) <- owner signs in (Entra ID)
                                          Key Vault (secrets via managed identity)   Cosmos DB free tier: menu catalogue
                                          Log Analytics + Application Insights       Storage queue: sync events
 GitHub Actions (OIDC): build, deploy, labs up/down, reaper B          Reaper A (timer) + budget + policies (Phase 0)
```

- The **Cloud Connector** is a small separate Windows app (current .NET LTS) next to the till. It opens the till's database
  **read-only** (it never writes to it), keeps its own record of what it has already sent, sends new finished sales when
  online and retries later when not, and uploads the till's daily backup files. Closing or uninstalling it changes nothing
  in the till. It identifies the shop with a per-shop device key from a pairing code shown on the dashboard, stored
  encrypted with Windows' per-user protection (DPAPI) and revocable from the dashboard. Backups upload with short-lived,
  write-only access links (SAS) issued by the API; no storage key on the PC.
- During this learning project the Connector runs only against **demo data** (the demo data folder used for the videos and
  the interview); it refuses the real data folder unless a future, owner-approved change adds client-side encryption of
  backups and is released (section 15).
- The Connector follows the repo's rules: tests first, its own CHANGELOG section, coverage measured; it ships, if ever,
  only when the owner decides.

## 8. Phases (each gets its own short plan when reached)

0. Guardrails (section 6) - nothing else deploys until it is proven.
1. Identity and governance: management group and subscription layout, resource groups, tags, RBAC (built-in and one custom
   role), Entra users and groups (owner, staff, an accountant guest), locks, Policy, budgets.
2. Storage and cloud backup: storage account, access (SAS, stored access policies, identity-based), redundancy choices,
   lifecycle, soft delete, versioning, a file share for exported reports; the Connector's backup upload.
3. Core app: Bicep modules, container image build (GitHub's free registry for always-on; Azure Container Registry in a lab),
   Container Apps (revisions, traffic split, jobs for database upgrades and nightly summaries), Key Vault, managed
   identity, Azure SQL free offer, OIDC deploy with a smoke test; the Connector's sales sync and the owner dashboard.
4. Networking: virtual network and subnets, network security and application security groups, private endpoints and
   private DNS for SQL and storage, a hub-and-spoke peering lab, public DNS, a load balancer lab, Bastion Developer,
   Network Watcher.
5. Monitoring and recovery: Log Analytics, Application Insights, log queries, alerts and action groups, dashboards; backup and restore
   without a vault: blob soft delete, versioning and point-in-time restore, and a SQL
   point-in-time restore drill (real, cents); Recovery Services vaults, VM backup and failover in a free Microsoft Learn
   sandbox, because the Backup protected-instance fee is monthly (section 16).
6. Compute labs: a small Linux VM (sizes, disks, extensions, availability zone), a scale set, App Service with deployment
   slots, Container Instances, Container Registry - each a lab with an expiry.
7. The AZ-305 architecture document for the 50-shop chain: one decision record per objective, cost estimates from the
   pricing calculator, diagrams, and the online-ordering design.

## 9. Coverage matrix (summary; the builder produces the full item-by-item matrix from the live study guides)

AZ-104 (5 areas, 15 skill groups)

| Skill group | Covered by |
|---|---|
| Manage Microsoft Entra users and groups | Built (phase 1) |
| Manage access to Azure resources (RBAC) | Built (phase 1) |
| Manage subscriptions and governance (Policy, locks, tags, budgets, management groups) | Built (phases 0-1) |
| Configure access to storage | Built (phase 2) |
| Configure and manage storage accounts | Built (phase 2) |
| Configure Azure Files and Blob Storage | Built (phase 2) |
| Automate deployment with ARM templates or Bicep | Built (every phase) |
| Create and configure virtual machines | Lab (phase 6) |
| Provision and manage containers | Built (phase 3) + lab (registry, Container Instances) |
| Create and configure App Service | Lab (phase 6) |
| Configure and manage virtual networks | Built + lab (phase 4) |
| Configure secure access to virtual networks | Built + lab (phase 4) |
| Configure name resolution and load balancing | Lab (phase 4) |
| Monitor resources in Azure | Built (phase 5) |
| Implement backup and recovery | Built (storage and SQL restore) + Learn sandbox (vaults) (phase 5) |

AZ-305 (4 areas, 12 objectives): each objective is a chapter of the phase 7 document - logging and monitoring;
authentication and authorization; governance; relational data; semi-structured and unstructured data; data integration;
backup and disaster recovery; high availability; compute; application architecture; migrations; network solutions.
Where the one-shop build demonstrates a decision, the chapter links to it.

## 10. Deliverables

`cloud/infra/` (Bicep modules), `cloud/api/`, `cloud/dashboard/`, `cloud/shared/` (netstandard2.0 contracts),
`.github/workflows/` (deploy, lab up/down, reaper, daily summary), `cloud/labs/<name>.md` (steps, expected cost, what the
exam asks, teardown), `docs/cloud/az-305-architecture.md`, `docs/cloud/coverage-matrix.md`, `docs/cloud/cost-ledger.md`
(each lab's estimated and actual cost), and `cloud/connector/` (the Cloud Connector) with tests. The till itself is not changed.

## 11. Decided by Claude (owner may override) and left to the builder

Claude's calls: approach A; dashboard + backup real, online ordering on paper; Australia East; GitHub's registry for
always-on images; the guardrail thresholds (60% labs off, 80% core off); default lab length 2 h, maximum 8 h; reapers
every 15 minutes (Azure) and hourly (GitHub); the daily summary at 8 pm NZ time; device-key pairing and DPAPI in the Connector; the till unchanged; demo data only.
Left to the builder: the reaper hosting (any free-tier serverless timer), the private channel for the daily summary,
dashboard hosting (Container Apps or Static Web Apps), exact Policy definitions, and lab contents.

Owner actions: sign in to Azure again; confirm the alert email (kept out of the repo).

## 12. Privacy and security

- **Data minimisation (NZ Privacy Act 2020):** the Connector sends only what the dashboard shows: order ID, time, line items,
  totals, GST, discount, payment method and status. It never sends customer names, addresses, phone numbers, emails, notes
  or payment references. Backups contain everything, so they are uploaded to a private container, encrypted at rest by
  Azure, reachable only through write-only links from the till and owner-only access; the region (Australia East) is
  stated in the dashboard and README.
- **No secrets in the public repo:** GitHub secret scanning and push protection on; IDs only in repository variables;
  secrets only in Key Vault. The OIDC trust is limited to this repository's `main`/`master` branch and a protected GitHub
  environment that needs the owner's approval for deploys.
- **Infrastructure checked before it is deployed:** Bicep linting, `what-if` output on every pull request, and free
  best-practice rules (PSRule for Azure) in CI; the reaper and lab tooling have unit tests, including dry-run deletes.
- **The API is safe on the internet:** HTTPS only, owner sign-in with Microsoft Entra ID for the dashboard, per-shop
  revocable device keys for the till, request size and rate limits, and no admin endpoints exposed.

## 13. The learning loop (what makes this a course, not just a build)

- **Order:** AZ-104 first (it is a prerequisite for the Azure Solutions Architect Expert certification, which AZ-305
  completes), phases 0-6 in that order; the AZ-305 document grows alongside and is finished in phase 7.
- **Every lab file has the same shape:** the exam objectives it covers; what it costs and for how long; the automated
  steps in plain words (what each one creates and why); where to see the result in the portal; how it was checked; an
  optional by-hand version (portal, then CLI); "what the exam asks and common
  traps"; five practice questions with answers; teardown.
- **A progress tracker** (`docs/cloud/progress.md`): each exam item with status (not started, built by automation, done by hand (optional),
  explained in my own words), the date, and links to the lab.
- **Practice:** Microsoft Learn's free practice assessments for both exams at the start (baseline), after phase 3, and
  before booking each exam; weak areas go back into the tracker.

## 14. Cost model (estimates; the builder verifies every line with the Retail Prices API before Phase 0 is approved)

| Item | Expected per month |
|---|---|
| Core apps (Container Apps, scale to zero, light use) | NZ$0 (inside the free grant) |
| Azure SQL free offer, Cosmos DB free tier, Bastion Developer, Entra ID Free, Policy, RBAC, budgets | NZ$0 |
| Storage for backups (under 1 GB, cool tier after 30 days) and Key Vault operations | under NZ$0.50 |
| Log Analytics (small daily cap) and at most 5 alert rules | under NZ$1.50 |
| Reaper A (serverless timer) and its storage | under NZ$0.20 |
| **Lab allowance** (VMs, load balancer, App Service slots, registry, private endpoints, backup) | **at most NZ$5** |
| Reserve (never planned against) | about NZ$3 |
| **Total** | **at most NZ$10** |

## 15. Answers to the builder check (2026-12-22; Claude's calls unless marked)

- **A dedicated subscription is required, not just preferred.** Phase 0 step 1 is a read-only check script the owner runs
  after `az login`: it reports the account and offer type (free trial, pay-as-you-go, student), billing currency, whether
  the owner holds Owner on the subscription and Global Administrator in the directory, and whether a spending limit
  exists. The owner then creates (or names) an empty subscription used only for this project, guided step by step. The
  NZ$10 budget, the policies and the reapers' delete rights are scoped to that subscription, so nothing can touch another
  project and other projects' spend cannot trigger these alerts. If the directory belongs to an employer or school (no
  Global Administrator), the Entra ID items move to Microsoft Learn sandboxes and the owner is told before anything else.
- **The owner runs the one-off bootstrap.** Creating the GitHub OIDC app registration, its federated credentials and role
  assignments is itself an AZ-104 topic: the builder writes a documented, idempotent bootstrap script and lab notes; the
  owner runs it under their own `az login`. Phase 0's workflows reach master only through a pull request the owner
  approves (the repo rule: commit, push and tag stay owner-gated). Scheduled workflows run only from the default branch,
  so Reaper B and the daily summary are proven after that merge; Reaper A is proven before it.
- **Branch:** cloud work starts on a new branch from master (`feat/cloud-phase0`), never on the video branch.
- **Demo data only** for the whole learning project (section 7). Sales sent to the cloud never include customer names,
  addresses, phone numbers, notes, payment references or the staff PIN hash; backups uploaded are demo backups.
- **Product strategy:** `docs/LIFETIME_PRODUCT_STRATEGY.md` says not to add cloud to the till before the local core is
  proven. This design keeps that: the till is unchanged and the cloud work is an optional companion and a learning track.
  The owner's request of 2026-12-22 is recorded in that document as a dated note ("cloud learning track: separate
  companion app, demo data, till unchanged"); moving any cloud feature into the till stays a future owner decision.
- **Left to the builder:** the private channel for the daily summary, the reaper host, daylight-saving handling for the
  8 pm summary, image visibility in GitHub's registry, and which IDs are secrets versus variables in public logs.

## 16. Price check (2026-12-22, Azure Retail Prices API in NZD, Australia East)

Checked by Claude after approval; it confirms the NZ$10 month and adds two traps the policies now block.
- Confirmed cheap: small Linux VMs NZ$0.012-0.024/hour (B1ls, B1s, B2pts v2, B2ats v2); Standard SSD E1 disk NZ$0.74/month;
  Standard public IP NZ$0.009/hour; App Service Linux S1 (deployment slots) NZ$0.22/hour; Container Registry Basic NZ$0.30/day;
  Log Analytics first 5 GB/month free; Functions Flex Consumption free up to 100,000 GB-seconds and 250,000 executions a
  month (the guard uses 512 MB instances, about 15,000 GB-seconds); email NZ$0.0005 each; metric alerts mostly free or
  cents. All AZ-104 labs together: about NZ$3-4 if each runs 1-2 hours; the always-on part about NZ$0.50-1.50 a month.
- Trap 1, blocked by Policy: a Container Apps environment with a dedicated workload profile, planned maintenance or an
  environment private endpoint adds NZ$0.1825/hour each (about NZ$133/month). Only the Consumption profile is allowed.
- Trap 2: the Azure Backup protected-instance fee is monthly (VM NZ$18.25, vaulted Blob or Files NZ$26.46) and daily
  proration is not confirmed, so no backup vault is used in the project and backup labs are refused by the cost gate
  (section 8, phase 5). A backup lab is allowed later only if a bill proves daily proration (owner decision).
- Log-search alert rules cost NZ$0.91-5.48/month depending on frequency: at most one, at 15 minutes or slower.
- Load balancer and private endpoint prices are resolved by exact meter in Phase 0 Task 4; until then the cost gate refuses
  any lab that needs them.

## 17. Decisions made while building Phase 0 (2026-12-22; Claude's calls under the owner's hand-over)

Recorded here so later phases build on them (full reasoning in the Phase 0 ledger).
- Cost data lags hours and a budget alert may not reach its function: Reaper A checks month-to-date itself every hour
  and applies the 60% and 80% actions on its own; the budget alerts are the second path (section 6, point 5).
- A new subscription can take up to 48 hours before cost data and budgets work; budget proofs wait for that. Without
  cost data the time-based reapers still work and the cost gate refuses rather than allows.
- Lab spend is counted by resource-group name (`rg-pe-lab-*`), because resource tags are not inherited from the group.
- Policy is an allow-list first: custom definitions kept in the repo (allowed resource types, VM sizes, locations, lab
  expiry tag) plus explicit denials, so unknown cost traps are refused by default; no built-in definition IDs typed from
  memory. Container Apps may use only the Consumption workload profile.
- Prices: the cost gate uses the highest price among a meter's tiers (never a free-grant NZ$0 row), looks up the region
  then "Global", and refuses ambiguous matches.
- The emergency stop runs per level (labs, core), in the background, and deletes any group with a proven lab identity
  whatever its expiry; it never runs on a web request's time limit.
- The daily summary never shows "none" for something it could not read: it says UNAVAILABLE or UNKNOWN and flags it.
- Alerts reach the owner by email first, then by a GUARD-ALERT log line watched by one log-search alert; GitHub runs
  that cannot alert fail visibly. A day's alert counts as sent only after a channel succeeded.
- `pe-lab up` refuses new labs once month-to-date reaches 60%; a lab without a cost estimate needs `--manual`, lasts at
  most 2 hours and is recorded as unestimated.
- GitHub sign-in to Azure: federated credentials for both the name-based and the newer immutable GitHub subject formats;
  two identities - an approval-gated deploy identity and an unattended reaper identity with only lab and cost rights.
- PSRule for Azure and actionlint run on GitHub's runners, not on the owner's PC.

## 18. After the build: evidence pack and showcase mode (owner proposal, 2026-12-25)

The owner's plan: once everything (product, cloud phases, videos) is 100% ready, collect all the proof, then stop all
cloud usage permanently, and bring the whole cloud part back up about one hour before a demo or showcase. Refined by
Claude:
- **Evidence pack (kept forever, costs nothing):** for every phase - redacted screenshots and screen recordings,
  what-if and deployment outputs, policy compliance results, KQL query results, reaper and emergency-stop logs, the cost
  ledger and Cost Management exports, test results - in `docs/cloud/evidence/` (redacted: no subscription/tenant IDs,
  emails or keys; a check enforces it) with an index linking each exam objective to its proof.
- **Always kept (NZ$0):** the empty project subscription, Entra users/groups, the GitHub OIDC identities, Azure Policy
  definitions and assignments, the budget and its alerts. They cost nothing and keep the account safe.
- **Removed after the build:** every resource that can cost money (apps, databases, storage, logs, email service, the
  guard's Functions) by one command, `Stop-Showcase.ps1`, which then proves nothing billable is left.
- **`Start-Showcase.ps1 --hours 3`:** redeploys everything from Bicep, seeds the demo data, runs health checks and smoke
  tests, and prints the dashboard link, in under an hour. The showcase environment is tagged with an expiry like a lab,
  so if the owner forgets to stop it after the demo, the reapers remove it automatically.
- **Redeploy traps handled in the scripts:** Key Vault and Log Analytics soft-delete (purge on stop, or unique names per
  start), the one Cosmos DB free-tier account per subscription, the SQL free-offer database limit.
- **A monthly rehearsal:** an automated start, check and stop once a month (a few cents), so Azure changes (retired API
  versions, new policy rules) are caught long before a real demo. The recorded videos remain the fallback if Azure has
  an outage during a showcase.
