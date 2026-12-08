# Pizza Express NZ POS - Demo Video Storyboard

Single source for the demo video: scenes, narration lines (also the captions), card text, seed data, the
main order and the expected money values. The C# `DemoDriver` and `scripts/Record-Demo.ps1` parse the pipe
tables below. Plain ASCII only. Binding spec: `docs/superpowers/prompts/2026-12-08-demo-video-prompt.md`.

Verified against app version 2.82.0 (`AssemblyInfo.cs`), the README, CHANGELOG and the code (see the appendices
for sources). Every money value was computed from the real default prices and rules (appendix A).

## Look

| Key | Value |
|---|---|
| brand | #C04000 |
| band | #1A1A1A |
| font | Segoe UI |

## Scenes

| Scene | Title | Seconds |
|---|---|---|
| 0 | Title card | 5 |
| 1 | Start | 20 |
| 2 | Build an order | 60 |
| 3 | Review the cart | 60 |
| 4 | Checkout | 60 |
| 5 | Order history | 45 |
| 6 | Reports | 45 |
| 7 | Settings | 30 |
| 8 | Fits every screen | 30 |
| 9 | Built to be trusted (card) | 15 |
| 10 | Closing card | 5 |

## Cards

Placeholders: `{version}` is replaced by the app version without a leading "v" (for example 2.82.0),
`{tests}` by the measured passing test count (a plain integer), `{coverage}` by the measured line coverage
without a percent sign (for example 96.6). The text writes the "v" and the "%" itself.

| Card | Line | Text |
|---|---|---|
| title | 1 | Pizza Express NZ POS |
| title | 2 | Presented by Arsh |
| title | 3 | Version {version} |
| title | 4 | Demo data |
| trust | 1 | Built to be trusted |
| trust | 2 | {tests} automated tests passing |
| trust | 3 | {coverage}% code coverage (gate: 75%) |
| trust | 4 | Built and tested by CI on every change |
| trust | 5 | Your data stays on the shop PC |
| trust | 6 | Staff PINs are stored hashed |
| trust | 7 | Zero-cost stack: C#, SQLite, free tools |
| closing | 1 | Thank you - Arsh |
| closing | 2 | Pizza Express NZ POS v{version} |

## Narration

| ID | Scene | Text |
|---|---|---|
| s0-01 | 0 | Hi, I'm Arsh, and this is Pizza Express. |
| s1-01 | 1 | I start the app, and the first thing I see is the staff PIN screen. |
| s1-02 | 1 | I tap my PIN on the keypad, and the till opens. |
| s1-03 | 1 | The window fills my screen at its natural size, so the text is sharp and easy to read. |
| s1-04 | 1 | The owner tools sit along the top, and the status bar at the bottom shows the cart. |
| s2-01 | 2 | Let's take an order. The first customer wants a large pizza with a cheesy crust. |
| s2-02 | 2 | They want two of them, so I set the quantity to two. |
| s2-03 | 2 | I tick pepperoni and mushroom, and the total changes with every click. |
| s2-04 | 2 | The status bar and the live total both include GST, so there are no surprises at the counter. |
| s2-05 | 2 | I add this pizza to the cart. It now has three lines: the pizza and its two toppings. |
| s2-06 | 2 | A second, different pizza next: a medium with ham and pineapple. |
| s2-07 | 2 | Then two cans of Coke, a bottled water, and a cheesy garlic bread on the side. |
| s2-08 | 2 | The live total already includes everything I have ticked, even before I confirm. |
| s2-09 | 2 | When it looks right, I press Confirm Order to review the cart. |
| s3-01 | 3 | This is the review screen. Every line, the amount before tax, the GST and the total are here. |
| s3-02 | 3 | I right-click a line to raise or lower the quantity. Two Cokes become three. |
| s3-03 | 3 | And back to two. The totals follow every change straight away. |
| s3-04 | 3 | I can duplicate a line too, so a second garlic bread is one click. |
| s3-05 | 3 | I can add a note to any line. I pick a quick chip and type a few words of my own. |
| s3-06 | 3 | The note is printed on the receipt and saved with the order in the history. |
| s3-07 | 3 | The customer changes their mind about the medium pizza, so I choose Edit pizza. |
| s3-08 | 3 | I switch it to a large. The dialog shows the old price, the new price and the difference. |
| s3-09 | 3 | I save, and the cart is updated with the note kept and the new total. |
| s4-01 | 4 | Time to check out. I enter the customer, Arsh, and the delivery address. |
| s4-02 | 4 | The app checks the postal code and the contact number as I type. |
| s4-03 | 4 | This order has a promo code. PIZZA10 takes ten percent off, and I apply it. |
| s4-04 | 4 | Big discounts, such as a free order, ask for the staff PIN first. This small one does not. |
| s4-05 | 4 | The amount due now includes the discount, and GST is worked out on the discounted price. |
| s4-06 | 4 | The customer pays in cash with a fifty dollar note, and the app shows the change. |
| s4-07 | 4 | I submit the order. It is saved first, and only then does the receipt appear. |
| s4-08 | 4 | The receipt starts with the shop details and shows the order ID, ready to print. |
| s4-09 | 4 | The app also tells me the delivery estimate, and I carry on with the next customer. |
| s5-01 | 5 | Order History keeps every sale. I search for Arsh, and my order is right there. |
| s5-02 | 5 | View Details shows every line with the discount, the GST and the total. |
| s5-03 | 5 | If a customer wants another copy, Reprint Receipt rebuilds it from the saved order. |
| s5-04 | 5 | Now a mistake. This earlier order was cancelled, so I select it and choose Void Order. |
| s5-05 | 5 | Voiding is protected by the staff PIN and always needs a reason, so nothing vanishes quietly. |
| s5-06 | 5 | The order stays in the list, marked Voided, and it no longer counts in the sales. |
| s5-07 | 5 | The totals at the top just dropped by that order. |
| s6-01 | 6 | Now the reports. The Sales Report adds up every real order for the month. |
| s6-02 | 6 | It shows orders, revenue, GST and the average order. The voided order is left out. |
| s6-03 | 6 | My new order is in there, so the money matches from the till to the report. |
| s6-04 | 6 | At closing time I open End of Day. It shows today's sales, the voids and the discounts. |
| s6-05 | 6 | The cash-up starts from the opening float, and the app works out what should be in the drawer. |
| s6-06 | 6 | I count the drawer and type it in. The app tells me if I am over or short. |
| s6-07 | 6 | Here I am fifty cents short. I save the cash-up and preview the Z-report. |
| s7-01 | 7 | In Settings I set the shop name, address, phone and GST number that head every receipt. |
| s7-02 | 7 | Prices live here too. Change a price, and the next order uses it. |
| s7-03 | 7 | The staff PIN is stored scrambled, never as plain text. |
| s7-04 | 7 | The backup status tells me when the last automatic backup was made. |
| s7-05 | 7 | All the shop data lives in a local database on this PC. |
| s8-01 | 8 | Shops have all kinds of screens, so I shrink the window to the smallest size it supports. |
| s8-02 | 8 | The cards wrap and scroll, but the action buttons and the toolbar stay in view. |
| s8-03 | 8 | Even at this size I can still reach every button without losing my place in the order. |
| s8-04 | 8 | Now I maximize the window again. |
| s9-01 | 9 | Behind the screens, every change is built and tested automatically, and the numbers are on screen. |
| s9-02 | 9 | Your data stays on the shop PC, PINs are stored scrambled, and the whole stack costs nothing. |
| s10-01 | 10 | Thank you for watching. I'm Arsh. |

