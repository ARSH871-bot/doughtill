# Receipt Options Dialog — Design Spec

**Date:** 2026-05-19
**Target version:** v2.63.0
**Status:** Approved — ready for implementation planning

---

## Goal

Extract the ~40-line inline receipt options dialog from `Form1.btnSubmitOrder_Click` (lines 872–912) into a dedicated `ReceiptOptionsDialog : Form` in `WindowsFormsApplication3/Forms/`. The extraction improves maintainability, gives the dialog a real home, and makes its behavior independently testable — without changing receipt formatting, pricing, persistence, or checkout logic.

---

## Scope

**In scope:**
- New `ReceiptOptionsDialog.cs` in `WindowsFormsApplication3/Forms/`
- New `ReceiptOptionsDialogTests.cs` in `PizzaExpress.Tests/Tests/`
- Replace the inline dialog block in `Form1.btnSubmitOrder_Click` (lines 872–912) with a single `ShowForReceipt(...)` call
- Optionally extract a small `SaveReceiptText(string text, DateTime orderDate)` private helper in `Form1` to keep the save lambda readable
- Version bump to v2.63.0 + CHANGELOG entry

**Out of scope:**
- Receipt text formatting (stays in `OrderSubmissionService`)
- Order persistence (stays in `IOrderRepository`)
- `PrintReceipt(Order)` implementation (stays in `Form1` — signature unchanged)
- `RecalculateLiveTotal`, `ValidateDrinkQuantities`, or any other Form1 responsibility
- Designer file (hand-coded form only)
- `IReceiptWriter` interface changes

---

## Architecture

### Boundary

`ReceiptOptionsDialog` owns: button layout, button wiring, invoking the supplied actions, and closing itself after a successful action. It does not own receipt building, persistence, pricing, printing implementation, or file dialogs.

`Form1` retains: `PrintReceipt(Order)`, the SaveFileDialog+write logic for save, and all receipt text construction. It passes what the dialog needs as delegates.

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
        Action<string> saveReceipt,
        Action<string> copyReceipt,
        Action printReceipt)
    {
        // ArgumentNullException for all four parameters
        // Empty receiptText is allowed
        // Title: "Order Confirmed — Receipt Options"
        // Layout: 4 buttons matching current positions/labels
        // Wiring: Save/Copy use RunAndClose(() => action(receiptText))
        //         Print uses RunAndClose(printReceipt)
        //         Skip calls this.Close() directly
    }

    // Calls action; only closes if action completes without throwing.
    // A throwing action leaves the dialog open for operator recovery.
    private void RunAndClose(Action action)
    {
        action();
        Close();
    }

    public static void ShowForReceipt(
        IWin32Window owner,
        string receiptText,
        Action<string> saveReceipt,
        Action<string> copyReceipt,
        Action printReceipt)
    {
        using (var dlg = new ReceiptOptionsDialog(
            receiptText, saveReceipt, copyReceipt, printReceipt))
        {
            dlg.ShowDialog(owner);
        }
    }
}
```

**Key rules:**
- All four constructor parameters throw `ArgumentNullException` if null. Empty `receiptText` is allowed.
- `RunAndClose` calls `Close()` only after the action returns without throwing. A throwing action leaves the dialog open so the operator can retry or skip.
- `BtnSkip` calls `this.Close()` directly — no action runs.
- Button labels must match current behavior exactly: `"Save to File"`, `"Copy to Clipboard"`, `"Print"`, `"Skip"`.
- Dialog title: `"Order Confirmed — Receipt Options"`.
- Button fields are `internal` for direct test access. No public fields, no designer file.
- C# 7.3 compatible — no `using var`, no target-typed `new`.

**Behavioral note:** Current inline code does not close the dialog after Save/Copy/Print (only Skip closes it). The new `RunAndClose` pattern closes after any successful action. This is an intentional minor UX improvement approved during design review.

---

## Form1 Integration

Before calling the dialog, `btnSubmitOrder_Click` introduces a local for the receipt text and keeps `_lastReceiptText` in sync:

```csharp
var receiptText = _receiptWriter.Build(order);
_lastReceiptText = receiptText;
```

The inline dialog block (lines 872–912 of `Form1.cs`) is then replaced with:

```csharp
ReceiptOptionsDialog.ShowForReceipt(
    this,
    receiptText,
    saveReceipt:  text => SaveReceiptText(text, order.OrderDate),
    copyReceipt:  CopyReceiptText,
    printReceipt: () => PrintReceipt(order));
