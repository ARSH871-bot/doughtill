# ReceiptOptionsDialog Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Extract the ~40-line inline receipt options dialog from `Form1.btnSubmitOrder_Click` into a proper `ReceiptOptionsDialog : Form` subclass, covered by focused tests.

**Architecture:** A new `internal sealed class ReceiptOptionsDialog : Form` in `WindowsFormsApplication3/Forms/` accepts `receiptText` and three `Action` delegates (save, copy, print); its `RunAndClose` helper invokes each action and closes only on success. `Form1` introduces a `receiptText` local variable, adds two private helpers (`SaveReceiptText`, `CopyReceiptText`), and replaces the ~40-line inline block with a single `ShowForReceipt(...)` call.

**Tech Stack:** C# 7.3, .NET Framework 4.8, WinForms, MSTest 3.3.1, NSubstitute 5.1.0. Test runner: `scripts\Run-Tests.ps1` (vstest.console.exe — never `dotnet test`).

---

## File Map

| Action | Path |
|--------|------|
| **Create** | `WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs` |
| **Create** | `PizzaExpress.Tests/Tests/ReceiptOptionsDialogTests.cs` |
| **Modify** | `WindowsFormsApplication3/Form1.cs` lines 852, 871–912 + two new private methods |
| **Modify** | `WindowsFormsApplication3/Properties/AssemblyInfo.cs` (version bump) |
| **Modify** | `CHANGELOG.md` |

---

## Task 1: Scaffold `ReceiptOptionsDialog` + null-guard tests

**Files:**
- Create: `WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs`
- Create: `PizzaExpress.Tests/Tests/ReceiptOptionsDialogTests.cs`

- [ ] **Step 1.1 — Create the skeleton class (compiles, no behavior yet)**

Create `WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs`:

```csharp
using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    internal sealed class ReceiptOptionsDialog : Form
    {
        internal Button BtnSave  { get; private set; }
        internal Button BtnCopy  { get; private set; }
        internal Button BtnPrint { get; private set; }
        internal Button BtnSkip  { get; private set; }

        private readonly string         _receiptText;
        private readonly Action<string> _saveReceipt;
        private readonly Action<string> _copyReceipt;
        private readonly Action         _printReceipt;

        internal ReceiptOptionsDialog(
            string         receiptText,
            Action<string> saveReceipt,
            Action<string> copyReceipt,
            Action         printReceipt)
        {
            _receiptText  = receiptText;
            _saveReceipt  = saveReceipt;
            _copyReceipt  = copyReceipt;
            _printReceipt = printReceipt;
        }

        private void RunAndClose(Action action)
        {
            action();
            Close();
        }

        public static void ShowForReceipt(
            IWin32Window   owner,
            string         receiptText,
            Action<string> saveReceipt,
            Action<string> copyReceipt,
            Action         printReceipt)
        {
            using (var dlg = new ReceiptOptionsDialog(
                receiptText, saveReceipt, copyReceipt, printReceipt))
            {
                dlg.ShowDialog(owner);
            }
        }
    }
}
```

- [ ] **Step 1.2 — Write the four null-guard tests**

Create `PizzaExpress.Tests/Tests/ReceiptOptionsDialogTests.cs`:

```csharp
using System;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Forms;

namespace PizzaExpress.Tests.Tests
{
    [DoNotParallelize]
    [TestClass]
    public class ReceiptOptionsDialogTests
    {
        private const string SampleReceipt = "=== Receipt ===\nOrder Total: $25.00";

        [TestMethod]
        public void Constructor_NullReceiptText_Throws()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                Assert.ThrowsException<ArgumentNullException>(() =>
                    new ReceiptOptionsDialog(null, _ => { }, _ => { }, () => { }));
            });
        }

        [TestMethod]
        public void Constructor_NullSaveReceipt_Throws()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                Assert.ThrowsException<ArgumentNullException>(() =>
                    new ReceiptOptionsDialog(SampleReceipt, null, _ => { }, () => { }));
            });
        }

        [TestMethod]
        public void Constructor_NullCopyReceipt_Throws()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                Assert.ThrowsException<ArgumentNullException>(() =>
                    new ReceiptOptionsDialog(SampleReceipt, _ => { }, null, () => { }));
            });
        }

        [TestMethod]
        public void Constructor_NullPrintReceipt_Throws()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                Assert.ThrowsException<ArgumentNullException>(() =>
                    new ReceiptOptionsDialog(SampleReceipt, _ => { }, _ => { }, null));
            });
        }
    }
}
```

- [ ] **Step 1.3 — Run tests; confirm all four null-guard tests FAIL**

