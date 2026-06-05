# Phase 3B-1 -- Cart Line Notes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let an operator attach notes (predefined chips + free text) to any cart line and carry them end to end: shown in `lvOrder`, printed on the receipt, and persisted in order history.

**Architecture:** A single canonical `NoteFormatter` flattens a line's chips + free text to one string. That string rides `OrderItem.Notes` (set when building order items from CartState), so the receipt (`ReceiptWriter` reads `order.Items`) and the persisted line (`OrderLineRecord.Notes` -> `OrderLines.Notes` column) take notes from the same field and cannot diverge. Entry is a modal `LineNotesDialog`; it returns state only, and `Form1` applies it through a new `ICartStateService.SetNoteChips`.

**Tech Stack:** C# WinForms (.NET Framework 4.8), SQLite + Dapper, MSTest + NSubstitute. Test runner `.\scripts\Run-Tests.ps1`.

**Reference spec:** `docs/superpowers/specs/2026-06-04-phase-3b-1-cart-line-notes-design.md`

**Hard constraints (AGENTS.md / CLAUDE.md):**
- Run tests ONLY via `.\scripts\Run-Tests.ps1 -Configuration Debug` (never `dotnet test`). Filter with `-TestCaseFilter "FullyQualifiedName~ClassName"`. Run the FULL suite before claiming done (Phase 3A lesson: a filtered run hid a broken test).
- No Co-Authored-By trailers. No non-ASCII in PowerShell/YAML; keep new C# ASCII-only (use `-`, never em dash). Commit locally only; do NOT push (user-gated).

---

## File Structure

Create:
- `WindowsFormsApplication3/Services/NoteFormatter.cs` -- canonical notes string formatter.
- `WindowsFormsApplication3/Forms/LineNotesDialog.cs` -- modal chip + free-text editor.
- `PizzaExpress.Tests/Tests/NoteFormatterTests.cs`
- `PizzaExpress.Tests/Tests/LineNotesDialogTests.cs`

Modify:
- `WindowsFormsApplication3/Config/AppConfig.cs` -- `NoteChips`.
- `WindowsFormsApplication3/Services/ICartStateService.cs` + `Services/CartStateService.cs` -- `SetNoteChips`.
- `WindowsFormsApplication3/Models/OrderItem.cs` -- `Notes`.
- `WindowsFormsApplication3/Models/OrderRecord.cs` -- `OrderLineRecord.Notes`.
- `WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs` -- `OrderLines.Notes` (baseline + migration 0005).
- `WindowsFormsApplication3/Services/OrderRepository.cs` -- Save/Load carry `Notes`.
- `WindowsFormsApplication3/Services/CheckoutWorkflowService.cs` + `Services/OrderSubmissionService.cs` -- both record builders copy `item.Notes`.
- `WindowsFormsApplication3/Services/ReceiptWriter.cs` -- indented note line.
- `WindowsFormsApplication3/OrderHistoryForm.cs` -- extract `BuildOrderDetailText` + note line.
- `WindowsFormsApplication3/Form1.cs` -- "Edit notes..." menu item, note sub-row render, set `OrderItem.Notes`, internal `ApplyLineNotes` seam.
- Tests: `CartStateServiceTests.cs`, `ReceiptWriterTests.cs`, `OrderRepositoryTests.cs`, `CheckoutWorkflowServiceTests.cs`, `Form1CartWiringTests.cs`.

---

## Task 1: NoteFormatter (canonical string)

**Files:**
- Create: `WindowsFormsApplication3/Services/NoteFormatter.cs`
- Create test: `PizzaExpress.Tests/Tests/NoteFormatterTests.cs`

- [ ] **Step 1: Write the failing tests**

Create `PizzaExpress.Tests/Tests/NoteFormatterTests.cs`:

```csharp
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class NoteFormatterTests
    {
        [TestMethod]
        public void ChipsOnly_JoinedByCommaSpace()
        {
            string s = NoteFormatter.Format(new List<string> { "No onion", "Extra hot" }, "");
            Assert.AreEqual("No onion, Extra hot", s);
        }

        [TestMethod]
        public void FreeTextOnly_ReturnsTrimmedText()
        {
            string s = NoteFormatter.Format(new List<string>(), "  ring on arrival  ");
            Assert.AreEqual("ring on arrival", s);
        }

        [TestMethod]
        public void ChipsAndFreeText_JoinedByAsciiDashSeparator()
        {
            string s = NoteFormatter.Format(new List<string> { "No onion", "Extra hot" }, "ring on arrival");
            Assert.AreEqual("No onion, Extra hot - ring on arrival", s);
            Assert.IsFalse(s.Contains("—"), "Must not contain an em dash.");
        }

        [TestMethod]
        public void Neither_ReturnsEmptyString()
        {
            Assert.AreEqual(string.Empty, NoteFormatter.Format(new List<string>(), ""));
            Assert.AreEqual(string.Empty, NoteFormatter.Format(null, null));
        }

        [TestMethod]
        public void Chips_TrimmedEmptyFiltered_OrderPreserved()
        {
            string s = NoteFormatter.Format(new List<string> { "  Extra hot ", "", "  ", "No onion" }, "");
            Assert.AreEqual("Extra hot, No onion", s);
        }
    }
}
```

- [ ] **Step 2: Run tests to verify they FAIL**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~NoteFormatterTests"`
Expected: FAIL to compile / type `NoteFormatter` not found.

- [ ] **Step 3: Implement NoteFormatter**

