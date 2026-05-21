# OrderConfirmationService Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Extract validation and total-computation logic from `Form1.btnConfirmOrder_Click` into a focused `OrderConfirmationService`, shrinking Form1 and making the business rules independently testable.

**Architecture:** `OrderConfirmationService` owns: accepting `IEnumerable<OrderItem>`, calling `IOrderValidator.ValidateOrder`, computing subtotal/tax/totalDue, and returning a typed `OrderConfirmationResult`. `Form1` continues to own all control-reading, ListView manipulation, and UI rendering. A new `BuildOrderItemsFromListView` private static helper replaces the two existing inline ListView-read loops.

**Tech Stack:** C# 7.3, .NET Framework 4.8, MSTest 3.3.1, NSubstitute 5.1.0. Test runner: `scripts\Run-Tests.ps1` (vstest.console.exe only -- never `dotnet test`).

---

## File Map

| Action | File | Responsibility |
|--------|------|----------------|
| Create | `WindowsFormsApplication3/Services/IOrderConfirmationService.cs` | Interface + `OrderConfirmationResult` class |
| Create | `WindowsFormsApplication3/Services/OrderConfirmationService.cs` | Implementation |
| Create | `PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs` | 9 pure unit tests |
| Modify | `WindowsFormsApplication3/Form1.cs` | Add field, wire constructor, add helper, replace inline logic |
| Modify | `WindowsFormsApplication3/Properties/AssemblyInfo.cs` | Bump version 2.63.0 -> 2.64.0 |
| Modify | `CHANGELOG.md` | Add v2.64.0 entry |

---

### Task 1: Define `IOrderConfirmationService` and `OrderConfirmationResult`

**Files:**
- Create: `WindowsFormsApplication3/Services/IOrderConfirmationService.cs`
- Create (test stubs only): `PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs`

- [ ] **Step 1: Write failing tests for `OrderConfirmationResult` factories**

Create `PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs`:

```csharp
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using System.Collections.Generic;
using WindowsFormsApplication3.Models;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class OrderConfirmationServiceTests
    {
        // ---- Test 9: factory methods (no service needed) ----

        [TestMethod]
        public void Failed_And_Succeeded_FactoriesSetFieldsCorrectly()
        {
            var failed = OrderConfirmationResult.Failed("No pizza");
            Assert.IsFalse(failed.IsValid);
            Assert.AreEqual("No pizza", failed.ErrorMessage);
            Assert.AreEqual(0m, failed.Subtotal);
            Assert.AreEqual(0m, failed.Tax);
            Assert.AreEqual(0m, failed.TotalDue);

            var ok = OrderConfirmationResult.Succeeded(10m, 1.5m, 11.5m);
            Assert.IsTrue(ok.IsValid);
            Assert.IsNull(ok.ErrorMessage);
            Assert.AreEqual(10m,   ok.Subtotal);
            Assert.AreEqual(1.5m,  ok.Tax);
            Assert.AreEqual(11.5m, ok.TotalDue);
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

```powershell
cd "c:\Users\vhora\Downloads\pizzaorderingsystemc (4)\PizzaOrderingSystemC#"
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: compile error -- `OrderConfirmationResult` does not exist yet.

- [ ] **Step 3: Create `IOrderConfirmationService.cs`**

Create `WindowsFormsApplication3/Services/IOrderConfirmationService.cs`:

```csharp
using System.Collections.Generic;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    public interface IOrderConfirmationService
    {
        OrderConfirmationResult Confirm(IEnumerable<OrderItem> items);
    }

    public sealed class OrderConfirmationResult
    {
        public bool    IsValid      { get; private set; }
        public string  ErrorMessage { get; private set; }
        public decimal Subtotal     { get; private set; }
        public decimal Tax          { get; private set; }
        public decimal TotalDue     { get; private set; }

        private OrderConfirmationResult() { }

        public static OrderConfirmationResult Failed(string errorMessage)
            => new OrderConfirmationResult { IsValid = false, ErrorMessage = errorMessage };

        public static OrderConfirmationResult Succeeded(decimal subtotal, decimal tax, decimal totalDue)
            => new OrderConfirmationResult
            {
                IsValid  = true,
                Subtotal = subtotal,
                Tax      = tax,
                TotalDue = totalDue,
            };
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 509 tests -- 508 existing + 1 new factory test passing. No failures.

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/IOrderConfirmationService.cs" "PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs"
git commit -m "task1: add IOrderConfirmationService + OrderConfirmationResult; factory tests"
```

