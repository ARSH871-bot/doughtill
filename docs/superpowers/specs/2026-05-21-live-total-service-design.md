# LiveTotalService - Design Spec

**Date:** 2026-05-21
**Target version:** v2.65.0
**Status:** Approved - ready for implementation planning

---

## Goal

Extract live-total accumulation and GST computation from `Form1.RecalculateLiveTotal` into a focused `LiveTotalService`. `Form1` retains all WinForms control-reading, `_cart` delegation, and label-rendering responsibilities. The service owns the business math: accumulate drink and side contributions, sum all components, apply `AppConfig.TaxRate`, and return a typed `LiveTotalResult`.

---

## Scope

**In scope:**
- New `WindowsFormsApplication3/Services/ILiveTotalService.cs` (interface + `LiveTotalInputs` + `LiveDrinkInput` + `LiveTotalResult`)
- New `WindowsFormsApplication3/Services/LiveTotalService.cs` (implementation)
- New `PizzaExpress.Tests/Tests/LiveTotalServiceTests.cs` (9 tests)
- Modify `WindowsFormsApplication3/Form1.cs`:
  - Add `ILiveTotalService _liveTotalService` injected field
  - Wire in internal constructor (optional param, fallback to `new LiveTotalService()`)
  - Replace `DrinkRunning` private static helper with `BuildDrinkInput` (returns `LiveDrinkInput` or null)
  - Add `AddDrinkIfValid` private static helper (null-safe list append)
  - Replace accumulation body of `RecalculateLiveTotal` with DTO construction + service call
- Version bump to v2.65.0 + CHANGELOG entry

**Out of scope:**
- Tax rate injection or `AppConfig` refactoring
- `_cart.BuildPizzaItems` / `_cart.CalculateSubtotal` / price-getter logic (stays in Form1 calling `_cart`)
- `UpdateStatusBar` (separate label, separate path, similar pattern but not in scope)
- `CheckoutWorkflowService` or `OrderConfirmationService` changes
- Dip sides (Garlic Dip, BBQ Dip, Sour Cream Dip) -- they are $0 and contribute nothing to the total; they remain as `AddSideIfChecked` calls in `btnConfirmOrder_Click` and need no change

---

## Architecture

### Boundary

`LiveTotalService` owns: null-input guard, accumulating drink contributions (`Quantity * UnitPrice` per drink where both are positive), accumulating side contribution (`SideCount * SideUnitPrice` where `SideUnitPrice > 0`), summing all four components (`StagedSubtotal + CurrentPizzaSubtotal + drinks + sides`), computing `tax = Math.Round(subtotal * AppConfig.TaxRate, 2)`, and returning `LiveTotalResult`.

`Form1` owns: the `_liveTotalLabel == null` early-return guard, reading `_stagedPizzas` SubItems[2] into `StagedSubtotal`, reading pizza radio buttons and calling `_cart.BuildPizzaItems` + `_cart.CalculateSubtotal` to produce `CurrentPizzaSubtotal`, calling `_cart.Get*Price()` helpers, building the `Drinks` list via `BuildDrinkInput` + `AddDrinkIfValid` (only checked drinks with `Qty > 0` are passed, though the service is defensive regardless), counting checked priced-side checkboxes into `SideCount`, constructing `LiveTotalInputs`, calling the service, and formatting `_liveTotalLabel.Text` and `ForeColor` from `result.Total`.

### File layout

```
WindowsFormsApplication3/
  Services/
    ILiveTotalService.cs     <- new: interface + LiveTotalInputs + LiveDrinkInput + LiveTotalResult
    LiveTotalService.cs      <- new: implementation

PizzaExpress.Tests/Tests/
  LiveTotalServiceTests.cs   <- new: 9 pure unit tests (no STA)
```

---

## Interface and Types

```csharp
// WindowsFormsApplication3/Services/ILiveTotalService.cs
using System.Collections.Generic;
using WindowsFormsApplication3.Config;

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

**Key design notes:**
- `LiveTotalInputs` and `LiveDrinkInput` use `{ get; set; }` -- mutable for Form1 construction, no factory needed.
- `LiveTotalResult` uses get-only auto-properties initialized via `internal` constructor -- no factory methods because there is no failure path.
- `InternalsVisibleTo("PizzaExpress.Tests")` is already configured; tests can construct `LiveTotalResult` for assertion if needed, but in practice tests verify via the service return value.
- C# 7.3 compatible throughout -- no `using var`, no target-typed `new`, no nullable reference types.

---

## Implementation

```csharp
// WindowsFormsApplication3/Services/LiveTotalService.cs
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

**Key rules:**
- `inputs == null` returns `LiveTotalResult(0, 0, 0)` -- silently safe for a display helper.
- `Quantity <= 0` or `UnitPrice <= 0` drinks are silently skipped -- defensive against bad caller input.
- `SideUnitPrice <= 0` skips the side contribution -- no negative totals from bad prices.
- No constructor injection -- `LiveTotalService` depends only on `AppConfig.TaxRate`, same pattern as `OrderConfirmationService`.
- C# 7.3 compatible.

---

## Form1 Integration

### New field and constructor wiring

Add to `Form1`'s field declarations:
```csharp
private readonly ILiveTotalService _liveTotalService;
```