## Seed

The unrecorded seed pass: delete and re-create the demo data folder, launch the app (no PIN set, so no
login), set the Settings below (the PIN last, together with the others in one Save), place the seven orders
below through the UI exactly as the recorded pass places an order (Order tab, Confirm Order, Check Out,
Make Payment, Submit Order), choose "Skip" in the receipt dialog and "Yes" at "Order Complete", then exit.

Order columns:

- Type: always `Delivery`. The app has no pickup option; every order carries an address (see Notes 1).
- Customer: first name and last name, split at the space (the app requires both).
- Phone: digits only (the app rejects spaces; see Notes 2).
- Address: `street; city; region; postal`.
- Items, a `+` separated list of: `pizza(Size,Crust,Qty,Topping+Topping)` (Size is Small, Medium, Large or Extra Large; Crust is
  Normal, Cheesy or Sausage; toppings use the menu names; an empty topping list is `-`), `drink(Name,Qty)` (Coke, Diet Coke, Iced Tea,
  Ginger Ale, Sprite, Root Beer, Water) and `side(Name)` (Chicken Wings, Poutine, Onion Rings, Cheesy Garlic Bread, Garlic Dip,
  BBQ Dip, Sour Cream Dip). Pizzas are entered in the listed order; every pizza but the last is entered with "Add Pizza to Cart"
  (see Notes 8).
- Payment: `Method; amount paid; reference` (`-` for no reference). References are typed for non-cash only.
- Promo: `-` or the code typed into the promo box and applied with Apply.

| # | Type | Customer | Phone | Address | Items | Payment | Promo | Notes |
|---|---|---|---|---|---|---|---|---|
| 1 | Delivery | Maya Example | 0210000001 | 12 Example Street; Auckland; Auckland; 1010 | pizza(Medium,Normal,1,Pepperoni)+drink(Coke,1) | Cash; 20.00; - | - | total $10.58 |
| 2 | Delivery | Liam Sample | 0210000002 | 27 Example Street; Wellington; Wellington; 6011 | pizza(Large,Cheesy,1,Ham+Pineapple)+side(Onion Rings)+drink(Sprite,2) | Credit Card; 20.01; DEMO-0001 | - | total $20.01 |
| 3 | Delivery | Ella Demo | 0210000003 | 5 Example Avenue; Christchurch; Canterbury; 8011 | pizza(Extra Large,Sausage,1,Bacon+Jalapeno)+drink(Iced Tea,1) | Debit Card; 14.67; DEMO-0002 | PIZZA20 | total $14.67, discount $3.19 |
| 4 | Delivery | Noah Sample | 0210000004 | 88 Example Road; Hamilton; Waikato; 3204 | pizza(Small,Normal,2,Mushroom)+side(Poutine) | Cash; 15.00; - | - | total $14.38 |
| 5 | Delivery | Olivia Test | 0210000005 | 3 Example Place; Auckland; Auckland; 1021 | pizza(Large,Normal,1,Pepperoni+Extra Cheese)+drink(Water,1) | Cash; 20.00; - | - | total $14.66; VOIDED on camera in scene 5, reason "Customer cancelled" |
| 6 | Delivery | Ava Example | 0210000006 | 41 Example Street; Tauranga; Bay of Plenty; 3110 | pizza(Medium,Cheesy,1,Mushroom+Spinach)+drink(Root Beer,2) | Credit Card; 13.11; DEMO-0003 | - | total $13.11 |
| 7 | Delivery | Ben Demo | 0210000007 | 9 Example Lane; Dunedin; Otago; 9016 | pizza(Small,Normal,1,-)+pizza(Large,Sausage,1,Ground Beef+Bacon+Pepperoni)+drink(Diet Coke,1) | Cash; 25.00; - | - | total $20.36 |

Settings to set in the seed pass (the Settings grid shows a friendly name for each key; the Value cell is
double-clicked and typed into, then "Save Changes"):

| Key | Value |
|---|---|
| ShopName | Pizza Express NZ - DEMO |
| ShopAddress | DEMO - 1 Example Road, Auckland |
| ShopPhone | 021 000 0000 |
| GstNumber | 000-000-000 |
| StaffPin | 2468 |
| CashFloat | 100.00 |

## Main order

Scene by scene. `Target` is the control Name (AutomationId) or visible text; `Value` is what is set or
clicked. An `assert` step compares the on-screen text of the target with the Expected key named in Value
(whitespace collapsed, leading and trailing spaces trimmed). `dismiss` clicks the button of a message box.