Create `WindowsFormsApplication3/Services/NoteFormatter.cs`:

```csharp
using System.Collections.Generic;
using System.Linq;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Single source of truth for a cart line's notes string. Owns trimming, empty
    /// filtering, chip order preservation, and the exact ASCII " - " separator.
    /// </summary>
    public static class NoteFormatter
    {
        public static string Format(IReadOnlyList<string> chips, string freeText)
        {
            var cleanChips = (chips ?? new List<string>())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .ToList();

            string chipPart = string.Join(", ", cleanChips);
            string text = (freeText ?? string.Empty).Trim();

            if (chipPart.Length == 0) return text;
            if (text.Length == 0)     return chipPart;
            return chipPart + " - " + text;
        }
    }
}
```

- [ ] **Step 4: Run tests to verify they PASS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~NoteFormatterTests"`
Expected: PASS (5 tests).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/NoteFormatter.cs" "PizzaExpress.Tests/Tests/NoteFormatterTests.cs"
git commit -m "feat: NoteFormatter canonical cart-line notes string (Phase 3B-1)"
```

---

## Task 2: AppConfig.NoteChips

**Files:**
- Modify: `WindowsFormsApplication3/Config/AppConfig.cs`
- Test: `PizzaExpress.Tests/Tests/AppConfigTests.cs`

- [ ] **Step 1: Write the failing test**

Add to `PizzaExpress.Tests/Tests/AppConfigTests.cs` (inside the class):

```csharp
        [TestMethod]
        public void NoteChips_AreTheSixStarterChips_InOrder()
        {
            CollectionAssert.AreEqual(
                new[] { "No onion", "Extra hot", "Light cheese", "Well done", "Cut in squares", "Allergy alert" },
                WindowsFormsApplication3.Config.AppConfig.NoteChips.ToArray());
        }
```

If the test file lacks `using System.Linq;`, add it at the top.

- [ ] **Step 2: Run to verify it FAILS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~AppConfigTests"`
Expected: FAIL to compile -- `AppConfig.NoteChips` not found.

- [ ] **Step 3: Implement**

In `WindowsFormsApplication3/Config/AppConfig.cs`, add after the add-on prices block (the existing `using System.Collections.Generic;` covers `IReadOnlyList`):

```csharp
        // -- Cart line note chips (operator instructions; not priced) --
        public static readonly IReadOnlyList<string> NoteChips = new[]
        {
            "No onion",
            "Extra hot",
            "Light cheese",
            "Well done",
            "Cut in squares",
            "Allergy alert",
        };
```

- [ ] **Step 4: Run to verify it PASSES**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~AppConfigTests"`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Config/AppConfig.cs" "PizzaExpress.Tests/Tests/AppConfigTests.cs"
git commit -m "feat: AppConfig.NoteChips starter vocabulary (Phase 3B-1)"
```

---

## Task 3: CartStateService.SetNoteChips

**Files:**
- Modify: `WindowsFormsApplication3/Services/ICartStateService.cs`, `Services/CartStateService.cs`
- Test: `PizzaExpress.Tests/Tests/CartStateServiceTests.cs`

- [ ] **Step 1: Write the failing test**

Add to `CartStateServiceTests.cs`:

```csharp
        [TestMethod]
        public void SetNoteChips_ReplacesList_TrimsAndDropsEmpties_PreservesOrder_RaisesMutated()
        {
            var svc = new CartStateService();
            var id  = svc.AddLine(new CartLine { Kind = "pizza", Name = "Large Pizza", UnitPrice = 10m });
            svc.ToggleNoteChip(id, "Old chip");

            bool mutated = false;
            svc.Mutated += (s, e) => mutated = true;

            svc.SetNoteChips(id, new[] { "  Extra hot ", "", "  ", "No onion" });

            CollectionAssert.AreEqual(new[] { "Extra hot", "No onion" }, svc.Lines[0].NoteChips.ToArray());
            Assert.IsTrue(mutated, "SetNoteChips should raise Mutated.");
        }
```

- [ ] **Step 2: Run to verify it FAILS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: FAIL to compile -- `SetNoteChips` not on the interface.

- [ ] **Step 3: Implement**

In `WindowsFormsApplication3/Services/ICartStateService.cs`, add under the existing note methods:

```csharp
        void             SetNoteChips(Guid lineId, IEnumerable<string> chips);
```

In `WindowsFormsApplication3/Services/CartStateService.cs`, add (near `ToggleNoteChip`). Ensure `using System.Collections.Generic;` and `using System.Linq;` are present (they are):

```csharp
        public void SetNoteChips(Guid lineId, IEnumerable<string> chips)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null) return;
            line.NoteChips = (chips ?? Enumerable.Empty<string>())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .ToList();
            OnMutated();
        }
