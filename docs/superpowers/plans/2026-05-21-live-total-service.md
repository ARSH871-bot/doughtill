# LiveTotalService Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Extract live-total accumulation and GST computation from `Form1.RecalculateLiveTotal` into a pure, testable `LiveTotalService`, leaving Form1 responsible only for reading controls and formatting the label.

**Architecture:** `LiveTotalService.Calculate(LiveTotalInputs)` accumulates drink contributions (`Quantity * UnitPrice` where both are positive), side contributions (`SideCount * SideUnitPrice` where price is positive), sums all four components, applies `AppConfig.TaxRate`, and returns an immutable `LiveTotalResult {Subtotal, Tax, Total}`. `Form1` builds the DTO from controls (replacing the inline `DrinkRunning` calls and side-count loop) and formats the label from `result.Total`. No WinForms types enter the service.

**Tech Stack:** C# 7.3, .NET Framework 4.8, MSTest 3.3.1, NSubstitute 5.1.0. Test runner: `scripts\Run-Tests.ps1` (vstest.console.exe -- never `dotnet test`).

---

## File Map

| Action | File | Responsibility |
|--------|------|----------------|
| Create | `WindowsFormsApplication3/Services/ILiveTotalService.cs` | Interface + `LiveTotalInputs` + `LiveDrinkInput` + `LiveTotalResult` |
| Create | `WindowsFormsApplication3/Services/LiveTotalService.cs` | Implementation |
| Create | `PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs` | 9 pure unit tests |
| Modify | `WindowsFormsApplication3/Form1.cs` | Add field, extend constructor, replace `DrinkRunning` with two helpers, rewrite `RecalculateLiveTotal` body |
| Modify | `WindowsFormsApplication3/Properties/AssemblyInfo.cs` | Bump version 2.64.0 -> 2.65.0 |
| Modify | `CHANGELOG.md` | Add v2.65.0 entry |

---

### Task 1: Define types and scaffold null-input test

**Files:**
- Create: `WindowsFormsApplication3/Services/ILiveTotalService.cs`
- Create: `WindowsFormsApplication3/Services/LiveTotalService.cs`
- Create: `PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs`

- [ ] **Step 1: Write failing test for null input**

Create `PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs`:

```csharp
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class LiveTotalServiceTests
    {
        [TestMethod]
        public void Calculate_NullInputs_ReturnsZeroResult()
        {
            var svc    = new LiveTotalService();
            var result = svc.Calculate(null);

            Assert.AreEqual(0m, result.Subtotal);
            Assert.AreEqual(0m, result.Tax);
            Assert.AreEqual(0m, result.Total);
        }
    }
}
```

- [ ] **Step 2: Run to confirm compile error**

```powershell
cd "c:\Users\vhora\Downloads\pizzaorderingsystemc (4)\PizzaOrderingSystemC#"
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: MSBuild error -- `LiveTotalService` and related types do not exist yet.

- [ ] **Step 3: Create `ILiveTotalService.cs` with all companion types**

Create `WindowsFormsApplication3/Services/ILiveTotalService.cs`:

```csharp
using System.Collections.Generic;

namespace WindowsFormsApplication3.Services
{
    public interface ILiveTotalService
    {
        LiveTotalResult Calculate(LiveTotalInputs inputs);
    }

    public sealed class LiveTotalInputs
    {
        public decimal                       StagedSubtotal       { get; set; }
        public decimal                       CurrentPizzaSubtotal { get; set; }
        public IReadOnlyList<LiveDrinkInput> Drinks               { get; set; }
        public int                           SideCount            { get; set; }
        public decimal                       SideUnitPrice        { get; set; }
    }

    public sealed class LiveDrinkInput
    {
        public int     Quantity  { get; set; }
        public decimal UnitPrice { get; set; }
    }

    public sealed class LiveTotalResult
    {
        public decimal Subtotal { get; }
        public decimal Tax      { get; }
        public decimal Total    { get; }

        internal LiveTotalResult(decimal subtotal, decimal tax, decimal total)
        {
            Subtotal = subtotal;
            Tax      = tax;
            Total    = total;
        }
    }
}
```

- [ ] **Step 4: Create minimal `LiveTotalService.cs`**

Create `WindowsFormsApplication3/Services/LiveTotalService.cs`:

```csharp
using System;
using System.Collections.Generic;
using WindowsFormsApplication3.Config;