| Step | Scene | Action | Target | Value |
|---|---|---|---|---|
| 1.1 | 1 | launch | app with demo folder | PIZZAEXPRESS_DATA_DIR |
| 1.2 | 1 | type-pin | Staff Login keypad | StaffPin from Seed, then Unlock |
| 1.3 | 1 | assert | status bar left label | scene1.status |
| 2.1 | 2 | click | rbSizeLarge | - |
| 2.2 | 2 | assert | status bar left label | scene2.statusLarge |
| 2.3 | 2 | click | rbCrustCheesy | - |
| 2.4 | 2 | set | nudPizzaQty | 2 |
| 2.5 | 2 | check | cbPepperoni | - |
| 2.6 | 2 | check | cbMushroom | - |
| 2.7 | 2 | assert | live total label | scene2.livePizzaA |
| 2.8 | 2 | click | btnAddPizzaToCart | - |
| 2.9 | 2 | dismiss | message box "Pizza Added" | OK |
| 2.10 | 2 | assert | status bar left label | scene2.statusAfterA |
| 2.11 | 2 | click | rbSizeMedium | (crust Normal is already selected) |
| 2.12 | 2 | check | cbHam | - |
| 2.13 | 2 | check | cbPineapple | - |
| 2.14 | 2 | assert | live total label | scene2.liveAfterBConfig |
| 2.15 | 2 | click | btnAddPizzaToCart | - |
| 2.16 | 2 | dismiss | message box "Pizza Added" | OK |
| 2.17 | 2 | assert | status bar left label | scene2.statusAfterB |
| 2.18 | 2 | check | cbCoke | - |
| 2.19 | 2 | set | txtQtyCoke | 2 |
| 2.20 | 2 | assert | live total label | scene2.liveAfterCoke |
| 2.21 | 2 | check | cbWater | - |
| 2.22 | 2 | set | txtQtyWater | 1 |
| 2.23 | 2 | assert | live total label | scene2.liveAfterWater |
| 2.24 | 2 | check | cbCheesyGarlicBread | - |
| 2.25 | 2 | assert | live total label | scene2.liveTotal |
| 2.26 | 2 | click | btnConfirmOrder | - |
| 3.1 | 3 | assert | txtSubtotal | scene3.reviewSubtotal |
| 3.2 | 3 | assert | txtTax | scene3.reviewGst |
| 3.3 | 3 | assert | txtTotalDue | scene3.reviewTotal |
| 3.4 | 3 | right-click-menu | lvOrder row "Coke - Can" | menuIncreaseQty |
| 3.5 | 3 | assert | txtTotalDue | scene3.incTotal |
| 3.6 | 3 | right-click-menu | lvOrder row "Coke - Can" | menuDecreaseQty |
| 3.7 | 3 | assert | txtTotalDue | scene3.reviewTotal |
| 3.8 | 3 | right-click-menu | lvOrder row "Cheesy Garlic Bread" (first one) | menuDuplicateLine |
| 3.9 | 3 | assert | txtTotalDue | scene3.dupTotal |
| 3.10 | 3 | right-click-menu | lvOrder row "Normal Crust Medium Pizza" | menuEditNotes |
| 3.11 | 3 | notes-dialog | chip "Well done" ticked; free text | Cut into 8 slices |
| 3.12 | 3 | assert | lvOrder note sub-row under the pizza | scene3.noteRow |
| 3.13 | 3 | assert | txtTotalDue | scene3.dupTotal |
| 3.14 | 3 | right-click-menu | lvOrder row "Normal Crust Medium Pizza" | menuEditPizza |
| 3.15 | 3 | edit-pizza-dialog | size radio "Large" | - |
| 3.16 | 3 | assert | edit-pizza price label | scene3.editPizzaLabel |
| 3.17 | 3 | click | Save button (text "Save") | - |
| 3.18 | 3 | assert | txtSubtotal | scene3.finalSubtotal |
| 3.19 | 3 | assert | txtTax | scene3.finalGst |
| 3.20 | 3 | assert | txtTotalDue | scene3.finalTotal |
| 3.21 | 3 | assert | status bar left label | scene3.statusFinal |
| 3.22 | 3 | click | btnCheckOut | - |
| 4.1 | 4 | assert | txtAmountDue | scene4.amountDueBeforePromo |
| 4.2 | 4 | type | txtFirstName | Arsh |
| 4.3 | 4 | type | txtLastName | Demo |
| 4.4 | 4 | type | txtAddress | 20 Example Street |
| 4.5 | 4 | type | txtCity | Auckland |
| 4.6 | 4 | select | cboRegion | Auckland |
| 4.7 | 4 | type | txtPostalCode | 1010 |
| 4.8 | 4 | type | txtContactNo | 0210000008 |
| 4.9 | 4 | type | txtPromoCode | PIZZA10 |
| 4.10 | 4 | click | btnApplyPromo | - |
| 4.11 | 4 | assert | lblPromoStatus | scene4.promoStatus |
| 4.12 | 4 | assert | txtAmountDue | scene4.totalDue |
| 4.13 | 4 | select | cboPaymentMethod | Cash |
| 4.14 | 4 | type | txtAmountPaid | 50.00 |
| 4.15 | 4 | click | btnPay | - |
| 4.16 | 4 | assert | txtChange | scene4.change |
| 4.17 | 4 | click | btnSubmitOrder | - |
| 4.18 | 4 | click | receipt dialog button "Print" | - |
| 4.19 | 4 | wait-and-close | Print Preview window (title starts "Print Preview") | close with the window close button |
| 4.20 | 4 | assert | "Order Complete" message text | scene4.completeText |
| 4.21 | 4 | dismiss | message box "Order Complete" | Yes |
| 5.1 | 5 | click | toolbar button "Order History" | - |
| 5.2 | 5 | assert | history stats label | scene5.statsBefore |
| 5.3 | 5 | type | history search box | Arsh |
| 5.4 | 5 | assert | history result count label | scene5.resultCountSearch |
| 5.5 | 5 | assert | history first row | history.mainRow |
| 5.6 | 5 | click | "View Details" (row selected) | - |
| 5.7 | 5 | assert | "Order Details" message text | history.detailDiscount, history.detailNet, history.detailGst, history.detailTotal |
| 5.8 | 5 | dismiss | message box "Order Details" | OK |
| 5.9 | 5 | click | "Reprint Receipt" | - |
| 5.10 | 5 | click | receipt dialog button "Print" | - |
| 5.11 | 5 | wait-and-close | Print Preview window | close with the window close button |
| 5.12 | 5 | clear | history search box | (empty) |
| 5.13 | 5 | select | history row for customer "Olivia Test" | - |
| 5.14 | 5 | click | "Void Order" | - |
| 5.15 | 5 | optional-pin | Staff Login keypad (only if the PIN is asked again) | StaffPin from Seed, then Unlock |
| 5.16 | 5 | reason-dialog | list item "Customer cancelled", then button "Void Order" | - |
| 5.17 | 5 | assert | history row for "Olivia Test", Status cell | scene5.voidedStatus |
| 5.18 | 5 | assert | history stats label | scene5.statsAfter |
| 5.19 | 5 | click | "View Details" (voided row selected) | - |
| 5.20 | 5 | assert | "Order Details" message text | scene5.voidDetailStatus, scene5.voidDetailReason |
| 5.21 | 5 | dismiss | message box "Order Details" | OK |
| 5.22 | 5 | click | "Close" | - |
| 6.1 | 6 | click | toolbar button "Sales Report" | - |
| 6.2 | 6 | assert | KPI value under ORDERS | report.orders |
| 6.3 | 6 | assert | KPI value under REVENUE | report.total |
| 6.4 | 6 | assert | KPI value under GST | report.gst |
| 6.5 | 6 | assert | KPI value under AVG ORDER | report.avg |
| 6.6 | 6 | assert | Daily Breakdown first row | report.dailyRow |
| 6.7 | 6 | assert | Payment Methods rows | report.payCash, report.payCredit, report.payDebit |
| 6.8 | 6 | click | "Close" | - |
| 6.9 | 6 | click | toolbar button "End of Day" | - |
| 6.10 | 6 | assert | End of Day KPI values (ORDERS, REVENUE, GST, AVG ORDER) | eod.orders, eod.revenue, eod.gst, eod.avg |
| 6.11 | 6 | assert | Voids & Discounts Today label | eod.trustSummary |
| 6.12 | 6 | assert | text box named "Opening float" | eod.float |
| 6.13 | 6 | assert | label next to "Cash sales today" | eod.cashSales |
| 6.14 | 6 | assert | label next to "Expected in drawer" | eod.cashExpected |
| 6.15 | 6 | type | text box named "Counted cash" | 191.03 |
| 6.16 | 6 | assert | label next to "Over / short" | eod.overShort |
| 6.17 | 6 | type | text box named "Cash-up note" | End of shift |
| 6.18 | 6 | click | "Save cash-up" | - |
| 6.19 | 6 | assert | cash-up status label | eod.savedStatus |
| 6.20 | 6 | click | "Print Report" | - |
| 6.21 | 6 | wait-and-close | Print Preview window (title starts "Print Preview") | close with the window close button |
| 6.22 | 6 | click | "Close" | - |
| 7.1 | 7 | click | toolbar button "Settings" | - |
| 7.2 | 7 | optional-pin | Staff Login keypad (only if the PIN is asked again) | StaffPin from Seed, then Unlock |
| 7.3 | 7 | assert | grid row "Shop Name (receipt header)" Value cell | settings.shopName |
| 7.4 | 7 | assert | grid row "Shop Address (receipt header)" Value cell | settings.shopAddress |
| 7.5 | 7 | assert | grid row "GST Number (8 or 9 digits, optional)" Value cell | settings.gstNumber |
| 7.6 | 7 | assert | grid row "Pizza Price - Large ($)" Value cell | settings.priceLarge |
| 7.7 | 7 | assert | grid row "Staff PIN (leave blank to disable)" Value cell | settings.pinPlaceholder |
| 7.8 | 7 | assert | lblBackupStatus | settings.backupStatus |
| 7.9 | 7 | click | "Cancel" | - |
| 8.1 | 8 | restore | main window | WindowPattern Normal |
| 8.2 | 8 | resize | main window | Resize to the minimum size (scene8.minSize) |
| 8.3 | 8 | assert | btnAddPizzaToCart, btnConfirmOrder and the toolbar buttons are on screen | scene8.visible |
| 8.4 | 8 | scroll | flpOrderCards | scroll down and back up |
| 8.5 | 8 | maximize | main window | WindowPattern Maximized |
| 8.6 | 8 | click | btnExit | - |
| 8.7 | 8 | dismiss | message box "Exit" | Yes |