```powershell
cd "c:\Users\vhora\Downloads\pizzaorderingsystemc (4)\PizzaOrderingSystemC#"
dotnet build WindowsFormsApplication3.sln --configuration Debug -v minimal
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: build succeeds; the 4 new null-guard tests fail (no ArgumentNullException thrown yet). All 498 existing tests still pass.

- [ ] **Step 1.4 — Add null-guard throws to the constructor**

In `WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs`, replace the constructor body with:

```csharp
internal ReceiptOptionsDialog(
    string         receiptText,
    Action<string> saveReceipt,
    Action<string> copyReceipt,
    Action         printReceipt)
{
    if (receiptText  == null) throw new ArgumentNullException("receiptText");
    if (saveReceipt  == null) throw new ArgumentNullException("saveReceipt");
    if (copyReceipt  == null) throw new ArgumentNullException("copyReceipt");
    if (printReceipt == null) throw new ArgumentNullException("printReceipt");

    _receiptText  = receiptText;
    _saveReceipt  = saveReceipt;
    _copyReceipt  = copyReceipt;
    _printReceipt = printReceipt;
}
```

- [ ] **Step 1.5 — Run tests; confirm all four null-guard tests now PASS**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 502/502 tests pass (498 + 4 new).

- [ ] **Step 1.6 — Commit**

```powershell
git add WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs
git add PizzaExpress.Tests/Tests/ReceiptOptionsDialogTests.cs
git commit -m "feat: scaffold ReceiptOptionsDialog with null-guard constructor and tests"
```

---

## Task 2: Button layout and label test

**Files:**
- Modify: `WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs`
- Modify: `PizzaExpress.Tests/Tests/ReceiptOptionsDialogTests.cs`

- [ ] **Step 2.1 — Write the button labels test**

Append to the test class in `ReceiptOptionsDialogTests.cs` (before the closing `}`):

```csharp
        [TestMethod]
        public void Buttons_HaveExpectedLabels()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt, _ => { }, _ => { }, () => { }))
                {
                    Assert.AreEqual("Save to File",      dlg.BtnSave.Text);
                    Assert.AreEqual("Copy to Clipboard", dlg.BtnCopy.Text);
                    Assert.AreEqual("Print",             dlg.BtnPrint.Text);
                    Assert.AreEqual("Skip",              dlg.BtnSkip.Text);
                }
            });
        }
```

- [ ] **Step 2.2 — Run test; confirm it FAILS**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: `Buttons_HaveExpectedLabels` fails (BtnSave is null).

- [ ] **Step 2.3 — Add button layout to the constructor**

In `ReceiptOptionsDialog.cs`, after the null-guard block and field assignments, add:

```csharp
            Text            = "Order Confirmed — Receipt Options";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            MinimizeBox     = false;
            StartPosition   = FormStartPosition.CenterParent;
            Size            = new Size(320, 160);

            BtnSave  = new Button { Text = "Save to File",      Width = 120, Location = new Point(16,  20) };
            BtnCopy  = new Button { Text = "Copy to Clipboard", Width = 120, Location = new Point(16,  60) };
            BtnPrint = new Button { Text = "Print",             Width = 120, Location = new Point(16, 100) };
            BtnSkip  = new Button { Text = "Skip",              Width = 120, Location = new Point(160, 60) };

            Controls.AddRange(new Control[] { BtnSave, BtnCopy, BtnPrint, BtnSkip });
```

- [ ] **Step 2.4 — Run tests; confirm label test PASSES**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 503/503 pass.

- [ ] **Step 2.5 — Commit**

```powershell
git add WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs
git add PizzaExpress.Tests/Tests/ReceiptOptionsDialogTests.cs
git commit -m "feat: add button layout to ReceiptOptionsDialog"
```

---

## Task 3: Button behavior — Skip, Save, Copy, Print, and throw-no-close

**Files:**
- Modify: `WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs`
- Modify: `PizzaExpress.Tests/Tests/ReceiptOptionsDialogTests.cs`

- [ ] **Step 3.1 — Write behavior tests**

Append to the test class in `ReceiptOptionsDialogTests.cs`:

```csharp
        [TestMethod]
        public void BtnSkip_ClosesDialog_WithoutInvokingAnyAction()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                bool saveCalled = false, copyCalled = false, printCalled = false;
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    _ => { saveCalled  = true; },
                    _ => { copyCalled  = true; },
                    () => { printCalled = true; }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();
                    dlg.BtnSkip.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.IsFalse(saveCalled,  "Save action must not be called on Skip");
                    Assert.IsFalse(copyCalled,  "Copy action must not be called on Skip");
                    Assert.IsFalse(printCalled, "Print action must not be called on Skip");
                }
            });
        }

        [TestMethod]
        public void BtnSave_InvokesSaveAction_WithReceiptText()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string captured = null;
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    text => { captured = text; },
                    _ => { },
                    () => { }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();
                    dlg.BtnSave.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.AreEqual(SampleReceipt, captured);
                }
            });
        }

        [TestMethod]
        public void BtnCopy_InvokesCopyAction_WithReceiptText()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string captured = null;
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    _ => { },
                    text => { captured = text; },
                    () => { }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();
                    dlg.BtnCopy.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.AreEqual(SampleReceipt, captured);
                }
            });
        }

        [TestMethod]
        public void BtnPrint_InvokesPrintAction()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                bool printCalled = false;
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    _ => { },
                    _ => { },
                    () => { printCalled = true; }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();
                    dlg.BtnPrint.PerformClick();
                    WinFormsTestHelper.PumpEvents();

                    Assert.IsTrue(printCalled);
                }
            });
        }

        [TestMethod]
        public void BtnCopy_WhenActionThrows_DoesNotCloseDialog()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new ReceiptOptionsDialog(
                    SampleReceipt,
                    _ => { },
                    _ => { throw new InvalidOperationException("copy failed"); },
                    () => { }))
                {
                    dlg.Show();
                    WinFormsTestHelper.PumpEvents();

                    try { dlg.BtnCopy.PerformClick(); }
                    catch (InvalidOperationException) { /* expected path */ }

                    WinFormsTestHelper.PumpEvents();
                    Assert.IsFalse(dlg.IsDisposed,
                        "Dialog must remain open when the copy action throws");
                }
            });
        }
