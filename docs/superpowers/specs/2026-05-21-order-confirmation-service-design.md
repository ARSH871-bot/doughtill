# OrderConfirmationService - Design Spec

**Date:** 2026-05-21
**Target version:** v2.64.0
**Status:** Approved - ready for implementation planning

---

## Goal

Extract validation and total-computation logic from `Form1.btnConfirmOrder_Click` into a focused `OrderConfirmationService`. `Form1` retains all WinForms control-reading, ListView manipulation, and UI-rendering responsibilities. The service owns the business rules: validate the item list, compute subtotal/tax/totalDue, return a typed result.

---

## Scope

**In scope:**
- New `WindowsFormsApplication3/Services/IOrderConfirmationService.cs` (interface + result class)
- New `WindowsFormsApplication3/Services/OrderConfirmationService.cs` (implementation)
- New `PizzaExpress.Tests/Tests/OrderConfirmationServiceTests.cs` (9 tests)
- Modify `WindowsFormsApplication3/Form1.cs`:
  - Add `IOrderConfirmationService _confirmationService` injected field
  - Wire in `internal` constructor
  - Extract `BuildOrderItemsFromListView(ListView)` private static helper (replaces the two existing inline ListView-read loops in both `btnConfirmOrder_Click` and `btnSubmitOrder_Click`)
  - Replace inline validation + subtotal/tax arithmetic in `btnConfirmOrder_Click` with a single service call + dispatch
- Version bump to v2.64.0 + CHANGELOG entry

**Out of scope:**
- Tax rate injection or `AppConfig` refactoring
- Drink/side/pizza item-building logic (stays in Form1)
- `ResetValidatedPayment`, `UpdateStatusBar`, tab navigation (stay in Form1)
- `CheckoutWorkflowService` changes
- LiveTotal calculation extraction (planned for a future version)

---

## Architecture

### Boundary

`OrderConfirmationService` owns: materializing the item enumerable, calling `IOrderValidator.ValidateOrder`, computing subtotal/tax/totalDue, and returning an `OrderConfirmationResult`. It has no knowledge of WinForms, ListViews, or UI state.

`Form1` owns: drink quantity validation, ListView population (staged pizzas + current pizza + drinks + sides), translating ListView rows into `OrderItem` inputs via `BuildOrderItemsFromListView`, rendering the confirmation result into text boxes, resetting payment state, updating the status bar, and navigating to Tab 2.

### File layout

```
WindowsFormsApplication3/
  Services/
    IOrderConfirmationService.cs    <- new: interface + OrderConfirmationResult
    OrderConfirmationService.cs     <- new: implementation

PizzaExpress.Tests/Tests/
  OrderConfirmationServiceTests.cs  <- new: 9 pure unit tests (no STA)
```

---

## Interface and Result Class

```csharp
// WindowsFormsApplication3/Services/IOrderConfirmationService.cs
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
```

---

## Implementation

```csharp
// WindowsFormsApplication3/Services/OrderConfirmationService.cs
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
```

**Key rules:**
- `items == null` is treated as empty (defensive); does not throw.
- Tax is rounded to 2dp via `Math.Round`; subtotal and `TotalDue` are not separately rounded - matching current `btnConfirmOrder_Click` behavior.
- `ComputeSubtotal` uses `item.TotalPrice` (the existing computed property: `UnitPrice * Quantity`). This is correct only when `Form1` passes unit prices - see the `BuildOrderItemsFromListView` invariant below.
- C# 7.3 compatible - no `using var`, no target-typed `new`.

---

## Form1 Integration

### New injected field and constructor wiring

Add to `Form1`'s field declarations:
```csharp
private readonly IOrderConfirmationService _confirmationService;
```

Wire in the production constructor alongside existing services, reusing the already-constructed `_validator`:
```csharp
_confirmationService = new OrderConfirmationService(_validator);
```

In the `internal` test constructor overload, accept `IOrderConfirmationService confirmationService = null` and fall back to `new OrderConfirmationService(_validator)` when null, so existing smoke tests that don't care about mocking the confirmation step continue to work without change.

### `BuildOrderItemsFromListView` - new private static helper

Replaces the two existing inline ListView-read loops (in `btnConfirmOrder_Click` and `btnSubmitOrder_Click`):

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

**Unit-price invariant:** `SubItems[2]` is a line total (qty * unitPrice). Dividing by `Max(qty, 1)` recovers the unit price so that `OrderItem.TotalPrice` (unitPrice * qty) equals the original line total. This matches the existing pattern in `btnSubmitOrder_Click`.

### `btnConfirmOrder_Click` after extraction