## Expected

Money is shown exactly as the app prints it with the NZ or US currency format: a dollar sign, two decimals.
The Review and Payment boxes always use en-NZ (`$12.34`). The status bar, live total, promo message and the
History "Order Details" text use the current culture; the driver must first check that the current
currency symbol is `$` and abort if it is not (see Notes 7).

| Key | Value |
|---|---|
| scene1.status | Cart is empty - current pizza $4.60 |
| scene2.statusLarge | Cart is empty - current pizza $11.50 |
| scene2.livePizzaA | Live total (incl. GST): $26.45 |
| scene2.statusAfterA | 3 items in cart \| Total (incl. GST): $26.45 |
| scene2.liveAfterBConfig | Live total (incl. GST): $36.23 |
| scene2.statusAfterB | 6 items in cart \| Total (incl. GST): $36.23 |
| scene2.liveAfterCoke | Live total (incl. GST): $39.56 |
| scene2.liveAfterWater | Live total (incl. GST): $41.00 |
| scene2.liveTotal | Live total (incl. GST): $44.45 |
| scene3.reviewSubtotal | $38.65 |
| scene3.reviewGst | $5.80 |
| scene3.reviewTotal | $44.45 |
| scene3.incSubtotal | $40.10 |
| scene3.incGst | $6.02 |
| scene3.incTotal | $46.12 |
| scene3.dupSubtotal | $41.65 |
| scene3.dupGst | $6.25 |
| scene3.dupTotal | $47.90 |
| scene3.noteRow | - Well done - Cut into 8 slices |
| scene3.editPizzaLabel | Was $8.50 Now $11.50 Difference +$3.00 (excl. GST) |
| scene3.finalSubtotal | $44.65 |
| scene3.finalGst | $6.70 |
| scene3.finalTotal | $51.35 |
| scene3.statusFinal | 10 items in cart \| Total (incl. GST): $51.35 |
| scene4.amountDueBeforePromo | $51.35 |
| scene4.promoStatus | PIZZA10: 10% off applied. Discount: $4.47 |
| scene4.promoDiscount | $4.47 |
| scene4.totalDue | $46.21 |
| scene4.change | $3.79 |
| scene4.completeText | approx. 30 minutes |
| scene5.statsBefore | All time: 8 orders \| Revenue: $153.98 \| Avg: $19.25 |
| scene5.resultCountSearch | 1 order |
| history.mainRow | Arsh Demo \| Auckland \| Cash \| $46.21 \| Active |
| history.detailDiscount | Discount (PIZZA10) -$4.47 |
| history.detailNet | Net $40.18 |
| history.detailGst | GST (15%) $6.03 |
| history.detailTotal | TOTAL (NZD) $46.21 |
| scene5.voidedStatus | Voided |
| scene5.statsAfter | All time: 7 orders \| Revenue: $139.32 \| Avg: $19.90 |
| scene5.voidDetailStatus | Status : Voided |
| scene5.voidDetailReason | Reason : Customer cancelled |
| seed1.total | $10.58 |
| seed2.total | $20.01 |
| seed3.total | $14.67 |
| seed4.total | $14.38 |
| seed5.total | $14.66 |
| seed6.total | $13.11 |
| seed7.total | $20.36 |
| report.orders | 7 |
| report.total | $139.32 |
| report.gst | $18.18 |
| report.avg | $19.90 |
| report.dailyRow | 7 \| $139.32 \| $18.18 |
| report.payCash | Cash \| 4 \| $91.53 |
| report.payCredit | Credit Card \| 2 \| $33.12 |
| report.payDebit | Debit Card \| 1 \| $14.67 |
| eod.orders | 7 |
| eod.revenue | $139.32 |
| eod.gst | $18.18 |
| eod.avg | $19.90 |
| eod.trustSummary | Voided: 1 order(s), $14.66 / Removed: 0 order(s) / Discounts: $7.66 total / PIZZA10 x1 -$4.47 / PIZZA20 x1 -$3.19 |
| eod.float | 100.00 |
| eod.cashSales | $91.53 |
| eod.cashExpected | $191.53 |
| eod.counted | 191.03 |
| eod.overShort | Short $0.50 |
| eod.savedStatus | Saved at |
| settings.shopName | Pizza Express NZ - DEMO |
| settings.shopAddress | DEMO - 1 Example Road, Auckland |
| settings.gstNumber | 000-000-000 |
| settings.priceLarge | 10.00 |
| settings.pinPlaceholder | configured (enter a new PIN to change, clear to disable) |
| settings.backupStatus | Last backup: today - 1 kept |
| scene8.minSize | 1000x640 logical (1250x800 physical pixels at 125%) |
| scene8.visible | btnAddPizzaToCart, btnConfirmOrder, toolbar buttons Order History, Sales Report, End of Day, Settings, About all report IsOffscreen = false |