```

- [ ] **Step 4: Run to verify it PASSES**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CartStateServiceTests"`
Expected: PASS (existing + new).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/ICartStateService.cs" "WindowsFormsApplication3/Services/CartStateService.cs" "PizzaExpress.Tests/Tests/CartStateServiceTests.cs"
git commit -m "feat: CartStateService.SetNoteChips replace-set (Phase 3B-1)"
```

---

## Task 4: Persist Notes (model field + migration + repository round-trip)

**Files:**
- Modify: `WindowsFormsApplication3/Models/OrderRecord.cs` (`OrderLineRecord.Notes`)
- Modify: `WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs`
- Modify: `WindowsFormsApplication3/Services/OrderRepository.cs`
- Test: `PizzaExpress.Tests/Tests/OrderRepositoryTests.cs`

- [ ] **Step 1: Write the failing test**

Add to `OrderRepositoryTests.cs` (it already has helpers for a temp data dir; mirror an existing test's setup for `OrderRepository repo` against a temp directory):

```csharp
        [TestMethod]
        public void Save_ThenLoad_PreservesLineNotes_AndLegacyNullLoadsEmpty()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PizzaNotesRepo_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempDir);
            try
            {
                var repo = new OrderRepository(tempDir);
                var record = new OrderRecord
                {
                    Id = "NOTE0001",
                    OrderDate = System.DateTime.Now,
                    CustomerName = "Test",
                    Status = "Active",
                    Lines = new System.Collections.Generic.List<OrderLineRecord>
                    {
                        new OrderLineRecord { Item = "Large Pizza", Quantity = 1, Price = 10m, Notes = "No onion, Extra hot - ring on arrival" },
                        new OrderLineRecord { Item = "Coke - Can",  Quantity = 2, Price = 2.90m, Notes = "" },
                    },
                };

                repo.Save(record);
                var loaded = repo.LoadAll().Single(o => o.Id == "NOTE0001");

                Assert.AreEqual("No onion, Extra hot - ring on arrival", loaded.Lines[0].Notes);
                Assert.AreEqual(string.Empty, loaded.Lines[1].Notes ?? string.Empty);
            }
            finally { System.IO.Directory.Delete(tempDir, true); }
        }
```

Ensure `using System.Linq;` is present in the test file.

- [ ] **Step 2: Run to verify it FAILS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~OrderRepositoryTests"`
Expected: FAIL to compile -- `OrderLineRecord.Notes` not found.

- [ ] **Step 3a: Add the model field**

In `WindowsFormsApplication3/Models/OrderRecord.cs`, change `OrderLineRecord`:

```csharp
    public class OrderLineRecord
    {
        public string  Item     { get; set; }
        public int     Quantity { get; set; }
        public decimal Price    { get; set; }
        public string  Notes    { get; set; } = string.Empty;
    }
```

- [ ] **Step 3b: Add the column (baseline + migration)**

In `WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs`, in `EnsureCoreTables` change the `OrderLines` create to include `Notes`:

```csharp
                CREATE TABLE IF NOT EXISTS OrderLines (
                    RowId    INTEGER PRIMARY KEY AUTOINCREMENT,
                    OrderId  TEXT NOT NULL REFERENCES Orders(Id) ON DELETE CASCADE,
                    Item     TEXT,
                    Quantity INTEGER NOT NULL DEFAULT 0,
                    Price    REAL NOT NULL DEFAULT 0,
                    Notes    TEXT
                );
```

Add a migration to the `Migrations` list (after `0004_AddPaymentReference`):

```csharp
                new Migration("0005_AddOrderLineNotes", conn =>
                {
                    EnsureColumnExists(
                        conn,
                        "OrderLines",
                        "Notes",
                        "ALTER TABLE OrderLines ADD COLUMN Notes TEXT;");
                }),
```

- [ ] **Step 3c: Carry Notes through the repository**

In `WindowsFormsApplication3/Services/OrderRepository.cs`:

Save INSERT (replace the existing OrderLines insert):

```csharp
                    conn.Execute(
                        "INSERT INTO OrderLines (OrderId, Item, Quantity, Price, Notes) VALUES (@OrderId, @Item, @Quantity, @Price, @Notes)",
                        record.Lines.Select(l => new
                        {
                            OrderId = record.Id,
                            l.Item,
                            l.Quantity,
                            l.Price,
                            Notes = l.Notes ?? string.Empty,
                        }),
                        tx);
```

`LoadOrderLines` SELECT + projection (replace the query and the projection):

```csharp
            var lines = conn.Query<LineRow>(
                "SELECT OrderId, Item, Quantity, Price, Notes FROM OrderLines WHERE OrderId IN @Ids",
                new { Ids = ids }).ToList();

            var grouped = lines
                .GroupBy(l => l.OrderId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(l => new OrderLineRecord
                    {
                        Item = l.Item,
                        Quantity = (int)l.Quantity,
                        Price = Math.Round((decimal)l.Price, 2),
                        Notes = l.Notes ?? string.Empty,
                    }).ToList());
```

And extend the private `LineRow` class:

```csharp
        private sealed class LineRow
        {
            public string OrderId { get; set; }
            public string Item { get; set; }
            public long Quantity { get; set; }
            public double Price { get; set; }
            public string Notes { get; set; }
        }
```

(`GetTopItems` is unaffected -- it does not select `Notes`.)