In the `internal` test constructor, add optional parameter and fallback:
```csharp
internal Form1(IOrderRepository repo, ICartService cart, ISettingsRepository settings,
               bool showReceiptDialogs,
               IOrderConfirmationService confirmationService = null,
               ILiveTotalService liveTotalService = null)
{
    // ... existing assignments ...
    _confirmationService = confirmationService ?? new OrderConfirmationService(_validator);
    _liveTotalService    = liveTotalService    ?? new LiveTotalService();
    InitializeComponent();
}
```

### New private static helpers

Replace `DrinkRunning` with `BuildDrinkInput`:

```csharp
private static LiveDrinkInput BuildDrinkInput(CheckBox cb, TextBox tb, decimal unitPrice)
{
    if (!cb.Checked) return null;
    int qty;
    return int.TryParse(tb.Text, out qty) && qty > 0
        ? new LiveDrinkInput { Quantity = qty, UnitPrice = unitPrice }
        : null;
}
```

Add `AddDrinkIfValid`:

```csharp
private static void AddDrinkIfValid(List<LiveDrinkInput> drinks, LiveDrinkInput drink)
{
    if (drink != null)
        drinks.Add(drink);
}
```

### `RecalculateLiveTotal` after extraction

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

`DrinkRunning` is deleted. `BuildDrinkInput` and `AddDrinkIfValid` replace it.

---

## Tests

**Class:** `LiveTotalServiceTests` -- `[TestClass]` only, no `[DoNotParallelize]`, no STA.

| # | Test name | What it verifies |
|---|-----------|-----------------|
| 1 | `Calculate_NullInputs_ReturnsZeroResult` | null -> Subtotal=0, Tax=0, Total=0 |
| 2 | `Calculate_StagedSubtotal_ContributesToResult` | StagedSubtotal=10m, rest zero -> Subtotal=10m, correct tax+total |
| 3 | `Calculate_CurrentPizzaSubtotal_ContributesToResult` | CurrentPizzaSubtotal=15m, rest zero -> Subtotal=15m, correct tax+total |
| 4 | `Calculate_Drinks_AccumulatedByQtyTimesPrice` | 2 drinks (2x$2, 3x$1) -> drink sum=7m added to subtotal |
| 5 | `Calculate_DrinkWithZeroQty_IsIgnored` | Quantity=0 drink entry -> excluded from subtotal |
| 6 | `Calculate_DrinkWithNonPositiveUnitPrice_IsIgnored` | UnitPrice=0m and UnitPrice=-1m -> both excluded |
| 7 | `Calculate_Sides_AccumulatedBySideCountTimesPrice` | SideCount=3, SideUnitPrice=5m -> +15m to subtotal |
| 8 | `Calculate_NegativeSideUnitPrice_IsIgnored` | SideUnitPrice=-1m, SideCount=2 -> side contribution zero |
| 9 | `Calculate_TaxAndTotal_CorrectForKnownSubtotal` | known subtotal producing non-terminating tax -> Tax=Math.Round(subtotal*TaxRate,2), Total=Subtotal+Tax |

For test 9, use a subtotal that produces a non-exact tax at 15%: e.g. `$7.00` subtotal -> tax = `Math.Round(7.00m * 0.15m, 2)` = `Math.Round(1.05m, 2)` = `1.05m`. Better: use `$1.00/3` scenario via `StagedSubtotal = 10m` with a drink of `Quantity=1, UnitPrice=1m/3m` -- but fractional decimals are not typical menu prices. Instead use `StagedSubtotal = 1m` so `subtotal * 0.15 = 0.15` (exact) and separately assert `Total = Subtotal + Tax`. The rounding path is already exercised by `OrderConfirmationServiceTests` -- here, pin all three result fields to their expected values for a realistic menu-priced input.

Realistic test 9 setup:
```csharp
// subtotal = 14.00, tax = Math.Round(14.00 * TaxRate, 2), total = subtotal + tax
var inputs = new LiveTotalInputs
{
    StagedSubtotal = 10m,
    Drinks = new List<LiveDrinkInput>
    {
        new LiveDrinkInput { Quantity = 2, UnitPrice = 2m },  // 4.00
    },
    SideCount     = 0,
    SideUnitPrice = 0m,
};
var result = svc.Calculate(inputs);
decimal expectedTax = Math.Round(14m * AppConfig.TaxRate, 2);
Assert.AreEqual(14m,                   result.Subtotal);
Assert.AreEqual(expectedTax,           result.Tax);
Assert.AreEqual(14m + expectedTax,     result.Total);
```

---

## Non-Goals / Guardrails

- Do not inject tax rate -- use `AppConfig.TaxRate` directly.
- Do not move pizza item building (`_cart.BuildPizzaItems`) or price-getter calls into the service.
- Do not change `CheckoutWorkflowService` or `OrderConfirmationService`.
- Do not add non-ASCII characters to PowerShell scripts or YAML files.
- Do not add `Co-Authored-By` trailers to commits.
- `DrinkRunning` must be deleted, not kept alongside `BuildDrinkInput`.
- `AddDrinkIfValid` must be a `private static void` helper, not an extension method.
- The four $0 dip sides (Garlic Dip, BBQ Dip, Sour Cream Dip, and similar) are not in `RecalculateLiveTotal` and must not be added -- they contribute $0 and are excluded from the live-total path by the current design.