Notes on how the driver compares: `eod.savedStatus` and `scene4.completeText` are prefix or substring
checks; `history.detail*`, `scene5.void*` are substring checks on the message text after collapsing runs of
spaces; the pipe-separated row keys compare the cell texts in column order; `eod.trustSummary` compares the
lines with the leading spaces trimmed and the `x1  -$4.47` spacing collapsed. In `Expected` the character
`\|` stands for a literal pipe.

## Not asserted

- The receipt print preview (after Submit Order, from History "Reprint Receipt", and the Z-report preview):
  the PrintPreviewDialog page is an image, so the shop header, the order ID, the line notes and the REPRINT
  mark can only be seen on screen, not read as text. The saved order is asserted through History "View
  Details" instead (`history.detail*`).
- The shop header on the receipt (shop name, DEMO address, phone, GST number) for the same reason.
- Crispness of text at 125% display scaling and that the window fits the screen (checked by the owner and
  by `LayoutFitTests` and `DpiAwarenessTests`; only the maximized state and the on-screen state of the
  buttons are asserted).
- Voice, captions and timing (the compose step measures them).
- Whether the staff PIN is asked again at the void and at Settings: it is skipped by the app when the PIN
  was entered less than 10 minutes earlier. The driver handles the prompt if it appears and does not assert it.
- The "Order ID" printed on receipts and in the reprint title: it is random (8 hex characters).

## Notes (spec items that cannot be shown as specified)

1. Pickup versus delivery, and the delivery fee. The app has no pickup option and no delivery fee: the
   Make Payment tab always asks for an address, and the only delivery feature is the delivery estimate
   (`DeliveryMinutes`, default 30, printed on the receipt and in the "Order Complete" message). The spec's
   `scene4.deliveryFee` is therefore dropped and every seed order has Type `Delivery`. The narration says
   "delivery address" and "delivery estimate" only; it never mentions a fee. Searched `*.cs` for a fee or
   delivery price: none exists (`AppConfig`, `CartService`, `CheckoutWorkflowService`).
2. Phone numbers. The contact-number validator accepts only an optional plus and 7 to 15 digits
   (`OrderValidator.ValidateContactNo`), so `021 000 0001` would be rejected. The demo uses `0210000001`
   and so on (still obviously fictional).
3. Customer name. "Arsh" is the first name; the app also requires a last name (`First Name is required`,
   `Last Name is required`), so the customer is "Arsh Demo". History search for "Arsh" finds only this order.
4. PIN asked again on void. The app reuses a PIN entered within 10 minutes (`OrderHistoryForm`
   `SensitiveActionAuthWindow`, `StaffAuthSession`), and the recorded run reaches scene 5 about 4 to 6 minutes
   after the login. The re-prompt will normally not appear. The narration only says that voiding is "protected
   by the staff PIN" and needs a reason. "Remove Order" always re-asks the PIN, but the spec asks for a void,
   so Remove is not shown.
5. Receipt on screen. The receipt can only be shown through the Print button of the receipt options dialog
   (Print Preview). "Save to File" and "Copy to Clipboard" are never clicked (file dialog, path and
   clipboard are not allowed in the video). The preview needs a Windows printer entry (Microsoft Print to PDF
   is enough); if the preview cannot open, the app shows its own warning dialog and the driver must stop.
6. Order Complete. "Submit Order" ends with a Yes/No box. "No" closes the whole app, so the driver always
   answers Yes. The box title is "Order Complete".
7. Currency format. The status bar, live total, promo message and the History detail text use the machine's
   current culture; the Review and Payment boxes use en-NZ. The owner's PC must have a dollar currency
   symbol (en-NZ or en-US). The driver aborts with a clear message otherwise.
8. Pizza entry rule. After "Order Complete" and after "Add Pizza to Cart" the default pizza (Small, Normal,
   quantity 1, no toppings) is only counted by Confirm Order if a pizza control was changed since. Seed
   order 7 therefore enters its plain Small pizza first (the new-order default counts) with "Add Pizza to
   Cart", then the Large pizza, then Confirm. In every other order each pizza has at least one changed control.
9. Gear glyph. The toolbar button reads "<gear glyph> Settings" (U+2699 then a space). Find it by a text that
   ends with "Settings", not by exact match, so this file stays ASCII.
10. Status bar and live total labels (`ToolStripStatusLabel`) have no Name. The driver finds the left status
    text as the label that starts with "Cart is empty" or ends with "in cart" text, and the live total as
    the label that starts with "Live total (incl. GST):". Other unnamed labels (History stats, Sales Report
    and End of Day KPI boxes, cash-up values) are found next to their caption label text.
11. Narration timing. Narration drives timing (decision D7). The line counts are sized for about 2.5 words per
    second against the scene targets; the real scene length is the longer of the narration and the actions.
    Cards 0 and 10 carry one short line each.
12. Exit. The only Exit click is step 8.6 at the end of the recorded scenes (the closing card is rendered
    by the compose step).
