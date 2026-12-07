# Owner Trust Slice (v2.80.0) - Design

Approved by the owner on 2026-11-30 ("Great implement ..."). Builds on v2.79.0 (`f5cfa05`).
Strategy reference: `docs/LIFETIME_PRODUCT_STRATEGY.md` sections 11.4, 13.2, 13.4 (FR-012, FR-014, FR-015, FR-019).

## Why
Today a void records no reason or time, Delete erases evidence permanently, receipts carry a hardcoded shop
name with no address/phone/GST number and cannot be reprinted, and backups are a bare file list with no warning
when they stop. An owner cannot trust what happened to money and orders.

## Goals
1. **Voids and removals are explained.** Void requires a reason (Customer cancelled / Wrong order / Payment
   problem / Test order / Other + note); reason and time are stored and shown in details and the history CSV.
   "Delete Order" becomes **"Remove Order"**: reason required, PIN always re-asked (when a PIN is set), the order
   gets status `Removed`, is hidden from the history list unless "Show removed" is ticked, and is excluded from
   every report (reports already count only `Active`). Nothing is erased by the app any more.
2. **Shop details on receipts + reprint.** Settings gain Shop Name, Shop Address, Shop Phone, GST Number (GST
   number optional; when given it must be 8 or 9 digits and is stored as `12-345-678` / `123-456-789`). Every
   receipt header prints them. Order History gains **Reprint Receipt** (button + right-click): a receipt rebuilt
   from the saved order, marked `REPRINT` (or `VOIDED` / `REMOVED`), offering Save / Copy / Print.
3. **Backup status is visible.** Settings shows "Last backup: today / yesterday / N days ago - K kept" plus the
   folder; it warns when there is no backup or none dated today or yesterday. The main window's status bar shows
   the same warning when backups are out of date.

## Non-goals
Per-staff identity on actions (one shared PIN today); end-of-day cash-up; FREESHIP governance; amount paid/change
on reprints (not stored); checking NZ receipt law (owner confirms with an accountant).

## Data
Migration `0006_AddOrderStatusAuditAndShopDetails` (idempotent): `Orders.StatusReason TEXT` and
`Orders.StatusChangedAt TEXT` (nullable); `INSERT OR IGNORE` Settings `ShopName = 'Pizza Express New Zealand'`,
`ShopAddress = ''`, `ShopPhone = ''`, `GstNumber = ''`. Legacy rows load with null reason/time.

## Approaches
| Option | Trade-off | Decision |
|---|---|---|
| A. Reason + time columns on `Orders`; soft "Removed" status | One small migration; reports untouched (they count `Active`) | **Chosen** |
| B. Separate audit-log table | Full history of changes, but more schema and UI for a single shared PIN | Later, with staff identity |
| C. Keep hard delete behind a fresh PIN | Still destroys evidence | Rejected |

## Decided
- `OrderStatuses` constants `Active`, `Voided`, `Removed`.
- `IOrderRepository`: `VoidOrder(id, reason = null)` stamps reason/time; `RemoveOrder(id, reason)`;
  `Search(text, from, to, includeRemoved = false)`. `Delete` stays in the repository (legacy/tests) but no UI calls it.
- `ReasonDialog` (modal, returns the reason text; OK disabled until a reason is chosen, "Other" needs a note).
  `OrderHistoryForm.ReasonPrompt` is an internal seam (tests set it).
- `ShopDetails` model + `ShopDetails.FromSettings`; `ReceiptWriter(ShopDetails)` header; `ReceiptWriter.BuildReprint(OrderRecord)`.
- `ReceiptPrinter.ShowPreview(owner, text, documentName)` extracted from `Form1` and reused by history reprint.
- `DatabaseBackupService.GetBackupStatus(dataDir, today)` -> `BackupStatus` (last backup date from the
  `orders_auto_yyyyMMdd.db` file name, count, folder, `IsStale`, `Describe(today)`).