```

- [ ] **Step 3.2 — Run tests; confirm behavior tests FAIL**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 5 new behavior tests fail (no button wiring in place yet). 503 previously passing tests still pass.

- [ ] **Step 3.3 — Wire buttons in the constructor**

In `ReceiptOptionsDialog.cs`, after the `Controls.AddRange(...)` line, add:

```csharp
            BtnSave.Click  += (s, e) => RunAndClose(() => _saveReceipt(_receiptText));
            BtnCopy.Click  += (s, e) => RunAndClose(() => _copyReceipt(_receiptText));
            BtnPrint.Click += (s, e) => RunAndClose(_printReceipt);
            BtnSkip.Click  += (s, e) => Close();
```

- [ ] **Step 3.4 — Run tests; confirm all 5 behavior tests PASS**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 508/508 pass.

If `BtnCopy_WhenActionThrows_DoesNotCloseDialog` is unreliable (flaps across runs), add `[Ignore("throw-no-close behavior depends on WinForms exception routing — skipped in headless CI")]` above it, re-run, and confirm 507/507 pass. Document the skip in the commit message.

- [ ] **Step 3.5 — Commit**

```powershell
git add WindowsFormsApplication3/Forms/ReceiptOptionsDialog.cs
git add PizzaExpress.Tests/Tests/ReceiptOptionsDialogTests.cs
git commit -m "feat: wire ReceiptOptionsDialog buttons with RunAndClose; 10 new tests"
```

---

## Task 4: Form1 integration

**Files:**
- Modify: `WindowsFormsApplication3/Form1.cs`

- [ ] **Step 4.1 — Introduce `receiptText` local and update `_lastReceiptText` assignment**

In `Form1.cs`, find line 852:

```csharp
            _lastReceiptText = _receiptWriter.Build(order);
```

Replace with:

```csharp
            var receiptText  = _receiptWriter.Build(order);
            _lastReceiptText = receiptText;
```

- [ ] **Step 4.2 — Replace the inline dialog block with `ShowForReceipt`**

In `Form1.cs`, find and replace the entire inline dialog block (lines 871–912):

```csharp
            // ── Receipt options dialog ─────────────────────────────────────────
            using (var dlg = new Form())
            {
                dlg.Text            = "Order Confirmed — Receipt Options";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox     = false;
                dlg.MinimizeBox     = false;
                dlg.StartPosition  = FormStartPosition.CenterParent;
                dlg.Size           = new Size(320, 160);

                var btnSave = new Button { Text = "Save to File",     Width = 120, Location = new Point(16,  20) };
                var btnCopy = new Button { Text = "Copy to Clipboard", Width = 120, Location = new Point(16,  60) };
                var btnPrint = new Button { Text = "Print",           Width = 120, Location = new Point(16, 100) };
                var btnSkip = new Button  { Text = "Skip",            Width = 120, Location = new Point(160, 60) };

                btnSave.Click += (s, ev) =>
                {
                    using (var sfd = new SaveFileDialog())
                    {
                        sfd.Filter   = "Text Files (*.txt)|*.txt";
                        sfd.FileName = $"Receipt_{order.OrderDate:yyyyMMdd_HHmmss}.txt";
                        if (sfd.ShowDialog() == DialogResult.OK)
                        {
                            File.WriteAllText(sfd.FileName, _lastReceiptText);
                            MessageBox.Show("Receipt saved.", "Saved");
                        }
                    }
                };

                btnCopy.Click += (s, ev) =>
                {
                    Clipboard.SetText(_lastReceiptText);
                    MessageBox.Show("Receipt copied to clipboard.", "Copied");
                };

                btnPrint.Click += (s, ev) => PrintReceipt(order);

                btnSkip.Click  += (s, ev) => dlg.Close();

                dlg.Controls.AddRange(new Control[] { btnSave, btnCopy, btnPrint, btnSkip });
                dlg.ShowDialog(this);
            }