13. Not shown because they do not exist or cannot be shown cleanly: a delivery fee, pickup orders,
    named staff logins (the app has one shared PIN), "Remove Order" and "Export CSV" (file dialogs), the About
    box (shows the data folder path).

## Appendix A - Arithmetic

Rules, from the code:

- Prices ex-GST (`AppConfig`, mirrored in the Settings table, `DatabaseMigrator.cs:92-99`): Small 4.00, Medium
  7.00, Large 10.00, Extra Large 13.00; topping 0.75 per pizza (multiplied by the pizza quantity,
  `CartService.BuildPizzaItems`); drink can 1.45; water 1.25; side 3.00; dips free.
- GST 15% (`AppConfig.TaxRate`) is added on top: `gst = round(net * 0.15)` and `total = net + gst`, rounding
  away from zero at 2 decimals (`MoneyTruthService.RoundMoney`: `Math.Round(v, 2, MidpointRounding.AwayFromZero)`).
- Promo: `discount = round(subtotal * rate)` first, `net = subtotal - discount`, then GST on the net
  (`CartStateService.GetTotals`, `MoneyTruthService.Calculate`). PIZZA10 = 10%, PIZZA20 = 20%
  (`AppConfig.PromoCodes`). Both are below `ManagerApprovalDiscountRate` (0.50), so no PIN prompt.
- Live total = cart lines + pending selection, subtotal then `round(subtotal * 0.15)` (`LiveTotalService`).
- Formats: Review, Payment, Sales Report, History: `ToString("C2", en-NZ)`; status bar and live total:
  `{x:C2}` current culture (`Form1.cs:953,1044,1049`); `lvOrder` price column: `F2` with no dollar sign
  (`Form1.cs:1176`). Order Details dialog: `{x,8:C2}`, discount shown as `"-" + C2`.

Main order, scene 2 (pizza A: Large 10.00, Cheesy, quantity 2, Pepperoni + Mushroom):

| After | Subtotal | GST | Total |
|---|---|---|---|
| start screen (Small, Normal, 1) | 4.00 | 0.60 | 4.60 |
| Large | 10.00 | 1.50 | 11.50 |
| quantity 2 | 20.00 | 3.00 | 23.00 |
| + Pepperoni (0.75 x 2 = 1.50) | 21.50 | 3.225 -> 3.23 | 24.73 |
| + Mushroom (1.50) | 23.00 | 3.45 | 26.45 |

Pizza A in the cart: base line 2 x 10.00 = 20.00, two topping lines 2 x 0.75 = 1.50 each, so 3 lines, 23.00.
Status after adding: "3 items in cart | Total (incl. GST): $26.45".

Pizza B (Medium 7.00, Normal, quantity 1, Ham + Pineapple): 7.00 + 0.75 + 0.75 = 8.50.
Cart 23.00 + 8.50 = 31.50; GST 4.725 -> 4.73; total 36.23 (matches `scene2.liveAfterBConfig` and `scene2.statusAfterB`; 6 lines).

Extras (pending, in the live total only until Confirm):

| Ticked | Subtotal | GST | Total |
|---|---|---|---|
| + Coke x2 (2 x 1.45 = 2.90) | 34.40 | 5.16 | 39.56 |
| + Water x1 (1.25) | 35.65 | 5.3475 -> 5.35 | 41.00 |
| + Cheesy Garlic Bread (3.00) | 38.65 | 5.7975 -> 5.80 | 44.45 |

Scene 3 (Review boxes, no promo):

| Step | Subtotal | GST | Total |
|---|---|---|---|
| after Confirm (9 lines) | 38.65 | 5.80 | 44.45 |
| Coke 2 -> 3 (+1.45) | 40.10 | 6.015 -> 6.02 | 46.12 |
| Coke 3 -> 2 | 38.65 | 5.80 | 44.45 |
| duplicate Cheesy Garlic Bread (+3.00) | 41.65 | 6.2475 -> 6.25 | 47.90 |
| notes on pizza B (no money change) | 41.65 | 6.25 | 47.90 |
| Edit pizza B Medium -> Large: 10.00 + 1.50 = 11.50 (+3.00) | 44.65 | 6.6975 -> 6.70 | 51.35 |

Edit pizza label: was 8.50, now 11.50, difference +3.00 (`EditPizzaDialog.RefreshPrice`). Final cart: 10 lines
(pizza A 3, pizza B 3, Coke, Water, Garlic Bread, Garlic Bread copy). Notes row: chip "Well done" then free text
"Cut into 8 slices" gives "Well done - Cut into 8 slices" (`NoteFormatter`), rendered "  - Well done - Cut into 8 slices".

Scene 4 (promo PIZZA10 on 44.65): discount round(4.465) = 4.47; net 40.18; GST 40.18 x 0.15 = 6.027 -> 6.03;
total due 46.21; cash tendered 50.00; change 3.79. Review boxes keep showing the undiscounted 44.65 / 6.70 /
51.35 (they are display only; `Form1.cs:1275-1282`). Stored: Subtotal 44.65, Discount 4.47, Tax 6.03, Total 46.21.

Seed orders:

| # | Items (ex-GST) | Subtotal | Discount | Net | GST | Total |
|---|---|---|---|---|---|---|
| 1 | Medium 7.00 + Pepperoni 0.75 + Coke 1.45 | 9.20 | 0 | 9.20 | 1.38 | 10.58 |
| 2 | Large 10.00 + Ham 0.75 + Pineapple 0.75 + Onion Rings 3.00 + Sprite 2 x 1.45 | 17.40 | 0 | 17.40 | 2.61 | 20.01 |
| 3 | Extra Large 13.00 + Bacon 0.75 + Jalapeno 0.75 + Iced Tea 1.45 | 15.95 | 3.19 (PIZZA20) | 12.76 | 1.914 -> 1.91 | 14.67 |
| 4 | Small 2 x 4.00 + Mushroom 2 x 0.75 + Poutine 3.00 | 12.50 | 0 | 12.50 | 1.875 -> 1.88 | 14.38 |
| 5 | Large 10.00 + Pepperoni 0.75 + Extra Cheese 0.75 + Water 1.25 | 12.75 | 0 | 12.75 | 1.9125 -> 1.91 | 14.66 |
| 6 | Medium 7.00 + Mushroom 0.75 + Spinach 0.75 + Root Beer 2 x 1.45 | 11.40 | 0 | 11.40 | 1.71 | 13.11 |
| 7 | Large 10.00 + Ground Beef 0.75 + Bacon 0.75 + Pepperoni 0.75 + Small 4.00 + Diet Coke 1.45 | 17.70 | 0 | 17.70 | 2.655 -> 2.66 | 20.36 |
| main | see above | 44.65 | 4.47 (PIZZA10) | 40.18 | 6.027 -> 6.03 | 46.21 |

