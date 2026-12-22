# Pizza Express Cloud: learning AZ-104 and AZ-305 on the real product - design

Date: 2026-12-22. Owner: Arsh. Status: draft for owner approval.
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

- **Owner dashboard (real):** the till can send each finished sale to a small cloud service; the owner signs in on a phone
  and sees today's sales, the week, and the end-of-day cash-up summaries.
- **Cloud backup (real):** the till uploads its daily backup to Azure storage; old backups move to cheaper storage tiers.
- **Online ordering (design only):** customers ordering on a website is designed in the AZ-305 document but not built:
  real customers and payments are out of scope for a learning budget.

## 3. Goals, non-goals, anti-goals

Goals
1. Every AZ-104 skill group and AZ-305 objective is covered by something built, a short lab, a design chapter, or (only
   where none of those is possible within the budget) a free Microsoft Learn sandbox exercise - tracked in a coverage
   matrix (section 9) that lists each item and how it was covered.
2. Spending stays at or under **NZ$10 in any calendar month**, with nothing left running by mistake (section 6).
3. The till keeps its promise: it works fully offline; cloud features are **off by default** and switched on in Settings;
   a cloud failure never blocks taking an order or payment.
4. Everything is code: infrastructure in Bicep, deploys through GitHub Actions with OpenID Connect (no stored Azure
   passwords or keys), every lab started and stopped by one command.

Non-goals: online ordering for real customers; card payments; production support for other shops; Kubernetes (AKS) kept
running; the exam itself (pair this with the free Microsoft Learn paths and practice assessments).

Anti-goals (a failure even if it works)
- Any resource left running past its expiry, or a month over NZ$10.
- Deleting anything that is not part of this project (the subscription may hold other projects).
- Any secret, key, password, connection string, subscription ID or personal email committed to the public repo.
- Breaking the till's offline behaviour, its money rules or its existing 867 tests.
- Long-lived storage keys or admin credentials stored on the shop PC.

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
5. **Budget backstop (NZ$10/month):** alerts by email at 25%, 50%, 75% and 90% of actual spend and at 100% of forecast;
   at **60% actual** an action group triggers the reapers' emergency mode (delete every lab now); at **80% actual** it also
   stops the core apps (scale to zero and stop) until the owner turns them back on. If the subscription type offers a
   spending limit (free credit subscriptions), it stays on.
6. **A daily evening summary (8 pm New Zealand time)** reaches the owner privately (email or phone, never the public repo):
   what is running, when each lab expires, month-to-date spend and the month's forecast, and any resource group in the
   subscription that is not part of this project but is costing money.
7. **Proof before trust:** Phase 0 ends only when a test lab is created, left alone, deleted by each reaper on its own, a
   policy denial is shown for an expensive resource, and a test budget alert reaches the owner.

## 7. Architecture (the built, one-shop version)

```
 Shop PC (till, offline-first)            Azure (rg-pe-core, free tiers)
 - sales outbox (local queue)   --HTTPS-> API (Container Apps, scale to zero) --> Azure SQL (free offer): sales
 - backup upload (opt-in)       --SAS --> Blob storage (backups, lifecycle tiers, soft delete, versioning)
                                          Owner dashboard (Container Apps or Static Web Apps) <- owner signs in (Entra ID)
                                          Key Vault (secrets via managed identity)   Cosmos DB free tier: menu catalogue
                                          Log Analytics + Application Insights       Storage queue: sync events
 GitHub Actions (OIDC): build, deploy, labs up/down, reaper B          Reaper A (timer) + budget + policies (Phase 0)
```

- The till stores each finished sale in a local outbox and sends it when online; failures retry later and never block
  checkout. Turning the feature off stops all sending. The till identifies itself with a per-shop device key from a
  pairing code shown on the dashboard, stored encrypted with Windows' per-user protection (DPAPI) and revocable from the
  dashboard. Backups upload with short-lived, write-only access links (SAS) issued by the API; no storage key on the PC.
- Till changes follow the repo's rules: tests first, CHANGELOG, a versioned release, coverage gate unchanged or higher.

## 8. Phases (each gets its own short plan when reached)

0. Guardrails (section 6) - nothing else deploys until it is proven.
1. Identity and governance: management group and subscription layout, resource groups, tags, RBAC (built-in and one custom
   role), Entra users and groups (owner, staff, an accountant guest), locks, Policy, budgets.
2. Storage and cloud backup: storage account, access (SAS, stored access policies, identity-based), redundancy choices,
   lifecycle, soft delete, versioning, a file share for exported reports; the till's opt-in backup upload.
3. Core app: Bicep modules, container image build (GitHub's free registry for always-on; Azure Container Registry in a lab),
   Container Apps (revisions, traffic split, jobs for database upgrades and nightly summaries), Key Vault, managed
   identity, Azure SQL free offer, OIDC deploy with a smoke test; the till's opt-in sales sync and the owner dashboard.
4. Networking: virtual network and subnets, network security and application security groups, private endpoints and
   private DNS for SQL and storage, a hub-and-spoke peering lab, public DNS, a load balancer lab, Bastion Developer,
   Network Watcher.
5. Monitoring and recovery: Log Analytics, Application Insights, log queries, alerts and action groups, dashboards; a backup
   vault for blobs, SQL point-in-time restore drill, VM backup and failover as labs.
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
| Implement backup and recovery | Built + lab (phase 5) |

AZ-305 (4 areas, 12 objectives): each objective is a chapter of the phase 7 document - logging and monitoring;
authentication and authorization; governance; relational data; semi-structured and unstructured data; data integration;
backup and disaster recovery; high availability; compute; application architecture; migrations; network solutions.
Where the one-shop build demonstrates a decision, the chapter links to it.

## 10. Deliverables

`cloud/infra/` (Bicep modules), `cloud/api/`, `cloud/dashboard/`, `cloud/shared/` (netstandard2.0 contracts),
`.github/workflows/` (deploy, lab up/down, reaper, daily summary), `cloud/labs/<name>.md` (steps, expected cost, what the
exam asks, teardown), `docs/cloud/az-305-architecture.md`, `docs/cloud/coverage-matrix.md`, `docs/cloud/cost-ledger.md`
(each lab's estimated and actual cost), and the till's opt-in cloud features with tests.

## 11. Decided by Claude (owner may override) and left to the builder

Claude's calls: approach A; dashboard + backup real, online ordering on paper; Australia East; GitHub's registry for
always-on images; the guardrail thresholds (60% labs off, 80% core off); default lab length 2 h, maximum 8 h; reapers
every 15 minutes (Azure) and hourly (GitHub); the daily summary at 8 pm NZ time; device-key pairing and DPAPI on the till.
Left to the builder: the reaper hosting (any free-tier serverless timer), the private channel for the daily summary,
dashboard hosting (Container Apps or Static Web Apps), exact Policy definitions, and lab contents.

Owner actions: sign in to Azure again; confirm the alert email (kept out of the repo).