- [ ] **Step 4: Run to verify it PASSES**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~OrderRepositoryTests"`
Expected: PASS. The migration is idempotent and the column is nullable, so existing repo tests stay green.

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Models/OrderRecord.cs" "WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs" "WindowsFormsApplication3/Services/OrderRepository.cs" "PizzaExpress.Tests/Tests/OrderRepositoryTests.cs"
git commit -m "feat: persist OrderLines.Notes column + repo round-trip (Phase 3B-1)"
```

---

## Task 5: OrderItem.Notes + both record builders copy it

**Files:**
- Modify: `WindowsFormsApplication3/Models/OrderItem.cs`
- Modify: `WindowsFormsApplication3/Services/CheckoutWorkflowService.cs`
- Modify: `WindowsFormsApplication3/Services/OrderSubmissionService.cs`
- Test: `PizzaExpress.Tests/Tests/CheckoutWorkflowServiceTests.cs`

- [ ] **Step 1: Write the failing test**

Add to `CheckoutWorkflowServiceTests.cs` (mirror an existing test's construction of the service + an `Order` with `Items`; the key new assertion):

```csharp
        [TestMethod]
        public void BuildOrderRecord_CopiesItemNotes_OntoOrderLineRecord()
        {
            var svc = MakeService(); // existing helper: new CheckoutWorkflowService(new PromoEngine(), new OrderValidator())
            var order = new Order { Customer = new Customer { FirstName = "Jane", LastName = "Doe" } };
            order.Items.Add(new OrderItem("Large Pizza", 1, 10m) { Notes = "No onion - ring on arrival" });

            var record = svc.BuildOrderRecord(order);

            Assert.AreEqual("No onion - ring on arrival", record.Lines[0].Notes);
        }
```

Note: `Order.Items` is get-only -- populate via `order.Items.Add(...)`, never `Items = ...`.
`MakeService()` already exists in `CheckoutWorkflowServiceTests`.

- [ ] **Step 2: Run to verify it FAILS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CheckoutWorkflowServiceTests"`
Expected: FAIL to compile -- `OrderItem.Notes` not found.

- [ ] **Step 3a: Add OrderItem.Notes**

In `WindowsFormsApplication3/Models/OrderItem.cs`, add the property:

```csharp
        public string  Name      { get; set; }
        public int     Quantity  { get; set; }
        public decimal UnitPrice { get; set; }
        public string  Notes     { get; set; } = string.Empty;
```

- [ ] **Step 3b: Copy Notes in both builders**

In `WindowsFormsApplication3/Services/CheckoutWorkflowService.cs`, `BuildOrderRecord` line loop:

```csharp
            foreach (var item in order.Items)
                record.Lines.Add(new OrderLineRecord
                {
                    Item     = item.Name,
                    Quantity = item.Quantity,
                    Price    = item.TotalPrice,
                    Notes    = item.Notes ?? string.Empty,
                });
```

In `WindowsFormsApplication3/Services/OrderSubmissionService.cs`, `CreateRecord` line loop:

```csharp
            foreach (var item in order.Items)
            {
                record.Lines.Add(new OrderLineRecord
                {
                    Item = item.Name,
                    Quantity = item.Quantity,
                    Price = item.TotalPrice,
                    Notes = item.Notes ?? string.Empty,
                });
            }
```

- [ ] **Step 4: Run to verify it PASSES**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~CheckoutWorkflowServiceTests"`
Expected: PASS. (`OrderSubmissionService.CreateRecord` is exercised end-to-end in Task 10.)

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Models/OrderItem.cs" "WindowsFormsApplication3/Services/CheckoutWorkflowService.cs" "WindowsFormsApplication3/Services/OrderSubmissionService.cs" "PizzaExpress.Tests/Tests/CheckoutWorkflowServiceTests.cs"
git commit -m "feat: OrderItem.Notes carried into both order-record builders (Phase 3B-1)"
```

---

## Task 6: ReceiptWriter prints an indented note line

**Files:**
- Modify: `WindowsFormsApplication3/Services/ReceiptWriter.cs`
- Test: `PizzaExpress.Tests/Tests/ReceiptWriterTests.cs`

- [ ] **Step 1: Write the failing test**

Add to `ReceiptWriterTests.cs` (namespace `PizzaExpress.Tests`; the class already has a
private `BuildSampleOrder()` helper and a `_writer` field). `Order.Items` is get-only, so
`Clear()` it and `Add(...)`:

```csharp
        [TestMethod]
        public void Build_ItemWithNotes_PrintsIndentedNoteLineUnderItem()
        {
            var order = BuildSampleOrder();
            order.Items.Clear();
            order.Items.Add(new OrderItem("Large Pizza", 1, 10m) { Notes = "No onion, Extra hot" });

            string receipt = _writer.Build(order);

            StringAssert.Contains(receipt, "    - No onion, Extra hot");
        }

        [TestMethod]
        public void Build_ItemWithoutNotes_HasNoNoteLine()
        {
            var order = BuildSampleOrder();
            order.Items.Clear();
            order.Items.Add(new OrderItem("Large Pizza", 1, 10m));

            string receipt = _writer.Build(order);

            Assert.IsFalse(receipt.Contains("    - "), "No note line expected when notes are empty.");
        }
```

- [ ] **Step 2: Run to verify it FAILS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~ReceiptWriterTests"`
Expected: FAIL -- note line absent.

- [ ] **Step 3: Implement**

In `WindowsFormsApplication3/Services/ReceiptWriter.cs`, in the `foreach (var item in order.Items)` loop, append the note line after the item line:

```csharp
            foreach (var item in order.Items)
            {
                sb.AppendLine(string.Format("{0,-38} {1,5} {2,10}",
                    item.Name,
                    item.Quantity > 0 ? item.Quantity.ToString() : string.Empty,
                    item.TotalPrice.ToString("F2")));

                if (!string.IsNullOrWhiteSpace(item.Notes))
                    sb.AppendLine("    - " + item.Notes);
            }
```