Payment checks for the seed orders: seed 1 change 9.42; seed 2 change 0.00 (paid 20.01 exact); seed 3 paid
14.67 exact; seed 4 change 0.62; seed 5 change 5.34; seed 6 paid 13.11 exact; seed 7 change 4.64.

Order History, before the void (8 orders, all Active; `OrderRepository.GetSummary` counts Active only):
revenue = 10.58 + 20.01 + 14.67 + 14.38 + 14.66 + 13.11 + 20.36 + 46.21 = 153.98; average 153.98 / 8 =
19.2475 -> 19.25 (`Math.Round` of a value whose third decimal is 7). Label: "All time:  8 orders  |  Revenue: $153.98  |  Avg: $19.25".

After voiding seed 5 (Voided orders are excluded from revenue, GST, payment and discount figures):
active orders 7; revenue 153.98 - 14.66 = 139.32; average 139.32 / 7 = 19.9028 -> 19.90.

Sales Report and End of Day (period = current month / today, the same seven orders):

- Revenue 10.58 + 20.01 + 14.67 + 14.38 + 13.11 + 20.36 + 46.21 = 139.32.
- GST (sum of stored tax) 1.38 + 2.61 + 1.91 + 1.88 + 1.71 + 2.66 + 6.03 = 18.18.
- Payment methods (ordered by revenue): Cash = 10.58 + 14.38 + 20.36 + 46.21 = 91.53 (4 orders); Credit
  Card = 20.01 + 13.11 = 33.12 (2); Debit Card 14.67 (1). Check 91.53 + 33.12 + 14.67 = 139.32.
- Daily Breakdown: one row for today, 7 orders, $139.32, $18.18.
- End of Day voids: seed 5 only, Total 14.66 (`GetStatusSummary`); removed 0.
- Discounts (active orders with a discount, ordered by amount): PIZZA10 x1 = 4.47; PIZZA20 x1 = 3.19; total 7.66.
- Cash-up: opening float 100.00 (Settings `CashFloat`); cash sales 91.53 (cash revenue, voided order excluded);
  expected in drawer = float + cash sales = 191.53 (`EndOfDayForm.RecalcCash`); counted 191.03; over/short =
  191.03 - 191.53 = -0.50, shown as "Short $0.50" (`DescribeVariance`).
- Settings backup status: the first start of the app in the empty demo folder creates `orders_auto_<today>.db`
  (`DatabaseBackupService.RunAutoBackup`, run after the migrations in `Program.InitializeDataStore`), later
  starts the same day add no file, so the status reads "Last backup: today - 1 kept" (`BackupStatus.Describe`).
  The GST number "000-000-000" is stored unchanged (9 digits: `SettingsForm.TryNormalizeValue`).

## Appendix B - Controls and texts for the driver

Find by AutomationId (the WinForms control Name) where a Name exists; otherwise by the visible text or the
AccessibleName shown in brackets.