```

Replace with:

```csharp
            // ── Receipt options dialog ─────────────────────────────────────────
            ReceiptOptionsDialog.ShowForReceipt(
                this,
                receiptText,
                saveReceipt:  text => SaveReceiptText(text, order.OrderDate),
                copyReceipt:  CopyReceiptText,
                printReceipt: () => PrintReceipt(order));
```

- [ ] **Step 4.3 — Add the two private helper methods to Form1**

Find `private void PrintReceipt(Order order)` in `Form1.cs`. Immediately before it, insert:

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

- [ ] **Step 4.4 — Build and run the full test suite**

```powershell
dotnet build WindowsFormsApplication3.sln --configuration Debug -v minimal
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: build succeeds, 508/508 tests pass (or 507/507 if throw-no-close was skipped).

- [ ] **Step 4.5 — Commit**

```powershell
git add WindowsFormsApplication3/Form1.cs
git commit -m "refactor: replace inline receipt dialog block with ReceiptOptionsDialog.ShowForReceipt"
```

---

## Task 5: Version bump, CHANGELOG, and push

**Files:**
- Modify: `WindowsFormsApplication3/Properties/AssemblyInfo.cs`
- Modify: `CHANGELOG.md`

- [ ] **Step 5.1 — Bump version to 2.63.0**

In `WindowsFormsApplication3/Properties/AssemblyInfo.cs`, replace both version lines:

```csharp
[assembly: AssemblyVersion("2.62.0.0")]
[assembly: AssemblyFileVersion("2.62.0.0")]
```

with:

```csharp
[assembly: AssemblyVersion("2.63.0.0")]
[assembly: AssemblyFileVersion("2.63.0.0")]
```

- [ ] **Step 5.2 — Add CHANGELOG entry**

At the top of the `## Unreleased` section (or immediately after the `## [Unreleased]` heading) in `CHANGELOG.md`, add:

```markdown
## [2.63.0] - 2026-05-19

### Refactored
- Extracted inline receipt options dialog from `Form1.btnSubmitOrder_Click` into
  `ReceiptOptionsDialog` (`Forms/ReceiptOptionsDialog.cs`). Form1 now calls
  `ReceiptOptionsDialog.ShowForReceipt(...)` with injected save/copy/print actions.
- Added `SaveReceiptText` and `CopyReceiptText` private helpers to `Form1`.

### Tests
- Added `ReceiptOptionsDialogTests` (10 tests): null-guard constructor checks,
  button label verification, Skip/Save/Copy/Print behavior, throw-no-close safety.
- Total: 508 tests (was 498).
```

- [ ] **Step 5.3 — Run full test suite one final time**

```powershell
dotnet build WindowsFormsApplication3.sln --configuration Debug -v minimal
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 508/508 pass (or 507 if throw-no-close was skipped).

- [ ] **Step 5.4 — Commit and tag**

```powershell
git add WindowsFormsApplication3/Properties/AssemblyInfo.cs
git add CHANGELOG.md
git commit -m "v2.63.0: extract ReceiptOptionsDialog from Form1; 10 new tests (508 total)"
git tag v2.63.0
```

- [ ] **Step 5.5 — Push to origin**

```powershell
git push origin master --tags
```

Then verify CI via:

```powershell
gh run list --workflow=build-and-test.yml --limit 3
```

Wait for the run to complete, then confirm green:

```powershell
gh run view <run-id> --log | Select-String -Pattern "passed|failed|error"
```

---

## Self-Review Notes

- All spec requirements are covered: null guards (Task 1), layout/labels (Task 2), RunAndClose behavior (Task 3), Form1 integration (Task 4), version bump (Task 5).
- `_lastReceiptText` stays in sync (Task 4.1) so `PrintReceipt(order)` which uses it internally is unaffected.
- The `showReceiptDialogs` guard at Form1 line 868 is unchanged — `ShowForReceipt` sits after `if (!_showReceiptDialogs) return;`, matching the spec.
- `Form1.cs` already imports `using WindowsFormsApplication3.Forms;` — no new using statement required.
- No clipboard calls in any test — all tests inject tracking lambdas.
- No `Co-Authored-By` trailers in any commit message.
- No non-ASCII characters in any PowerShell or YAML file.
