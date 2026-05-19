# Receipt Options Dialog — Design Spec

**Date:** 2026-05-19
**Target version:** v2.63.0
**Status:** Approved — ready for implementation planning

---

## Goal

Extract the ~40-line inline receipt options dialog from `Form1.btnSubmitOrder_Click` into a dedicated `ReceiptOptionsDialog : Form` in `WindowsFormsApplication3/Forms/`. The extraction improves maintainability, gives the dialog a real home, and makes its behavior independently testable — without changing any receipt, pricing, persistence, or checkout logic.

---

## Scope

**In scope:**
- New `ReceiptOptionsDialog.cs` in `WindowsFormsApplication3/Forms/`
- New `ReceiptOptionsDialogTests.cs` in `PizzaExpress.Tests/Tests/`
- Replace the inline dialog block in `Form1.btnSubmitOrder_Click` (lines 872–912) with a single `ShowForReceipt(...)` call
- Version bump to v2.63.0 + CHANGELOG entry

**Out of scope:**
- Receipt text formatting (stays in `OrderSubmissionService`)
- Order persistence (stays in `IOrderRepository`)
- `PrintReceipt` implementation (stays in `Form1`)
- `RecalculateLiveTotal`, `ValidateDrinkQuantities`, or any other Form1 responsibility
- Designer file (hand-coded form only)

---

## Architecture

### Boundary

`ReceiptOptionsDialog` owns: button layout, button wiring, invoking the supplied actions, and closing itself after a successful action. It does not own receipt building, persistence, pricing, or printing implementation.

`Form1` retains: `PrintReceipt(string)`, the `IReceiptWriter` field, and all receipt text construction. It passes what the dialog needs via constructor arguments.

### File layout

```
WindowsFormsApplication3/
  Forms/
    ReceiptOptionsDialog.cs        ← new

PizzaExpress.Tests/Tests/
  ReceiptOptionsDialogTests.cs    ← new
```

---

## Form Structure

```csharp
// WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs
internal sealed class ReceiptOptionsDialog : Form
{
    internal Button BtnSave   { get; }
    internal Button BtnCopy   { get; }
    internal Button BtnPrint  { get; }
    internal Button BtnSkip   { get; }

    internal ReceiptOptionsDialog(
        string receiptText,
        IReceiptWriter receiptWriter,
        Action<string> printReceipt,
        Action<string> copyReceipt)
    {
        // ArgumentNullException for all four parameters
        // Layout: 4 buttons, no designer file
        // Wiring: each button calls RunAndClose(() => action(receiptText))
        //         Skip calls this.Close() directly
    }

    // Executes action; only closes if action does not throw
    private void RunAndClose(Action action)
    {
        action();
        Close();
    }

    public static void ShowForReceipt(
        IWin32Window owner,
        string receiptText,
        IReceiptWriter receiptWriter,
        Action<string> printReceipt,
        Action<string> copyReceipt)
    {
        using (var dlg = new ReceiptOptionsDialog(
            receiptText, receiptWriter, printReceipt, copyReceipt))
        {
            dlg.ShowDialog(owner);
        }
    }
}
```

**Key rules:**
- All four constructor parameters throw `ArgumentNullException` if null. Empty `receiptText` is allowed.
- `RunAndClose` calls `Close()` only after the action returns without throwing. A throwing action leaves the dialog open so the operator can retry.
- `BtnSkip` calls `this.Close()` directly (no action to run).
- Button fields are `internal` for direct test access. No public fields, no designer file.
- C# 7.3 compatible — no `using var`, no target-typed `new`.

---

## Form1 Integration

The inline dialog block (lines 872–912 of `Form1.cs`) is replaced with:

```csharp
ReceiptOptionsDialog.ShowForReceipt(
    this,
    receiptText,
    _receiptWriter,
    printReceipt: PrintReceipt,
    copyReceipt: text => Clipboard.SetText(text));
```

- The call sits inside the existing `showReceiptDialogs` guard — no change to that conditional.
- `using WindowsFormsApplication3.Forms;` added to `Form1.cs` only if the namespace is not already imported.
- No other changes to `Form1`.
- Net change: ~40 lines removed, ~5 lines added.

---

## Tests

**Class:** `ReceiptOptionsDialogTests` — `[DoNotParallelize]`, `[TestClass]`

All tests run inside `WinFormsTestHelper.RunInSta(...)` for apartment-state consistency.

| # | Test name | What it verifies |
|---|-----------|-----------------|
| 1 | `Constructor_NullReceiptText_Throws` | `ArgumentNullException` for null `receiptText` |
| 2 | `Constructor_NullReceiptWriter_Throws` | `ArgumentNullException` for null `receiptWriter` |
| 3 | `Constructor_NullPrintReceipt_Throws` | `ArgumentNullException` for null `printReceipt` |
| 4 | `Constructor_NullCopyReceipt_Throws` | `ArgumentNullException` for null `copyReceipt` |
| 5 | `Buttons_HaveExpectedLabels` | Button `.Text` matches Save / Copy to Clipboard / Print Preview / Skip |
| 6 | `BtnSkip_ClosesDialog_WithoutInvokingAnyAction` | Skip closes form; none of the injected actions were called |
| 7 | `BtnSave_InvokesReceiptWriter_SaveReceiptAs` | NSubstitute `IReceiptWriter`; `BtnSave.PerformClick()`; assert `SaveReceiptAs(receiptText)` was called |
| 8 | `BtnCopy_InvokesCopyAction_WithReceiptText` | Tracking `Action<string>`; `BtnCopy.PerformClick()`; assert called with receipt text |
| 9 | `BtnPrint_InvokesPrintAction_WithReceiptText` | Tracking `Action<string>`; `BtnPrint.PerformClick()`; assert called with receipt text |
| 10 | `BtnCopy_WhenActionThrows_DoesNotCloseDialog` | Throwing `copyReceipt`; `BtnCopy.PerformClick()` (catch if needed); assert `form.Visible` or `!form.IsDisposed` |

Test 10 should be skipped (`[Ignore]` with a note) if WinForms swallows the exception in a way that makes the assertion unreliable in headless CI. The test documents intent even if skipped.

**Approach for tests 6–10:**
- Instantiate `ReceiptOptionsDialog` directly via `internal` constructor.
- Call `form.Show()` + `WinFormsTestHelper.PumpEvents()` before clicking.
- Use `BtnX.PerformClick()` for click simulation (buttons are `internal`, no reflection needed).
- Use NSubstitute for `IReceiptWriter` (test 7).
- No clipboard calls in tests (tests 8–10 use injected tracking actions).

**Form1 integration:** The existing `Form1_SubmitOrder_WhenRepoThrows_CatchLogsAndContinues` smoke test (with `showReceiptDialogs: false`) continues to cover the submit path. No new Form1-level smoke test is required.

---

## Non-Goals / Guardrails

- Do not add receipt formatting, persistence, or pricing logic to `ReceiptOptionsDialog`.
- Do not call `Clipboard.SetText()` in tests.
- Do not use a designer file.
- Do not return a result enum — the dialog is fire-and-forget, matching current behavior.
- Do not depend on `Form1` from within `ReceiptOptionsDialog`; print is passed as `Action<string>`.
- Do not skip the `showReceiptDialogs` guard in Form1.