---

### Task 2: Implement `OrderConfirmationService` -- null input and validator-fail paths

**Files:**
- Create: `WindowsFormsApplication3/Services/OrderConfirmationService.cs`
- Modify: `PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs`

- [ ] **Step 1: Write failing tests for constructor null-guard, null items, and validator fail**

Add to the `OrderConfirmationServiceTests` class (inside the existing `{}`):

```csharp
        // ---- Test 1: constructor null guard ----

        [TestMethod]
        public void Constructor_NullValidator_Throws()
        {
            Assert.ThrowsException<System.ArgumentNullException>(
                () => new OrderConfirmationService(null));
        }

        // ---- Test 2: null items treated as empty ----

        [TestMethod]
        public void Confirm_NullItems_TreatedAsEmpty_ValidatorReceivesEmptyList()
        {
            var validator = Substitute.For<IOrderValidator>();
            validator.ValidateOrder(Arg.Any<List<OrderItem>>())
                     .Returns(new ValidationResult { IsValid = true });

            var svc = new OrderConfirmationService(validator);
            svc.Confirm(null);

            validator.Received(1).ValidateOrder(
                Arg.Is<List<OrderItem>>(x => x.Count == 0));
        }

        // ---- Test 3: validator fails -> Failed result with propagated message ----

        [TestMethod]
        public void Confirm_WhenValidatorFails_ReturnsFailedResult_WithErrorMessage()
        {
            var validator = Substitute.For<IOrderValidator>();
            validator.ValidateOrder(Arg.Any<List<OrderItem>>())
                     .Returns(new ValidationResult { IsValid = false, ErrorMessage = "No pizza" });

            var svc    = new OrderConfirmationService(validator);
            var result = svc.Confirm(new List<OrderItem>());

            Assert.IsFalse(result.IsValid);
            Assert.AreEqual("No pizza", result.ErrorMessage);
            Assert.AreEqual(0m, result.Subtotal);
            Assert.AreEqual(0m, result.Tax);
            Assert.AreEqual(0m, result.TotalDue);
        }
```

- [ ] **Step 2: Run tests to verify they fail**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: compile error -- `OrderConfirmationService` does not exist yet.

- [ ] **Step 3: Create `OrderConfirmationService.cs`**

Create `WindowsFormsApplication3/Services/OrderConfirmationService.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using WindowsFormsApplication3.Config;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    public sealed class OrderConfirmationService : IOrderConfirmationService
    {
        private readonly IOrderValidator _validator;

        public OrderConfirmationService(IOrderValidator validator)
        {
            _validator = validator ?? throw new ArgumentNullException("validator");
        }

        public OrderConfirmationResult Confirm(IEnumerable<OrderItem> items)
        {
            var list   = new List<OrderItem>(items ?? Enumerable.Empty<OrderItem>());
            var result = _validator.ValidateOrder(list);
            if (!result.IsValid)
                return OrderConfirmationResult.Failed(result.ErrorMessage);

            decimal subtotal = ComputeSubtotal(list);
            decimal tax      = Math.Round(subtotal * AppConfig.TaxRate, 2);
            return OrderConfirmationResult.Succeeded(subtotal, tax, subtotal + tax);
        }

        private static decimal ComputeSubtotal(List<OrderItem> items)
        {
            decimal sum = 0m;
            foreach (var item in items)
                sum += item.TotalPrice;
            return sum;
        }
    }
}
```

