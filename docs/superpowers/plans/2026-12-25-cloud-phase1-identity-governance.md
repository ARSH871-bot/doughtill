# Cloud Phase 1 (identity and governance) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** cover AZ-104 "Manage Azure identities and governance" on the Pizza Express project subscription for NZ$0:
Entra ID users and groups (including a guest), role-based access with a custom role, management groups, the policy
"modify" effect with remediation, resource moves, tags and cost views - every step automated, explained in lab notes, and
its proof saved to the evidence pack.

**Architecture:** idempotent PowerShell + Azure CLI scripts and Bicep under `cloud/phase1/`, run through the `pe-lab`
command for anything billable (nothing in this phase is billable); each step writes redacted evidence to
`docs/cloud/evidence/phase-1/`; the coverage matrix and progress tracker are updated per item.

**Spec:** `docs/superpowers/specs/2026-12-22-azure-cloud-design.md` (sections 8 phase 1, 9, 13, 17, 18).
**Starts only after** Phase 0 is proven (Task 7), on a branch from master after the Phase 0 PR merges.

## Global Constraints

- Everything Phase 0 set stays binding: dedicated subscription, the NZ$10 budget, Policy allow-list (add only the types
  this phase uses, with tests), reapers, no IDs/emails/keys in the repo or public logs, owner-gated push/merge.
- Phase 0's `Check-Account` result decides the identity path:
  - **Full tenant admin (personal Microsoft account directory):** build every Entra item for real.
  - **No Global Administrator (school/employer directory):** do the Azure-side items for real (RBAC, custom role, policy,
    moves, tags, costs) and the Entra items in a free Microsoft Learn sandbox, with lab notes saying so.
- Fictional identities only: users "Mia Counter" (staff) and "Sam Accounts" (accountant), groups `PE-Owners`,
  `PE-Staff`, `PE-Accountants`; the guest invite goes to an address the owner names at run time (never committed).
- Premium-licence features (dynamic groups, self-service password reset for users, Conditional Access, PIM) are covered
  in the lab notes and the AZ-305 document, and in a Learn sandbox where one exists - no paid licence is bought.

## Review Focus

1. Re-running any script changes nothing the second time (idempotent) and never removes an assignment it did not create.
2. A role assignment at the wrong scope (subscription instead of a resource group) is caught by a check before it is made.
3. The custom role grants only read actions (no `*` actions, no write/delete), proven by an effective-permission check.
4. The policy "modify" remediation only touches this project's resource groups (rg-pe-*), never another project.
5. Removing a guest or user also removes their role assignments (no orphaned assignments left), checked at teardown.

---

### Task 1: Entra users, groups and a guest
**Files:** `cloud/phase1/New-Identities.ps1`, `cloud/labs/phase-1-identities.md`.
- [ ] Create the two fictional users (random strong passwords written only to the console once, forced change at sign-in),
  the three groups and memberships, and invite the guest; idempotent; `-WhatIf` mode; a teardown that removes them.
- [ ] Evidence: redacted user/group listing and the guest's pending state; lab notes with exam traps (guest vs member,
  assigned vs dynamic groups, license-dependent features) and five practice questions.
- [ ] Commit `cloud: phase 1 identities (users, groups, guest)`.

### Task 2: Role-based access and a custom role
**Files:** `cloud/phase1/rbac.bicep` (+ module), `cloud/phase1/roles/pe-report-reader.json`, `cloud/labs/phase-1-rbac.md`.
- [ ] Built-in assignments: `PE-Owners` Owner on the project subscription (excluding the reaper/deploy identities),
  `PE-Staff` Contributor on a lab resource group only, `PE-Accountants` the custom "Pizza Express Report Reader" role
  (cost and resource-group read only) at subscription scope; check effective access with `az role assignment list` and
  an access check per user; deny-assignment concept in the notes.
- [ ] Commit `cloud: phase 1 role-based access and custom role`.

### Task 3: Management groups, policy modify and remediation
**Files:** `cloud/phase1/governance.bicep`, `cloud/infra/policies/inherit-project-tag.json`, lab notes.
- [ ] Management group `mg-pe-learning` with the project subscription under it; move the allowed-locations assignment
  to that scope (showing inheritance); a "modify" policy that inherits the `project` tag from the resource group, with a
  remediation task run against an untagged test resource in a lab group; compliance results saved as evidence.
- [ ] Commit `cloud: phase 1 management groups and policy remediation`.

### Task 4: Moves, locks, tags and cost views
**Files:** `cloud/phase1/Move-LabResource.ps1`, lab notes.
- [ ] In a lab: move a free resource (a storage account with no data) between two lab groups, show a lock blocking a
  delete and then removed, tag queries, and a saved Cost Management view and budget review; Azure Advisor cost
  recommendations listed (read-only).
- [ ] Coverage matrix rows for the "identities and governance" skill group all marked with their proof; evidence index
  updated; commit `cloud: phase 1 moves, locks, tags and cost views`.