- [ ] **Step 4: Run to verify it PASSES**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~ReceiptWriterTests"`
Expected: PASS (existing receipt tests unaffected -- they use note-less items).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Services/ReceiptWriter.cs" "PizzaExpress.Tests/Tests/ReceiptWriterTests.cs"
git commit -m "feat: receipt prints indented note line under its item (Phase 3B-1)"
```

---

## Task 7: Order history detail shows notes (extract testable builder)

**Files:**
- Modify: `WindowsFormsApplication3/OrderHistoryForm.cs`
- Test: `PizzaExpress.Tests/Tests/OrderRepositoryTests.cs` (or a history-form test file if one exists; otherwise add to `OrderRepositoryTests.cs` since the builder is `internal static` and needs no form)

- [ ] **Step 1: Write the failing test**

Add this test (it calls a new `internal static` builder, made visible by the existing `InternalsVisibleTo("PizzaExpress.Tests")`):

```csharp
        [TestMethod]
        public void BuildOrderDetailText_RendersIndentedNoteUnderLine()
        {
            var record = new OrderRecord
            {
                Id = "HIST0001",
                OrderDate = System.DateTime.Now,
                CustomerName = "Test",
                Status = "Active",
                Lines = new System.Collections.Generic.List<OrderLineRecord>
                {
                    new OrderLineRecord { Item = "Large Pizza", Quantity = 1, Price = 10m, Notes = "No onion, Extra hot" },
                    new OrderLineRecord { Item = "Coke - Can",  Quantity = 2, Price = 2.90m, Notes = "" },
                },
            };

            string text = WindowsFormsApplication3.OrderHistoryForm.BuildOrderDetailText(record);

            StringAssert.Contains(text, "      - No onion, Extra hot");
            // The note-less line must not produce a stray note line.
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(text, @"      - ").Count);
        }
```

- [ ] **Step 2: Run to verify it FAILS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~OrderRepositoryTests"`
Expected: FAIL to compile -- `OrderHistoryForm.BuildOrderDetailText` not found.

- [ ] **Step 3: Implement**

In `WindowsFormsApplication3/OrderHistoryForm.cs`, extract the detail-text building out of `ShowDetails` into an `internal static` method, and add the note line. Replace the body of `ShowDetails` that builds `sb` ... `MessageBox.Show(sb.ToString(), ...)` so that the `StringBuilder` assembly lives in the new method:

```csharp
        internal static string BuildOrderDetailText(OrderRecord record)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== Pizza Express - Order Receipt ===");
            sb.AppendLine($"Order ID    : {record.Id}");
            sb.AppendLine($"Date / Time : {record.OrderDate:yyyy-MM-dd  HH:mm:ss}");
            sb.AppendLine();
            sb.AppendLine("--- Customer ---");
            sb.AppendLine($"Name        : {record.CustomerName}");
            sb.AppendLine($"Address     : {record.Address}");
            sb.AppendLine($"City        : {record.City},  {record.Region}  {record.PostalCode}");
            sb.AppendLine();
            sb.AppendLine("--- Items ---");
            foreach (var line in record.Lines)
            {
                sb.AppendLine($"  {line.Item,-35}  x{line.Quantity,2}   {line.Price,8:C2}");
                if (!string.IsNullOrWhiteSpace(line.Notes))
                    sb.AppendLine($"      - {line.Notes}");
            }
            sb.AppendLine();
            sb.AppendLine($"{"Subtotal",-40}  {record.Subtotal,8:C2}");
            sb.AppendLine($"{"GST (15%)",-40}  {record.Tax,8:C2}");
            sb.AppendLine($"{"TOTAL (NZD)",-40}  {record.Total,8:C2}");
            sb.AppendLine();
            sb.AppendLine($"Payment     : {record.PaymentMethod}");
            if (!string.IsNullOrWhiteSpace(record.PaymentReference))
                sb.AppendLine($"Reference   : {record.PaymentReference}");
            sb.AppendLine($"Status      : {record.Status ?? "Active"}");
            return sb.ToString();
        }
```

Then `ShowDetails` becomes (keep its existing guard that resolves `record`):

```csharp
            MessageBox.Show(BuildOrderDetailText(record), "Order Details",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
```

- [ ] **Step 4: Run to verify it PASSES**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~OrderRepositoryTests"`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/OrderHistoryForm.cs" "PizzaExpress.Tests/Tests/OrderRepositoryTests.cs"
git commit -m "feat: order history detail shows indented line notes (Phase 3B-1)"
```

---

## Task 8: LineNotesDialog (modal, returns state only)

**Files:**
- Create: `WindowsFormsApplication3/Forms/LineNotesDialog.cs`
- Create test: `PizzaExpress.Tests/Tests/LineNotesDialogTests.cs`

- [ ] **Step 1: Write the failing test**

Create `PizzaExpress.Tests/Tests/LineNotesDialogTests.cs`:

```csharp
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Forms;