- [ ] **Step 4: Run tests to verify they pass**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 511 tests passing (508 + 3 new). No failures.

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/OrderConfirmationService.cs" "PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs"
git commit -m "task2: implement OrderConfirmationService; null/validator-fail tests"
```

---

### Task 3: Tests for correct item count, subtotal, tax, TotalDue, and happy-path IsValid

**Files:**
- Modify: `PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs`

- [ ] **Step 1: Write the remaining 5 tests**

Add to the `OrderConfirmationServiceTests` class:

```csharp
        // ---- Shared setup helper ----

        private static IOrderValidator HappyValidator()
        {
            var v = Substitute.For<IOrderValidator>();
            v.ValidateOrder(Arg.Any<List<OrderItem>>())
             .Returns(new ValidationResult { IsValid = true });
            return v;
        }

        // ---- Test 4: validator receives correct item count ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_ValidatorReceivesCorrectItemCount()
        {
            var validator = HappyValidator();
            var svc       = new OrderConfirmationService(validator);

            var items = new List<OrderItem>
            {
                new OrderItem("Pizza Margherita", 1, 10m),
                new OrderItem("Coke - Can",       2,  2m),
            };

            svc.Confirm(items);

            validator.Received(1).ValidateOrder(
                Arg.Is<List<OrderItem>>(x => x.Count == 2));
        }

        // ---- Test 5: subtotal is sum of TotalPrice ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_SubtotalIsSumOfTotalPrices()
        {
            // OrderItem.TotalPrice = Math.Round(UnitPrice * Max(Qty,1), 2)
            // item1: 1 * 10.00 = 10.00, item2: 2 * 2.00 = 4.00 -> subtotal = 14.00
            var svc    = new OrderConfirmationService(HappyValidator());
            var items  = new List<OrderItem>
            {
                new OrderItem("Pizza Margherita", 1, 10m),
                new OrderItem("Coke - Can",       2,  2m),
            };
            var result = svc.Confirm(items);

            Assert.AreEqual(14m, result.Subtotal);
        }

        // ---- Test 6: tax is Math.Round(subtotal * TaxRate, 2) ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_TaxIsRoundedAtTwoDp()
        {
            // subtotal = 14.00, TaxRate = 0.15 -> 2.10 (exact; still tests rounding path)
            var svc    = new OrderConfirmationService(HappyValidator());
            var items  = new List<OrderItem>
            {
                new OrderItem("Pizza Margherita", 1, 10m),
                new OrderItem("Coke - Can",       2,  2m),
            };
            var result = svc.Confirm(items);

            decimal expected = Math.Round(14m * WindowsFormsApplication3.Config.AppConfig.TaxRate, 2);
            Assert.AreEqual(expected, result.Tax);
        }

        // ---- Test 7: TotalDue = Subtotal + Tax ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_TotalDueIsSubtotalPlusTax()
        {
            var svc    = new OrderConfirmationService(HappyValidator());
            var items  = new List<OrderItem>
            {
                new OrderItem("Pizza Margherita", 1, 10m),
                new OrderItem("Coke - Can",       2,  2m),
            };
            var result = svc.Confirm(items);

            Assert.AreEqual(result.Subtotal + result.Tax, result.TotalDue);
        }

        // ---- Test 8: happy path IsValid true, ErrorMessage null ----

        [TestMethod]
        public void Confirm_WhenValidatorSucceeds_IsValidTrueAndErrorMessageNull()
        {
            var svc    = new OrderConfirmationService(HappyValidator());
            var items  = new List<OrderItem> { new OrderItem("Pizza Margherita", 1, 10m) };
            var result = svc.Confirm(items);

            Assert.IsTrue(result.IsValid);
            Assert.IsNull(result.ErrorMessage);
        }