namespace WindowsFormsApplication3.Services
{
    public sealed class LiveTotalService : ILiveTotalService
    {
        public LiveTotalResult Calculate(LiveTotalInputs inputs)
        {
            if (inputs == null)
                return new LiveTotalResult(0m, 0m, 0m);

            decimal subtotal = inputs.StagedSubtotal + inputs.CurrentPizzaSubtotal;

            if (inputs.Drinks != null)
            {
                foreach (var drink in inputs.Drinks)
                {
                    if (drink != null && drink.Quantity > 0 && drink.UnitPrice > 0)
                        subtotal += drink.Quantity * drink.UnitPrice;
                }
            }

            if (inputs.SideCount > 0 && inputs.SideUnitPrice > 0)
                subtotal += inputs.SideCount * inputs.SideUnitPrice;

            decimal tax = Math.Round(subtotal * AppConfig.TaxRate, 2);
            return new LiveTotalResult(subtotal, tax, subtotal + tax);
        }
    }
}
```

Note: the full implementation is written now so every subsequent test exercises the real code path.

- [ ] **Step 5: Run tests to verify 518 pass**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 518 tests passing (517 existing + 1 new). No failures.

- [ ] **Step 6: Commit**

```powershell
git add "WindowsFormsApplication3/Services/ILiveTotalService.cs" "WindowsFormsApplication3/Services/LiveTotalService.cs" "PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs"
git commit -m "task1: define ILiveTotalService types and LiveTotalService; null-input test"
```

---

### Task 2: Tests for staged subtotal, pizza subtotal, and drink accumulation (tests 2-6)

**Files:**
- Modify: `PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs`

- [ ] **Step 1: Add tests 2-6 to `LiveTotalServiceTests`**

Add inside the `LiveTotalServiceTests` class, after the existing test:

```csharp
        [TestMethod]
        public void Calculate_StagedSubtotal_ContributesToResult()
        {
            var svc    = new LiveTotalService();
            var result = svc.Calculate(new LiveTotalInputs { StagedSubtotal = 10m });

            Assert.AreEqual(10m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_CurrentPizzaSubtotal_ContributesToResult()
        {
            var svc    = new LiveTotalService();
            var result = svc.Calculate(new LiveTotalInputs { CurrentPizzaSubtotal = 15m });

            Assert.AreEqual(15m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_Drinks_AccumulatedByQtyTimesPrice()
        {
            // 2 x $2.00 + 3 x $1.00 = $7.00
            var svc    = new LiveTotalService();
            var drinks = new List<LiveDrinkInput>
            {
                new LiveDrinkInput { Quantity = 2, UnitPrice = 2m },
                new LiveDrinkInput { Quantity = 3, UnitPrice = 1m },
            };
            var result = svc.Calculate(new LiveTotalInputs { Drinks = drinks });

            Assert.AreEqual(7m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_DrinkWithZeroQty_IsIgnored()
        {
            var svc    = new LiveTotalService();
            var drinks = new List<LiveDrinkInput>
            {
                new LiveDrinkInput { Quantity = 0, UnitPrice = 2m },
            };
            var result = svc.Calculate(new LiveTotalInputs { Drinks = drinks });

            Assert.AreEqual(0m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_DrinkWithNonPositiveUnitPrice_IsIgnored()
        {
            var svc    = new LiveTotalService();
            var drinks = new List<LiveDrinkInput>
            {
                new LiveDrinkInput { Quantity = 2, UnitPrice =  0m },
                new LiveDrinkInput { Quantity = 2, UnitPrice = -1m },
            };
            var result = svc.Calculate(new LiveTotalInputs { Drinks = drinks });

            Assert.AreEqual(0m, result.Subtotal);
        }
```

- [ ] **Step 2: Run tests to verify 523 pass**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 523 tests passing (518 + 5 new). No failures.

- [ ] **Step 3: Commit**

```powershell
git add "PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs"
git commit -m "task2: add tests 2-6 for staged subtotal, pizza subtotal, drink accumulation"
```

---

### Task 3: Tests for side accumulation and tax/total verification (tests 7-9)

**Files:**
- Modify: `PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs`

- [ ] **Step 1: Add tests 7-9 to `LiveTotalServiceTests`**

Add inside the `LiveTotalServiceTests` class, after the tests from Task 2:

```csharp
        [TestMethod]
        public void Calculate_Sides_AccumulatedBySideCountTimesPrice()
        {
            // 3 sides at $5.00 each = $15.00
            var svc    = new LiveTotalService();
            var result = svc.Calculate(new LiveTotalInputs
            {
                SideCount     = 3,
                SideUnitPrice = 5m,
            });

            Assert.AreEqual(15m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_NegativeSideUnitPrice_IsIgnored()
        {
            var svc    = new LiveTotalService();
            var result = svc.Calculate(new LiveTotalInputs
            {
                SideCount     = 2,
                SideUnitPrice = -1m,
            });

            Assert.AreEqual(0m, result.Subtotal);
        }

        [TestMethod]
        public void Calculate_TaxAndTotal_CorrectForKnownSubtotal()
        {
            // staged=10, drink: 2 x $2 = 4 => subtotal=14
            // tax = Math.Round(14 * AppConfig.TaxRate, 2)
            // total = subtotal + tax
            var svc    = new LiveTotalService();
            var drinks = new List<LiveDrinkInput>
            {
                new LiveDrinkInput { Quantity = 2, UnitPrice = 2m },
            };
            var result = svc.Calculate(new LiveTotalInputs
            {
                StagedSubtotal = 10m,
                Drinks         = drinks,
            });

            decimal expectedTax = Math.Round(14m * WindowsFormsApplication3.Config.AppConfig.TaxRate, 2);
            Assert.AreEqual(14m,               result.Subtotal);
            Assert.AreEqual(expectedTax,        result.Tax);
            Assert.AreEqual(14m + expectedTax,  result.Total);
        }
```

- [ ] **Step 2: Run tests to verify 526 pass**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 526 tests passing (523 + 3 new). No failures.

- [ ] **Step 3: Commit**

```powershell
git add "PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs"
git commit -m "task3: add tests 7-9 for side accumulation and tax/total verification"
```

---

### Task 4: Form1 integration -- field, constructor, helpers, RecalculateLiveTotal refactor

**Files:**
- Modify: `WindowsFormsApplication3/Form1.cs`

This task has no new tests. The 526 tests from Tasks 1-3 plus the existing smoke tests validate the integration. This is a pure refactor -- zero behavior change.

- [ ] **Step 1: Add `_liveTotalService` field**

In `Form1.cs`, locate the field declarations block. The current last service field is:
```csharp
        private readonly IOrderConfirmationService _confirmationService;
```

Add immediately after it:
```csharp
        private readonly ILiveTotalService _liveTotalService;
```

- [ ] **Step 2: Extend internal constructor**

The current internal constructor signature (line 48) is:
```csharp
        internal Form1(IOrderRepository repo, ICartService cart, ISettingsRepository settings, bool showReceiptDialogs, IOrderConfirmationService confirmationService = null)
```

Change it to:
```csharp
        internal Form1(IOrderRepository repo, ICartService cart, ISettingsRepository settings, bool showReceiptDialogs, IOrderConfirmationService confirmationService = null, ILiveTotalService liveTotalService = null)
```

Add wiring after the `_confirmationService` assignment (currently the last assignment before `InitializeComponent()`):
```csharp
            _liveTotalService    = liveTotalService    ?? new LiveTotalService();
```

The constructor body after this change:
```csharp
        internal Form1(IOrderRepository repo, ICartService cart, ISettingsRepository settings, bool showReceiptDialogs, IOrderConfirmationService confirmationService = null, ILiveTotalService liveTotalService = null)
        {
            _repo               = repo     ?? throw new ArgumentNullException("repo");
            _cart               = cart     ?? throw new ArgumentNullException("cart");
            _settings           = settings; // null-safe: used only for SettingsForm
            _showReceiptDialogs = showReceiptDialogs;
            _logger        = new FileLogger();
            _validator     = new OrderValidator();
            _receiptWriter = new ReceiptWriter();
            _checkout      = new CheckoutWorkflowService(new PromoEngine(), _validator);
            _confirmationService = confirmationService ?? new OrderConfirmationService(_validator);
            _liveTotalService    = liveTotalService    ?? new LiveTotalService();
            InitializeComponent();
        }
```

- [ ] **Step 3: Replace `DrinkRunning` with `BuildDrinkInput` and `AddDrinkIfValid`**

Locate `DrinkRunning` (currently at approximately line 1089):
```csharp
        private static decimal DrinkRunning(CheckBox cb, TextBox tb, decimal unitPrice)
        {
            if (!cb.Checked) return 0m;
            int qty;
            return int.TryParse(tb.Text, out qty) && qty > 0 ? qty * unitPrice : 0m;
        }
```

Delete it entirely and replace with:
```csharp
        private static LiveDrinkInput BuildDrinkInput(CheckBox cb, TextBox tb, decimal unitPrice)
        {
            if (!cb.Checked) return null;
            int qty;
            return int.TryParse(tb.Text, out qty) && qty > 0
                ? new LiveDrinkInput { Quantity = qty, UnitPrice = unitPrice }
                : null;
        }

        private static void AddDrinkIfValid(List<LiveDrinkInput> drinks, LiveDrinkInput drink)
        {
            if (drink != null)
                drinks.Add(drink);
        }
```

- [ ] **Step 4: Replace `RecalculateLiveTotal` body**

Locate `RecalculateLiveTotal` (currently at approximately line 1033). Replace its entire body with:

```csharp
        private void RecalculateLiveTotal()
        {
            if (_liveTotalLabel == null) return;

            decimal stagedSubtotal = 0m;
            foreach (var staged in _stagedPizzas)
            {
                decimal p; decimal.TryParse(staged.SubItems[2].Text, out p);
                stagedSubtotal += p;
            }

            decimal currentPizzaSubtotal = 0m;
            PizzaSize? size  = null;
            CrustType? crust = null;
            if (rbSizeSmall.Checked)           size  = PizzaSize.Small;
            else if (rbSizeMedium.Checked)     size  = PizzaSize.Medium;
            else if (rbSizeLarge.Checked)      size  = PizzaSize.Large;
            else if (rbSizeExtraLarge.Checked) size  = PizzaSize.ExtraLarge;
            if (rbCrustNormal.Checked)         crust = CrustType.Normal;
            else if (rbCrustCheesy.Checked)    crust = CrustType.Cheesy;
            else if (rbCrustSausage.Checked)   crust = CrustType.Sausage;
            if (size.HasValue && crust.HasValue)
            {
                var toppings = CollectSelectedToppingNames();
                var items    = _cart.BuildPizzaItems(size.Value, crust.Value, (int)nudPizzaQty.Value, toppings);
                currentPizzaSubtotal = _cart.CalculateSubtotal(items);
            }

            decimal drinkCanPrice = _cart.GetDrinkCanPrice();
            decimal waterPrice    = _cart.GetWaterPrice();
            decimal sidePrice     = _cart.GetSidePrice();

            var drinks = new List<LiveDrinkInput>();
            AddDrinkIfValid(drinks, BuildDrinkInput(cbCoke,      txtQtyCoke,      drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbDietCoke,  txtQtyDietCoke,  drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbIcedTea,   txtQtyIcedTea,   drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbGingerAle, txtQtyGingerAle, drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbSprite,    txtQtySprite,    drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbRootBeer,  txtQtyRootBeer,  drinkCanPrice));
            AddDrinkIfValid(drinks, BuildDrinkInput(cbWater,     txtQtyWater,     waterPrice));

            int sideCount = 0;
            if (cbChickenWings.Checked)      sideCount++;
            if (cbPoutine.Checked)           sideCount++;
            if (cbOnionRings.Checked)        sideCount++;
            if (cbCheesyGarlicBread.Checked) sideCount++;

            var inputs = new LiveTotalInputs
            {
                StagedSubtotal       = stagedSubtotal,
                CurrentPizzaSubtotal = currentPizzaSubtotal,
                Drinks               = drinks,
                SideCount            = sideCount,
                SideUnitPrice        = sidePrice,
            };

            var result = _liveTotalService.Calculate(inputs);
            _liveTotalLabel.Text      = $"Live total (incl. GST):  {result.Total:C2}";
            _liveTotalLabel.ForeColor = result.Total > 0 ? Color.DarkGreen : Color.Gray;
        }
```

- [ ] **Step 5: Build and run all 526 tests**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 526 tests passing. No failures. If there are compile errors (e.g. `DrinkRunning` still referenced somewhere), search for remaining usages and remove them.

- [ ] **Step 6: Commit**

```powershell
git add "WindowsFormsApplication3/Form1.cs"
git commit -m "task4: wire LiveTotalService into Form1; replace DrinkRunning with BuildDrinkInput + AddDrinkIfValid"
```

---

### Task 5: Version bump, CHANGELOG, release validation, tag, and push

**Files:**
- Modify: `WindowsFormsApplication3/Properties/AssemblyInfo.cs`
- Modify: `CHANGELOG.md`

- [ ] **Step 1: Bump version in AssemblyInfo.cs**

In `WindowsFormsApplication3/Properties/AssemblyInfo.cs`, change both version attributes:

```csharp
[assembly: AssemblyVersion("2.65.0.0")]
[assembly: AssemblyFileVersion("2.65.0.0")]
```

- [ ] **Step 2: Add CHANGELOG entry**

In `CHANGELOG.md`, prepend immediately below the `# Changelog` header (before `## [v2.64.0]`):

```
## [v2.65.0] - 2026-05-21

### Added
- `LiveTotalService` + `ILiveTotalService` + `LiveTotalInputs` + `LiveDrinkInput` + `LiveTotalResult` (new `Services/ILiveTotalService.cs`, `Services/LiveTotalService.cs`)
- 9 pure unit tests in `LiveTotalServiceTests` (526 total)

### Changed
- `Form1.RecalculateLiveTotal`: inline accumulation and GST replaced with `_liveTotalService.Calculate(inputs)` call
- `Form1`: `DrinkRunning` private static helper replaced by `BuildDrinkInput` (returns `LiveDrinkInput` or null) and `AddDrinkIfValid` (null-safe list append)
- `Form1` internal constructor: accepts optional `ILiveTotalService liveTotalService` parameter

```

- [ ] **Step 3: Run full Debug test suite**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 526 tests passing.

- [ ] **Step 4: Run Release build and tests**

```powershell
dotnet build WindowsFormsApplication3.sln --configuration Release --no-restore -v minimal
.\scripts\Run-Tests.ps1 -Configuration Release
```

Expected: build succeeds, 526 tests passing.

- [ ] **Step 5: Run coverage gate**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug -ResultsDirectory ".\TestResults" -LogFileName "results.trx" -CollectCoverage -CoverageOutput ".\TestResults\coverage.xml"
.\scripts\Check-Coverage.ps1 -CoverageXml ".\TestResults\coverage.xml" -PackageFilter "WindowsFormsApplication3" -MinLineRate 0.75
```

Expected: coverage gate passes (threshold 75%).

- [ ] **Step 6: Build portable package and smoke test**

```powershell
.\scripts\Package-PortableRelease.ps1 -Configuration Release
.\scripts\Test-PortablePackage.ps1 -PackagePath .\artifacts\PizzaExpress-*-portable.zip
```

Expected: package created and smoke test passes.

- [ ] **Step 7: Commit version bump and changelog**

```powershell
git add "WindowsFormsApplication3/Properties/AssemblyInfo.cs" "CHANGELOG.md"
git commit -m "v2.65.0: extract LiveTotalService from Form1; 9 new tests (526 total)"
```

- [ ] **Step 8: Tag and push**

```powershell
git tag v2.65.0
git push origin master
git push origin v2.65.0
```

Expected: CI triggers. Verify with:

```powershell
gh run list --workflow=build-and-test.yml --limit 3
```

---

## Self-Review

**Spec coverage:**
- `ILiveTotalService.cs` with all 4 types: Task 1 -- covered
- `LiveTotalService.cs` full implementation: Task 1 -- covered
- Test 1 (null inputs): Task 1 -- covered
- Tests 2-3 (staged, pizza subtotals): Task 2 -- covered
- Tests 4-6 (drink accumulation + guards): Task 2 -- covered
- Tests 7-8 (side accumulation + negative price guard): Task 3 -- covered
- Test 9 (tax + total pin): Task 3 -- covered
- `_liveTotalService` field + constructor wiring: Task 4 Steps 1-2 -- covered
- `BuildDrinkInput` + `AddDrinkIfValid` replacing `DrinkRunning`: Task 4 Step 3 -- covered
- `RecalculateLiveTotal` body refactor: Task 4 Step 4 -- covered
- Version bump + CHANGELOG: Task 5 -- covered
- `DrinkRunning` deleted (not kept alongside new helpers): enforced in Task 4 Step 3 -- covered

**Placeholder scan:** No TBD/TODO. All code blocks are complete. Commands include exact expected output.

**Type consistency:**
- `LiveTotalInputs` defined in Task 1, used in Tasks 2-4 -- consistent property names throughout
- `LiveDrinkInput { Quantity, UnitPrice }` defined in Task 1, used in Tasks 2-3 (tests) and Task 4 (Form1 helpers) -- consistent
- `LiveTotalResult(subtotal, tax, total)` 3-arg internal constructor defined in Task 1, never constructed externally -- consistent
- `BuildDrinkInput` returns `LiveDrinkInput` (Task 4 Step 3), consumed by `AddDrinkIfValid(List<LiveDrinkInput>, LiveDrinkInput)` (Task 4 Step 3) -- consistent
- `_liveTotalService.Calculate(inputs)` in Task 4 Step 4 matches `ILiveTotalService.Calculate(LiveTotalInputs)` from Task 1 -- consistent