namespace PizzaExpress.Tests.Tests
{
    [DoNotParallelize]
    [TestClass]
    public class LineNotesDialogTests
    {
        [TestMethod]
        public void Ok_ReturnsSelectedChipsInOrder_AndTrimmedFreeText()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                var available = new[] { "No onion", "Extra hot", "Light cheese" };
                using (var dlg = new LineNotesDialog("Large Pizza",
                                                     new List<string> { "Extra hot" }, "old",
                                                     available))
                {
                    // Pre-state: "Extra hot" pre-checked.
                    Assert.IsTrue(dlg.ChipBoxes.Single(c => c.Text == "Extra hot").Checked);

                    dlg.ChipBoxes.Single(c => c.Text == "No onion").Checked = true;
                    dlg.ChipBoxes.Single(c => c.Text == "Extra hot").Checked = false;
                    dlg.TxtFreeText.Text = "  ring on arrival ";

                    typeof(LineNotesDialog)
                        .GetMethod("OnOk", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(dlg, null);

                    CollectionAssert.AreEqual(new[] { "No onion" }, dlg.SelectedChips.ToArray());
                    Assert.AreEqual("ring on arrival", dlg.FreeText);
                    Assert.AreEqual(DialogResult.OK, dlg.DialogResult);
                }
            });
        }

        [TestMethod]
        public void Cancel_LeavesDialogResultCancel()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                using (var dlg = new LineNotesDialog("Large Pizza", new List<string>(), "",
                                                     new[] { "No onion" }))
                {
                    typeof(LineNotesDialog)
                        .GetMethod("OnCancel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(dlg, null);
                    Assert.AreEqual(DialogResult.Cancel, dlg.DialogResult);
                }
            });
        }
    }
}
```

- [ ] **Step 2: Run to verify it FAILS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~LineNotesDialogTests"`
Expected: FAIL to compile -- `LineNotesDialog` not found.

- [ ] **Step 3: Implement**

Create `WindowsFormsApplication3/Forms/LineNotesDialog.cs` (mirrors the `ReceiptOptionsDialog` style: `internal sealed Form`, internal controls for tests, free text returned, no cart mutation):

```csharp
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WindowsFormsApplication3.Forms
{
    /// <summary>
    /// Modal editor for a cart line's note chips + free text. Returns state only;
    /// it never touches cart state. Caller applies SelectedChips / FreeText on OK.
    /// </summary>
    internal sealed class LineNotesDialog : Form
    {
        internal IReadOnlyList<CheckBox> ChipBoxes { get; }
        internal TextBox TxtFreeText { get; }
        internal Button  BtnOk { get; }
        internal Button  BtnCancel { get; }

        internal IReadOnlyList<string> SelectedChips =>
            ChipBoxes.Where(c => c.Checked).Select(c => c.Text).ToList();

        internal string FreeText => (TxtFreeText.Text ?? string.Empty).Trim();

        internal LineNotesDialog(string lineName, IReadOnlyList<string> currentChips,
                                 string currentFreeText, IReadOnlyList<string> availableChips)
        {
            if (availableChips == null) throw new ArgumentNullException("availableChips");
            var current = new HashSet<string>(currentChips ?? new List<string>());

            Text            = "Notes - " + (lineName ?? string.Empty);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            MinimizeBox     = false;
            StartPosition   = FormStartPosition.CenterParent;
            ClientSize      = new Size(320, 70 + availableChips.Count * 26 + 90);

            int y = 12;
            var lblChips = new Label { Text = "Quick chips:", Location = new Point(12, y), AutoSize = true };
            Controls.Add(lblChips);
            y += 22;

            var boxes = new List<CheckBox>();
            foreach (var chip in availableChips)
            {
                var cb = new CheckBox
                {
                    Text = chip,
                    Checked = current.Contains(chip),
                    Location = new Point(16, y),
                    AutoSize = true,
                };
                boxes.Add(cb);
                Controls.Add(cb);
                y += 26;
            }
            ChipBoxes = boxes;

            var lblNote = new Label { Text = "Note (allergy specifics here):", Location = new Point(12, y), AutoSize = true };
            Controls.Add(lblNote);
            y += 22;

            TxtFreeText = new TextBox
            {
                Multiline = true,
                Text = currentFreeText ?? string.Empty,
                Location = new Point(16, y),
                Size = new Size(288, 44),
            };
            Controls.Add(TxtFreeText);
            y += 52;

            BtnOk     = new Button { Text = "OK",     Location = new Point(148, y), Width = 70, DialogResult = DialogResult.None };
            BtnCancel = new Button { Text = "Cancel", Location = new Point(232, y), Width = 70, DialogResult = DialogResult.None };
            BtnOk.Click     += (s, e) => OnOk();
            BtnCancel.Click += (s, e) => OnCancel();
            Controls.Add(BtnOk);
            Controls.Add(BtnCancel);

            AcceptButton = BtnOk;
            CancelButton = BtnCancel;
        }

        private void OnOk()
        {
            DialogResult = DialogResult.OK;
            Close();
        }

        private void OnCancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
```