```

- [ ] **Step 2: Run tests to verify they pass**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 516 tests passing (509 + 5 new + 2 already added from Task 2 = 516 total from 508 baseline + 8 new). No failures.

> Note: total should be 508 + 9 new tests = 517 once all 9 are in. At this point Task 2 added 3 and Task 1 added 1, so 508 + 1 + 3 + 5 = 517.

- [ ] **Step 3: Commit**

```powershell
git add "PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs"
git commit -m "task3: add remaining 5 OrderConfirmationService tests (subtotal, tax, TotalDue, IsValid)"
```

---

### Task 4: Form1 integration -- field, constructor wiring, helper, and `btnConfirmOrder_Click`

**Files:**
- Modify: `WindowsFormsApplication3/Form1.cs`

This task has no new tests. The existing 508 smoke tests plus the 9 pure unit tests together validate the integration. You are only refactoring Form1 -- zero behavior change.

- [ ] **Step 1: Add `_confirmationService` field to Form1**

In `Form1.cs`, locate the field declarations block (around line 17-30). Add after the existing service fields (e.g., after `_checkout`):

```csharp
private readonly IOrderConfirmationService _confirmationService;
```

- [ ] **Step 2: Wire service in the production constructor**

In `Form1.cs`, locate the production constructor (the `public Form1()` overload that calls `InitializeComponent()`). After the line `_checkout = new CheckoutWorkflowService(new PromoEngine(), _validator);`, add:

```csharp
_confirmationService = new OrderConfirmationService(_validator);
```

- [ ] **Step 3: Wire service in the internal test constructor**

In `Form1.cs`, locate the `internal Form1(...)` constructor. Change its signature to accept an optional `IOrderConfirmationService confirmationService` parameter and wire it:

The current signature is approximately:
```csharp
internal Form1(IOrderRepository repo, ICartService cart, ISettingsRepository settings, bool showReceiptDialogs)
```

Change to:
```csharp
internal Form1(IOrderRepository repo, ICartService cart, ISettingsRepository settings, bool showReceiptDialogs, IOrderConfirmationService confirmationService = null)
```

After the existing `_checkout = new CheckoutWorkflowService(...)` assignment, add:
```csharp
_confirmationService = confirmationService ?? new OrderConfirmationService(_validator);
```

- [ ] **Step 4: Add `BuildOrderItemsFromListView` private static helper**

Locate an appropriate place in Form1.cs among the other private static helpers. Add:

```csharp
private static List<OrderItem> BuildOrderItemsFromListView(ListView listView)
{
    var items = new List<OrderItem>();
    foreach (ListViewItem lvi in listView.Items)
    {
        decimal lineTotal; decimal.TryParse(lvi.SubItems[2].Text, out lineTotal);
        int     qty;       int.TryParse(lvi.SubItems[1].Text, out qty);
        decimal unitPrice = lineTotal / Math.Max(qty, 1);
        items.Add(new OrderItem(lvi.Text, qty, unitPrice));
    }
    return items;
}
```

- [ ] **Step 5: Replace inline validation + totals in `btnConfirmOrder_Click`**

Locate `btnConfirmOrder_Click`. It currently ends with inline validation (checking `lvOrder.Items.Count == 0`) and manual subtotal/tax arithmetic. Replace that section -- everything after the `AddSideIfChecked` calls and before the control-assignment block -- with the service call and dispatch:

```csharp
var confirmation = _confirmationService.Confirm(BuildOrderItemsFromListView(lvOrder));

if (!confirmation.IsValid)
{
    lvOrder.Items.Clear();
    MessageBox.Show(confirmation.ErrorMessage, "Order Error");
    return;
}

txtSubtotal.Text = confirmation.Subtotal.ToString("C2", CurrencyCulture);
txtTax.Text      = confirmation.Tax.ToString("C2", CurrencyCulture);
txtTotalDue.Text = confirmation.TotalDue.ToString("C2", CurrencyCulture);
ResetValidatedPayment(clearAmountPaid: true, resetAmountDue: true);
UpdateStatusBar();
tabControl1.SelectTab("tabPage2");
```

- [ ] **Step 6: Replace inline ListView loop in `btnSubmitOrder_Click`**

Locate `btnSubmitOrder_Click`. It contains an inline loop that reads `lvOrder.Items` to build an `OrderItem` list. Replace that loop with:

```csharp
var orderItems = BuildOrderItemsFromListView(lvOrder);
```

Then update the downstream usage to use `orderItems` instead of the variable name the loop produced.

- [ ] **Step 7: Add `using` directive for `OrderItem` if not present**

In `Form1.cs`, ensure `using WindowsFormsApplication3.Models;` is present at the top. Also ensure `using System.Collections.Generic;` is present (needed for `List<OrderItem>` in the helper return type).

- [ ] **Step 8: Build and run all tests**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 517 tests passing. No failures. If there are compile errors, fix them before proceeding.

- [ ] **Step 9: Commit**

```powershell
git add "WindowsFormsApplication3/Form1.cs"
git commit -m "task4: wire OrderConfirmationService into Form1; add BuildOrderItemsFromListView helper"
```

---

### Task 5: Version bump, CHANGELOG, release validation, tag, and push

**Files:**
- Modify: `WindowsFormsApplication3/Properties/AssemblyInfo.cs`
- Modify: `CHANGELOG.md`

- [ ] **Step 1: Bump version in AssemblyInfo.cs**

In `WindowsFormsApplication3/Properties/AssemblyInfo.cs`, change:

```csharp
[assembly: AssemblyVersion("2.63.0.0")]
[assembly: AssemblyFileVersion("2.63.0.0")]
```

to:

```csharp
[assembly: AssemblyVersion("2.64.0.0")]
[assembly: AssemblyFileVersion("2.64.0.0")]
```

- [ ] **Step 2: Add CHANGELOG entry**

Open `CHANGELOG.md` and prepend a new entry at the top of the list (below the `# Changelog` header):