```

Where `SaveReceiptText` and `CopyReceiptText` are small private helpers extracted in `Form1`:

```csharp
private void SaveReceiptText(string text, DateTime orderDate)
{
    using (var sfd = new SaveFileDialog())
    {
        sfd.Filter   = "Text Files (*.txt)|*.txt";
        sfd.FileName = $"Receipt_{orderDate:yyyyMMdd_HHmmss}.txt";
        if (sfd.ShowDialog() == DialogResult.OK)
        {
            File.WriteAllText(sfd.FileName, text);
            MessageBox.Show("Receipt saved.", "Saved");
        }
    }
}

private void CopyReceiptText(string text)
{
    Clipboard.SetText(text);
    MessageBox.Show("Receipt copied to clipboard.", "Copied");
}
```

`PrintReceipt(Order)` signature is unchanged — `() => PrintReceipt(order)` captures `order` from the enclosing scope. `PrintReceipt` continues to use `_lastReceiptText` internally, which is set just before the dialog is shown.

**Integration rules:**
- Introduce `var receiptText = _receiptWriter.Build(order); _lastReceiptText = receiptText;` immediately before the dialog call, replacing any existing direct assignment to `_lastReceiptText` in that path.
- The `ShowForReceipt` call sits inside the existing `showReceiptDialogs` guard — that conditional is unchanged.
- `using WindowsFormsApplication3.Forms;` added to `Form1.cs` only if not already present.
- No other changes to `Form1` logic.
- Net change to `btnSubmitOrder_Click`: ~40 lines removed, ~8 lines added.

---

## Tests

**Class:** `ReceiptOptionsDialogTests` — `[DoNotParallelize]`, `[TestClass]`

All tests run inside `WinFormsTestHelper.RunInSta(...)` for apartment-state consistency.

| # | Test name | What it verifies |
|---|-----------|-----------------|
| 1 | `Constructor_NullReceiptText_Throws` | `ArgumentNullException` for null `receiptText` |
| 2 | `Constructor_NullSaveReceipt_Throws` | `ArgumentNullException` for null `saveReceipt` |
| 3 | `Constructor_NullCopyReceipt_Throws` | `ArgumentNullException` for null `copyReceipt` |
| 4 | `Constructor_NullPrintReceipt_Throws` | `ArgumentNullException` for null `printReceipt` |
| 5 | `Buttons_HaveExpectedLabels` | `.Text` is `"Save to File"` / `"Copy to Clipboard"` / `"Print"` / `"Skip"` |
| 6 | `BtnSkip_ClosesDialog_WithoutInvokingAnyAction` | Skip closes form; none of the tracking actions were called |
| 7 | `BtnSave_InvokesSaveAction_WithReceiptText` | Tracking `Action<string>`; `BtnSave.PerformClick()`; assert called with receipt text |
| 8 | `BtnCopy_InvokesCopyAction_WithReceiptText` | Tracking `Action<string>`; `BtnCopy.PerformClick()`; assert called with receipt text |
| 9 | `BtnPrint_InvokesPrintAction` | Tracking `Action`; `BtnPrint.PerformClick()`; assert called |
| 10 | `BtnCopy_WhenActionThrows_DoesNotCloseDialog` | Throwing `copyReceipt`; `BtnCopy.PerformClick()` (catch if needed); assert `form.Visible` or `!form.IsDisposed`. Skip with `[Ignore]` and note if unreliable in headless CI. |

**Approach for tests 6–10:**
- Instantiate `ReceiptOptionsDialog` directly via `internal` constructor with tracking lambdas (no `IReceiptWriter` needed).
- Call `form.Show()` + `WinFormsTestHelper.PumpEvents()` before clicking.
- Use `BtnX.PerformClick()` — buttons are `internal`, no reflection needed.
- No clipboard calls in tests (tests 7–9 use injected tracking actions).

**Form1 integration:** The existing `Form1_SubmitOrder_WhenRepoThrows_CatchLogsAndContinues` smoke test (with `showReceiptDialogs: false`) continues to cover the submit path. No new Form1-level smoke test is needed.

---

## Non-Goals / Guardrails

- Do not add receipt formatting, persistence, or pricing logic to `ReceiptOptionsDialog`.
- Do not call `Clipboard.SetText()` in tests.
- Do not use a designer file.
- Do not return a result enum — the dialog is fire-and-forget.
- Do not depend on `Form1` from within `ReceiptOptionsDialog`.
- Do not change `PrintReceipt(Order)` signature.
- Do not skip the `showReceiptDialogs` guard in Form1.
- Do not add `Co-Authored-By` trailers to commits.
- Do not add non-ASCII characters to PowerShell scripts or YAML files.