```csharp
private void btnConfirmOrder_Click(object sender, EventArgs e)
{
    if (!ValidateDrinkQuantities()) return;

    lvOrder.Items.Clear();

    foreach (var staged in _stagedPizzas)
        lvOrder.Items.Add(staged);

    foreach (var item in BuildCurrentPizzaItems())
        lvOrder.Items.Add(item);

    decimal drinkCanPrice = _cart.GetDrinkCanPrice();
    decimal waterPrice    = _cart.GetWaterPrice();
    decimal sidePrice     = _cart.GetSidePrice();

    AddDrinkIfChecked(cbCoke,         txtQtyCoke,         "Coke - Can",          drinkCanPrice);
    AddDrinkIfChecked(cbDietCoke,     txtQtyDietCoke,     "Diet Coke - Can",     drinkCanPrice);
    AddDrinkIfChecked(cbIcedTea,      txtQtyIcedTea,      "Iced Tea - Can",      drinkCanPrice);
    AddDrinkIfChecked(cbGingerAle,    txtQtyGingerAle,    "Ginger Ale - Can",    drinkCanPrice);
    AddDrinkIfChecked(cbSprite,       txtQtySprite,       "Sprite - Can",        drinkCanPrice);
    AddDrinkIfChecked(cbRootBeer,     txtQtyRootBeer,     "Root Beer - Can",     drinkCanPrice);
    AddDrinkIfChecked(cbWater,        txtQtyWater,        "Bottled Water",       waterPrice);

    AddSideIfChecked(cbChickenWings,      "Chicken Wings",       sidePrice);
    AddSideIfChecked(cbPoutine,           "Poutine",             sidePrice);
    AddSideIfChecked(cbOnionRings,        "Onion Rings",         sidePrice);
    AddSideIfChecked(cbCheesyGarlicBread, "Cheesy Garlic Bread", sidePrice);
    AddSideIfChecked(cbGarlicDip,         "Garlic Dip",          0m);
    AddSideIfChecked(cbBBQDip,            "BBQ Dip",             0m);
    AddSideIfChecked(cbSourCreamDip,      "Sour Cream Dip",      0m);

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
}
```

`btnSubmitOrder_Click` also replaces its inline loop with `BuildOrderItemsFromListView(lvOrder)`.

---

## Tests

**Class:** `OrderConfirmationServiceTests` - `[TestClass]` only, no `[DoNotParallelize]`, no STA.

| # | Test name | What it verifies |
|---|-----------|-----------------|
| 1 | `Constructor_NullValidator_Throws` | `ArgumentNullException` on null `IOrderValidator` |
| 2 | `Confirm_NullItems_TreatedAsEmpty_ValidatorReceivesEmptyList` | null input -> validator called with empty list; `Received(1).ValidateOrder(Arg.Is<List<OrderItem>>(x => x.Count == 0))` |
| 3 | `Confirm_WhenValidatorFails_ReturnsFailedResult_WithErrorMessage` | validator returns invalid -> `IsValid == false`, `ErrorMessage` propagated, Subtotal/Tax/TotalDue == 0 |
| 4 | `Confirm_WhenValidatorSucceeds_ValidatorReceivesCorrectItemCount` | 2 items -> `validator.Received(1).ValidateOrder(Arg.Is<List<OrderItem>>(x => x.Count == 2))` |
| 5 | `Confirm_WhenValidatorSucceeds_SubtotalIsSumOfTotalPrices` | 2 items with known unit prices -> `Subtotal == expected sum` |
| 6 | `Confirm_WhenValidatorSucceeds_TaxIsRoundedAtTwoDp` | known subtotal -> `Tax == Math.Round(subtotal * AppConfig.TaxRate, 2)` |
| 7 | `Confirm_WhenValidatorSucceeds_TotalDueIsSubtotalPlusTax` | `TotalDue == Subtotal + Tax` |
| 8 | `Confirm_WhenValidatorSucceeds_IsValidTrueAndErrorMessageNull` | happy path -> `IsValid == true`, `ErrorMessage == null` |
| 9 | `Failed_And_Succeeded_FactoriesSetFieldsCorrectly` | factory methods produce correct field values (no service needed) |

NSubstitute setup for tests 2-8:
```csharp
var validator = Substitute.For<IOrderValidator>();
validator.ValidateOrder(Arg.Any<List<OrderItem>>())
         .Returns(new ValidationResult { IsValid = true });
var svc = new OrderConfirmationService(validator);
```

For invalid-result tests, return `new ValidationResult { IsValid = false, ErrorMessage = "No pizza" }`.

---

## Non-Goals / Guardrails

- Do not inject tax rate - use `AppConfig.TaxRate` directly.
- Do not move drink/side/pizza item-building into the service.
- Do not change `CheckoutWorkflowService`.
- Do not add non-ASCII characters to PowerShell scripts or YAML files.
- Do not add `Co-Authored-By` trailers to commits.
- `BuildOrderItemsFromListView` must always divide by `Max(qty, 1)` to recover unit price - never pass line totals as unit prices to `OrderItem`.
