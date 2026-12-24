# Cloud Phase 2 (storage and backup) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** cover AZ-104 "Implement and manage storage" for cents: a backup storage account for the till's (demo) backups
with every protection and access method the exam asks about, plus Azure Files, AzCopy, object replication and
redundancy - automated, explained, and proven in the evidence pack.

**Architecture:** Bicep for the always-on backup account in `rg-pe-core` and for short storage labs in `rg-pe-lab-*`;
scripts for access methods (SAS types, stored access policies, key rotation, identity access) and AzCopy uploads of demo
backup files; each step writes redacted evidence to `docs/cloud/evidence/phase-2/`.

**Spec:** `docs/superpowers/specs/2026-12-22-azure-cloud-design.md` (sections 8 phase 2, 9, 13, 16, 17, 18).
**Starts after** Phase 1. **Decided here (Claude, 2026-12-25):** the Cloud Connector app is built once, in Phase 3,
together with the API that issues its upload links; Phase 2 uploads demo backups with AzCopy and scripts.

## Global Constraints

- Phase 0 rules stay binding; add to the Policy allow-list only this phase's types (blob services, containers, file
  services and shares, management policies, object replication policies, immutability policies), each with tier rules
  and golden tests: Standard_LRS only for the always-on account (ZRS/GRS only inside a 1-hour redundancy lab, then
  deleted), no premium accounts or shares, no Archive tier with high-priority rehydrate, **no locked immutability
  policies anywhere** (a locked policy makes data undeletable, so a lab could never be cleaned up - only unlocked,
  time-based retention in labs).
- Demo data only: the uploaded files are demo backups from `C:\PizzaExpressDemo\...`, never the real shop database.
- Expected cost: the always-on account under NZ$0.20/month (a few MB); each lab under NZ$0.10 for its 1-2 hours.

## Review Focus

1. A storage lab that enables soft delete, versioning or retention must still be fully deletable by the reapers (test the
   teardown against each protection).
2. Every SAS created is the narrowest that works (container scope, write or read only, short expiry, HTTPS only) and is
   never printed in full to public logs or committed.
3. Lifecycle rules can never move data into a tier whose reads or early deletion cost more than the budget allows.
4. Key rotation never leaves the guard's own storage (Phase 0 tables) without a working credential (the guard uses its
   managed identity, not keys - verify).
5. AzCopy and scripts refuse to upload from the real data folder (`%APPDATA%\PizzaExpress`).

---

### Task 1: The backup account and its protections
**Files:** `cloud/phase2/backup-storage.bicep`, policy updates + tests, `cloud/labs/phase-2-backup-storage.md`.
- [ ] Standard_LRS account in rg-pe-core: private `backups` container, blob soft delete (7 days), container soft delete,
  versioning, change feed and point-in-time restore (7 days), lifecycle (cool after 30 days, delete after 90), secure
  transfer and TLS 1.2 minimum, public access off; upload three demo backups with AzCopy; a point-in-time restore drill
  in a lab copy. Commit `cloud: phase 2 backup storage and protections`.

### Task 2: Access methods
**Files:** `cloud/phase2/Show-StorageAccess.ps1`, lab notes.
- [ ] Account SAS vs service SAS vs user-delegation SAS (each created, used once, expired); a stored access policy and
  revoking a SAS through it; access key rotation (key 2 then key 1) with nothing depending on keys; identity access with
  "Storage Blob Data Contributor" for a Phase 1 group; storage firewall allowing only the owner's current IP during the
  lab, then reset. Commit `cloud: phase 2 storage access methods`.

### Task 3: Azure Files, object replication and redundancy labs
**Files:** `cloud/phase2/files-lab.bicep`, `cloud/phase2/replication-lab.bicep`, lab notes.
- [ ] An Azure Files share (transaction optimised) with a snapshot and restore; object replication between two lab
  accounts; a 1-hour redundancy lab comparing LRS/ZRS/GRS settings (failover explained, not triggered); identity-based
  access for Azure Files (Entra Kerberos / AD DS) explained in the notes and done in a Learn sandbox if it needs a
  domain. Commit `cloud: phase 2 files, replication and redundancy labs`.

### Task 4: Evidence, coverage and costs
- [ ] Evidence index for phase 2; coverage matrix rows for the three storage skill groups; the cost ledger with each
  lab's estimate and actual cost; commit `cloud: phase 2 evidence and coverage`.