| Scene | Action | Control Name or text |
|---|---|---|
| 1 | Staff Login dialog (before the main window) | title "Pizza Express - Staff Login"; buttons with text "0".."9", "CLR", "Back", "Unlock" |
| 1 | Main window | title starts "Pizza Express New Zealand"; tab control `tabControl1` (tabs "Place Your Order" `tabPage1`, "Confirm Your Order" `tabPage2`, "Make Payment" `tabPage3`) |
| 1 | Header toolbar (`flpOwnerToolbar`) buttons, no Names | "Order History", "Sales Report", "End of Day", "<gear> Settings", "About" |
| 1, 2, 3 | Status bar (StatusStrip at the window bottom) | left label text "Cart is empty..." or "N items in cart  \|  Total (incl. GST): $X"; right label "Live total (incl. GST):  $X" |
| 2 | Pizza size radios | `rbSizeSmall`, `rbSizeMedium`, `rbSizeLarge`, `rbSizeExtraLarge` |
| 2 | Crust radios | `rbCrustNormal`, `rbCrustCheesy`, `rbCrustSausage` |
| 2 | Pizza quantity | `nudPizzaQty` [Pizza Quantity, 1 to 20] |
| 2 | Topping check boxes (menu order) | `cbPepperoni`, `cbExtraCheese`, `cbMushroom`, `cbHam`, `cbBacon`, `cbGroundBeef`, `cbJalapeno`, `cbPineapple`, `cbDriedShrimps`, `cbAnchovies`, `cbSunDriedTomatoes`, `cbSpinach`, `cbRoastedGarlic`, `cbShreddedChicken` |
| 2 | Drinks (tick + quantity text box) | `cbCoke`/`txtQtyCoke`, `cbDietCoke`/`txtQtyDietCoke`, `cbIcedTea`/`txtQtyIcedTea`, `cbGingerAle`/`txtQtyGingerAle`, `cbSprite`/`txtQtySprite`, `cbRootBeer`/`txtQtyRootBeer`, `cbWater`/`txtQtyWater` (a ticked drink needs a quantity, or "Invalid Quantity" appears) |
| 2 | Other items | `cbChickenWings`, `cbPoutine`, `cbOnionRings`, `cbCheesyGarlicBread`, `cbGarlicDip`, `cbBBQDip`, `cbSourCreamDip` |
| 2 | Action bar buttons | `btnAddPizzaToCart` ("Add Pizza to Cart"), `btnConfirmOrder` ("Confirm Order"), `btnExit` ("Exit") |
| 2 | Message box after Add Pizza | title "Pizza Added", text "Pizza added to cart!...", button OK |
| 3 | Order list | `lvOrder` (columns "Items", "Quantity", "Price NZD"; rows are cart lines, price column has no dollar sign, topping names start with two spaces, note sub-rows start with "  - ") |
| 3 | Row context menu (right-click a row) | `menuIncreaseQty` "Increase quantity", `menuDecreaseQty` "Decrease quantity", `menuDuplicateLine` "Duplicate line", `menuEditPizza` "Edit pizza...", `menuEditNotes` "Edit notes...", `menuRemoveItem` "Remove selected item" |
| 3 | Notes dialog | title "Notes - <line name>"; check boxes "No onion", "Extra hot", "Light cheese", "Well done", "Cut in squares", "Allergy alert"; one text box (free text, the only edit control); buttons "OK", "Cancel" |
| 3 | Edit pizza dialog | title "Edit pizza - <pizza name>"; radios "Small", "Medium", "Large", "Extra Large" (size) and "Normal", "Cheesy", "Sausage" (crust); topping check boxes by topping name; spinner [Pizza quantity]; price label "Was ... Now ... Difference ... (excl. GST)"; buttons "&Save" (Name "Save"), "Cancel" |
| 3 | Review totals (disabled text boxes, readable) | `txtSubtotal` [Subtotal], `txtTax` [GST Amount], `txtTotalDue` [Total Due] |
| 3 | Review action bar | `btnOrderAgain` "Order Again", `btnClearOrder` "Clear Order", `btnCheckOut` "Check Out" |
| 4 | Customer fields | `txtFirstName`, `txtLastName`, `txtAddress`, `txtCity`, `cboRegion` (drop-down list of NZ regions), `txtPostalCode` (4 digits), `txtContactNo` (7-15 digits), `txtEmail` (optional) |
| 4 | Promo | `txtPromoCode`, `btnApplyPromo` "Apply", `lblPromoStatus` |
| 4 | Payment | `cboPaymentMethod` (drop-down list: "Cash", "Credit Card", "Debit Card"), `txtCardOrPromo` (reference; enabled for non-cash only), `txtAmountDue` [Amount Due], `txtAmountPaid` [Amount Paid], `btnPay` "Pay", `txtChange` [Change], `btnSubmitOrder` "Submit Order", `btnGoBack` "Go Back" |
| 4 | Receipt options dialog (after Submit) | title "Order Confirmed" followed by an em dash and "Receipt Options" (match by the start "Order Confirmed"); buttons "Save to File", "Copy to Clipboard", "Print", "Skip". Only "Print" and "Skip" are ever clicked |
| 4, 5, 6 | Print preview | window titled "Print Preview" followed by an em dash and "Order Receipt" or "End of Day Report" (match by the start "Print Preview"); close with the window close button |
| 4 | Message box at the end | title "Order Complete", text "Thanks for ordering at Pizza Express!... delivered in approx. 30 minutes...", buttons "Yes" and "No" (click Yes) |
| 5 | Order History window | title "Pizza Express - Order History"; search text box (the edit control beside the label "Search:"); count label "N order(s)"; stats label starts "All time:"; list view with columns "Date / Time", "Customer", "Region", "Payment", "Total (NZD)", "Status"; buttons "View Details", "Void Order", "Reprint Receipt", "Remove Order", "Export CSV", "Close" (never click "Remove Order" or "Export CSV") |
| 5 | Reprint dialog | title "Reprint Receipt - Order <id>"; same four buttons as the receipt options dialog |
| 5 | Void flow | optional Staff Login dialog (see scene 1), then dialog titled "Void Order": list "Customer cancelled", "Wrong order", "Payment problem", "Test order", "Other" [Reason]; text box [Reason note]; buttons "Void Order" (enabled after a reason is picked) and "Cancel" |
| 5 | Message box "Order Details" | text lines like "Discount (PIZZA10)  -$4.47", "Net  $40.18", "GST (15%)  $6.03", "TOTAL (NZD)  $46.21", "Status      : Voided", "Reason      : Customer cancelled"; button OK |
| 6 | Sales Report window | title starts "Pizza Express" and ends "Sales Report" (em dash between); opens on the current month; KPI value labels sit under the captions "ORDERS", "REVENUE", "GST", "AVG ORDER"; lists under group titles "Daily Breakdown" (columns Date, Orders, Revenue, GST), "Top Items", "Payment Methods" (columns Method, Orders, Revenue); buttons "Today", "This Week", "This Month", "Run Report", "Export CSV" (never), "Close" |
| 6 | End of Day window | title starts "Pizza Express" and contains "End of Day Report"; same KPI captions; group "Voids & Discounts Today" (label text as in `eod.trustSummary`); group "Cash-up" with text boxes [Opening float], [Counted cash], [Cash-up note], value labels beside the captions "Cash sales today", "Expected in drawer", "Over / short"; buttons "Save cash-up", "Print Report", "Export CSV" (never), "Close"; status label "Saved at HH:mm" |
| 7 | Settings window | title "Pizza Express - Settings"; grid columns "Setting" (read-only) and "Value" (double-click a cell to edit); row names "Shop Name (receipt header)", "Shop Address (receipt header)", "Shop Phone (receipt header)", "GST Number (8 or 9 digits, optional)", "Staff PIN (leave blank to disable)", "Opening Cash Float ($)", "Pizza Price - Large ($)" (and Small, Medium, Extra Large), "Topping Price ($)", "Drink Can Price ($)", "Water Price ($)", "Side Item Price ($)", "Delivery Estimate (minutes)"; label `lblBackupStatus`; buttons "Save Changes", "Cancel", plus "Backup DB...", "Restore DB...", "View Auto-Backups" (never click: file dialogs and paths) |
| 7 | Settings after Save (seed pass only) | message box "Saved" ("Settings saved successfully."), button OK; the form then closes |
| 8 | Window resize | main window `Form1`: WindowPattern Normal then TransformPattern Resize to the minimum size; `flpOrderCards` scrolls; pinned bars `pnlOrderActions`, `pnlReviewActions` and the header `pnlHeader` / `flpOwnerToolbar` stay visible |
| 8 | Exit | `btnExit`; message box "Exit" ("Are you sure you want to exit?"), button Yes |

Sources checked while writing this file: `Config/AppConfig.cs`, `Services/CartService.cs`,
`Services/CartStateService.cs`, `Services/MoneyTruthService.cs`, `Services/PromoEngine.cs`,
`Services/LiveTotalService.cs`, `Services/OrderValidator.cs`, `Services/OrderRepository.cs`,
`Services/PaymentReferenceHelper.cs`, `Services/PinSecurity.cs`, `Services/StaffAuthSession.cs`,
`Infrastructure/DatabaseMigrator.cs`, `Infrastructure/BackupStatus.cs`, `Form1.cs`, `Form1.Designer.cs`,
`Form1.Layout.cs`, `OrderHistoryForm.cs`, `Forms/SalesReportForm.cs`, `Forms/EndOfDayForm.cs`,
`Forms/SettingsForm.cs`, `Forms/PinLoginForm.cs`, `Forms/ReasonDialog.cs`, `Forms/LineNotesDialog.cs`,
`Forms/EditPizzaDialog.cs`, `Forms/ReceiptOptionsDialog.cs`, `Forms/ReceiptPrinter.cs`, `Program.cs`,
`README.md` (feature list, lines 19-65) and `CHANGELOG.md` (v2.80.0 to v2.82.0).