- [ ] **Step 4: Run to verify it PASSES**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~LineNotesDialogTests"`
Expected: PASS (2 tests).

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Forms/LineNotesDialog.cs" "PizzaExpress.Tests/Tests/LineNotesDialogTests.cs"
git commit -m "feat: LineNotesDialog modal chip + free-text editor (Phase 3B-1)"
```

---

## Task 9: Form1 wiring -- Edit notes menu, note sub-row, OrderItem.Notes

**Files:**
- Modify: `WindowsFormsApplication3/Form1.cs`
- Test: `PizzaExpress.Tests/Tests/Form1CartWiringTests.cs`

The Form1 apply logic goes through an internal seam `ApplyLineNotes` so the smoke test
never needs a real mouse or a shown modal (per the spec's testing nit). One lightweight
test also asserts the menu item exists and is enabled on selection.

- [ ] **Step 1: Write the failing tests**

Add to `Form1CartWiringTests.cs`:

```csharp
        [TestMethod]
        public void ApplyLineNotes_SetsCartLineNotes_AndRendersIndentedSubRow()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        Guid id = cartState.Lines[0].Id;

                        // Apply via the internal seam (no modal).
                        typeof(Form1).GetMethod("ApplyLineNotes", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(form, new object[] { id, new List<string> { "No onion", "Extra hot" }, "ring on arrival" });
                        WinFormsTestHelper.PumpEvents();

                        CollectionAssert.AreEqual(new[] { "No onion", "Extra hot" }, cartState.Lines[0].NoteChips.ToArray());
                        Assert.AreEqual("ring on arrival", cartState.Lines[0].FreeTextNote);

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        bool hasNoteRow = lvOrder.Items.Cast<ListViewItem>()
                            .Any(i => i.Text.Contains("No onion, Extra hot - ring on arrival"));
                        Assert.IsTrue(hasNoteRow, "An indented note sub-row should render for the noted line.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }

        [TestMethod]
        public void EditNotesMenuItem_ExistsAndEnablesOnSelection()
        {
            WinFormsTestHelper.RunInSta(() =>
            {
                string tempDir = CreateTempDataDirectory();
                try
                {
                    DatabaseMigrator.Run(tempDir);
                    var repo      = new OrderRepository(tempDir);
                    var settings  = new SettingsRepository(tempDir);
                    var cart      = new CartService(settings);
                    var cartState = new CartStateService();

                    using (var form = new Form1(repo, cart, settings, showReceiptDialogs: false,
                                                confirmationService: null, liveTotalService: null,
                                                cartState: cartState))
                    {
                        form.Show();
                        WinFormsTestHelper.PumpEvents();

                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbSizeLarge").Checked   = true;
                        WinFormsTestHelper.FindByName<RadioButton>(form, "rbCrustNormal").Checked = true;
                        WinFormsTestHelper.FindByName<Button>(form, "btnConfirmOrder").PerformClick();
                        WinFormsTestHelper.PumpEvents();

                        var lvOrder = WinFormsTestHelper.FindByName<ListView>(form, "lvOrder");
                        lvOrder.Items[0].Selected = true;

                        var ctxMenu = WinFormsTestHelper.GetPrivateField<ContextMenuStrip>(form, "_lvContextMenu");
                        var edit = (ToolStripMenuItem)ctxMenu.Items.Find("menuEditNotes", false)[0];

                        typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(ctxMenu, new object[] { new System.ComponentModel.CancelEventArgs() });

                        Assert.IsTrue(edit.Enabled, "Edit notes should be enabled when a line is selected.");
                    }
                }
                finally { DeleteTempDataDirectory(tempDir); }
            });
        }
```

- [ ] **Step 2: Run to verify they FAIL**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~Form1CartWiringTests"`
Expected: FAIL -- `ApplyLineNotes` / `menuEditNotes` not found.

- [ ] **Step 3a: Add the "Edit notes..." menu item + Opening enable**

In `WindowsFormsApplication3/Form1.cs`, add the item (after `menuDuplicate`, before the separator). Insert this block after the `menuDuplicate.Click ...` line (around line 315):

```csharp
            var menuEditNotes = new ToolStripMenuItem("Edit notes...") { Name = "menuEditNotes" };
            menuEditNotes.Click += (s, ev) =>
            {
                if (lvOrder.SelectedItems.Count == 0 || !(lvOrder.SelectedItems[0].Tag is Guid noteId)) return;
                CartLine line = null;
                foreach (var l in _cartState.Lines) if (l.Id == noteId) { line = l; break; }
                if (line == null) return;
                using (var dlg = new WindowsFormsApplication3.Forms.LineNotesDialog(
                           line.Name, line.NoteChips, line.FreeTextNote, AppConfig.NoteChips))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                        ApplyLineNotes(noteId, dlg.SelectedChips, dlg.FreeText);
                }
            };
```

Update the `Items.Add` block to include it before the separator:

```csharp
            _lvContextMenu.Items.Add(menuIncrease);
            _lvContextMenu.Items.Add(menuDecrease);
            _lvContextMenu.Items.Add(menuDuplicate);
            _lvContextMenu.Items.Add(menuEditNotes);
            _lvContextMenu.Items.Add(new ToolStripSeparator());
            _lvContextMenu.Items.Add(menuRemove);
```

In the `Opening` handler, add `menuEditNotes` to the enable line:

```csharp
                menuIncrease.Enabled  = hasSel;
                menuDecrease.Enabled  = hasSel;
                menuDuplicate.Enabled = hasSel;
                menuEditNotes.Enabled = hasSel;
                menuRemove.Enabled    = hasSel;
```

- [ ] **Step 3b: Add the internal apply seam**

Add this method to `Form1` (near `RefreshLvOrderFromCartState`). `AppConfig` and `CartLine` are already in scope via existing usings:

```csharp
        // Applies a line's notes through the cart service, then re-renders. The
        // "Edit notes..." menu handler calls this on dialog OK; tests call it directly.
        internal void ApplyLineNotes(Guid lineId, System.Collections.Generic.IEnumerable<string> chips, string freeText)
        {
            _cartState.SetNoteChips(lineId, chips);
            _cartState.SetFreeTextNote(lineId, freeText);
            RefreshLvOrderFromCartState();
            UpdateStatusBar();
        }
```

- [ ] **Step 3c: Render the note sub-row + set OrderItem.Notes**

In `RefreshLvOrderFromCartState`, after `lvOrder.Items.Add(lvi);` for each line, add the note sub-row:

```csharp
            foreach (var line in _cartState.Lines)
            {
                var lvi = new ListViewItem(line.Name);
                lvi.SubItems.Add(line.Quantity > 0 ? line.Quantity.ToString() : "");
                lvi.SubItems.Add(line.LineTotal.ToString("F2"));
                lvi.Tag = line.Id;
                lvOrder.Items.Add(lvi);

                string notes = NoteFormatter.Format(line.NoteChips, line.FreeTextNote);
                if (notes.Length > 0)
                {
                    var noteRow = new ListViewItem("  - " + notes) { Tag = line.Id };
                    lvOrder.Items.Add(noteRow);
                }
            }
```

In `BuildOrderItemsFromCartState`, set Notes on each `OrderItem`:

```csharp
            var items = new List<OrderItem>();
            foreach (var line in _cartState.Lines)
                items.Add(new OrderItem(line.Name, line.Quantity, line.UnitPrice)
                {
                    Notes = NoteFormatter.Format(line.NoteChips, line.FreeTextNote),
                });
            return items;
```

(`NoteFormatter` is in `WindowsFormsApplication3.Services`, already imported by Form1.)

- [ ] **Step 4: Run to verify they PASS**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~Form1CartWiringTests"`
Expected: PASS. Existing wiring tests stay green: they use note-less orders, so no sub-rows are added and `lvOrder.Items.Count == cartState.Lines.Count` still holds.

- [ ] **Step 5: Commit**

```powershell
git add "WindowsFormsApplication3/Form1.cs" "PizzaExpress.Tests/Tests/Form1CartWiringTests.cs"
git commit -m "feat: Form1 Edit notes menu + note sub-row + OrderItem.Notes (Phase 3B-1)"
```

---

## Task 10: End-to-end notes path + changelog + full suite

**Files:**
- Test: `PizzaExpress.Tests/Tests/OrderRepositoryTests.cs` (end-to-end via services)
- Modify: `CHANGELOG.md`

- [ ] **Step 1: Write the end-to-end test**

This exercises the live submit path including `OrderSubmissionService.CreateRecord`.
Add to `OrderRepositoryTests.cs`:

```csharp
        [TestMethod]
        public void Submit_WithLineNotes_ReceiptShowsNote_AndPersistsToHistory()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PizzaNotesE2E_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempDir);
            try
            {
                var repo = new OrderRepository(tempDir);
                var submission = new OrderSubmissionService(repo, new ReceiptWriter());

                var order = new Order { Customer = new Customer(), PaymentMethod = "Cash" };
                order.Items.Add(new OrderItem("Large Pizza", 1, 10m) { Notes = "No onion, Extra hot - ring on arrival" });

                var submitted = submission.Submit(order);

                StringAssert.Contains(submitted.ReceiptText, "    - No onion, Extra hot - ring on arrival");

                var reloaded = repo.LoadAll().Single(o => o.Id == submitted.Record.Id);
                Assert.AreEqual("No onion, Extra hot - ring on arrival", reloaded.Lines[0].Notes);
            }
            finally { System.IO.Directory.Delete(tempDir, true); }
        }
```

`Order.Items` is get-only -- add via `order.Items.Add`. `Order` computes its money from
`Items`, and a default `Customer` is enough for `Build`/`Submit` to run.

- [ ] **Step 2: Run to verify it FAILS, then PASSES**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug -TestCaseFilter "FullyQualifiedName~OrderRepositoryTests"`
Expected: PASS (all prior tasks already implement the path). If the receipt assertion fails, confirm Task 6; if the reload assertion fails, confirm Task 4/5 and that `OrderSubmissionService.CreateRecord` sets `Notes`.

- [ ] **Step 3: Add the CHANGELOG entry**

In `CHANGELOG.md`, add an `[Unreleased]` section above the most recent version heading (match the file's existing heading style; ASCII only):

```markdown
## [Unreleased]

### Added
- Cart line notes (Phase 3B-1): a right-click "Edit notes..." item on the Order Review
  list opens a modal dialog with quick-chips (AppConfig.NoteChips) plus a free-text note.
  Notes render as an indented sub-row under the line, print on the receipt, and persist
  to order history via a new OrderLines.Notes column (DatabaseMigrator 0005). A single
  NoteFormatter produces the canonical "chips - free text" string everywhere.
```

- [ ] **Step 4: Run the FULL suite**

Run: `.\scripts\Run-Tests.ps1 -Configuration Debug`
Expected: full suite green (574 prior + the new tests from Tasks 1-10). Confirm the
actual count from the runner; do not hardcode it elsewhere yet.

- [ ] **Step 5: Commit**

```powershell
git add "PizzaExpress.Tests/Tests/OrderRepositoryTests.cs" "CHANGELOG.md"
git commit -m "test: end-to-end cart line notes (submit -> receipt -> history) + changelog (Phase 3B-1)"
```

---

## Manual Verification (not automated)

After the tasks: build an order, right-click a line -> "Edit notes...", toggle chips +
type free text -> OK. Confirm the indented sub-row, then submit and confirm the receipt
note line, then open Order History -> View Details and confirm the persisted note. Verify
a fresh DB and an existing (pre-0005) DB both work. Confirm a note-less order is unchanged
from today. Reporting/summary must be unaffected (notes are not priced).

## Release (separate from this plan)

After the plan is green and manually verified, ship v2.74.0 via the standard release
pattern (Release build + tests, coverage gate, portable package smoke, version bump in
AssemblyInfo.cs, docs/badges updates, annotated tag, push, watch the release workflow).
Because this adds a DB migration, verify fresh + upgraded DBs in the release validation.