```markdown
## [v2.64.0] - 2026-05-21

### Added
- `OrderConfirmationService` + `IOrderConfirmationService` + `OrderConfirmationResult` (new `Services/IOrderConfirmationService.cs`, `Services/OrderConfirmationService.cs`)
- `BuildOrderItemsFromListView(ListView)` private static helper in Form1 (replaces two inline ListView-read loops)
- 9 pure unit tests in `OrderConfirmationServiceTests` (517 total)

### Changed
- `Form1.btnConfirmOrder_Click`: inline validation + subtotal/tax arithmetic replaced with `_confirmationService.Confirm(...)` call
- `Form1.btnSubmitOrder_Click`: inline ListView-read loop replaced with `BuildOrderItemsFromListView(lvOrder)`
- `Form1` internal constructor: accepts optional `IOrderConfirmationService confirmationService` parameter
```

- [ ] **Step 3: Run full validation suite**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 517 tests passing.

- [ ] **Step 4: Run Release build and tests**

```powershell
dotnet build WindowsFormsApplication3.sln --configuration Release --no-restore -v minimal
.\scripts\Run-Tests.ps1 -Configuration Release
```

Expected: build succeeds, 517 tests passing.

- [ ] **Step 5: Run coverage gate**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug -ResultsDirectory ".\TestResults" -LogFileName "results.trx" -CollectCoverage -CoverageOutput ".\TestResults\coverage.xml"
.\scripts\Check-Coverage.ps1 -CoverageXml ".\TestResults\coverage.xml" -PackageFilter "WindowsFormsApplication3" -MinLineRate 0.75
```

Expected: coverage gate passes (threshold 75%, actual ~97%).

- [ ] **Step 6: Build portable package and smoke test**

```powershell
.\scripts\Package-PortableRelease.ps1 -Configuration Release
.\scripts\Test-PortablePackage.ps1 -PackagePath .\artifacts\PizzaExpress-*-portable.zip
```

Expected: package created and smoke test passes.

- [ ] **Step 7: Commit version bump and changelog**

```powershell
git add "WindowsFormsApplication3/Properties/AssemblyInfo.cs" "CHANGELOG.md"
git commit -m "v2.64.0: extract OrderConfirmationService from Form1; 9 new tests (517 total)"
```

- [ ] **Step 8: Tag and push**

```powershell
git tag v2.64.0
git push origin master
git push origin v2.64.0
```

Expected: CI triggers on tag push. Verify green with:

```powershell
gh run list --workflow=build-and-test.yml --limit 3
```

---

## Self-Review

**Spec coverage:**
- Interface + result class (spec Section "Interface and Result Class"): Task 1 - covered
- Implementation (spec Section "Implementation"): Task 2 + Task 3 - covered
- Form1 `_confirmationService` field + constructor wiring (spec "New injected field and constructor wiring"): Task 4 Steps 1-3 - covered
- `BuildOrderItemsFromListView` helper (spec same section): Task 4 Step 4 - covered
- `btnConfirmOrder_Click` refactor (spec "btnConfirmOrder_Click after extraction"): Task 4 Step 5 - covered
- `btnSubmitOrder_Click` inline loop replacement (spec "btnSubmitOrder_Click also replaces..."): Task 4 Step 6 - covered
- 9 tests matching spec table (spec Section "Tests"): Tasks 1-3 produce exactly 9 tests - covered
- Version bump + CHANGELOG: Task 5 - covered

**Placeholder scan:** No TBD/TODO. All code steps show exact code. All commands show exact paths.

**Type consistency:**
- `OrderConfirmationResult` used in Task 1 (define) and Tasks 2-3 (test) and Task 4 (consume) - consistent
- `IOrderConfirmationService.Confirm(IEnumerable<OrderItem>)` defined in Task 1, implemented in Task 2, consumed in Task 4 - consistent
- `BuildOrderItemsFromListView(ListView)` returns `List<OrderItem>` in Task 4 Step 4, consumed in Steps 5 and 6 - consistent
- `ValidationResult { IsValid, ErrorMessage }` - matches confirmed fields from codebase
- `IOrderValidator.ValidateOrder(List<OrderItem>)` - matches confirmed signature from codebase
