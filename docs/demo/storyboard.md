# Pizza Express NZ POS - Demo Video Storyboard

Single source for the demo video: scenes, narration lines (also the captions), card text, seed data, the
main order and the expected money values. The C# `DemoDriver` and `scripts/Record-Demo.ps1` parse the pipe
tables below. Plain ASCII only. Binding spec: `docs/superpowers/prompts/2026-12-08-demo-video-prompt.md`.

Verified against app version 2.82.0 (`AssemblyInfo.cs`), the README, CHANGELOG and the code (see the appendices
for sources). Every money value was computed from the real default prices and rules (appendix A).
Round 2 (owner request: cover the whole product at a natural pace) added the `## Coverage` and `## Timing`
sections, six on-camera features and a second on-camera order paid by card.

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
| 1 | Start | 25 |
| 2 | Build an order | 60 |
| 3 | Review the cart | 65 |
| 4 | Checkout | 66 |
| 5 | Order history | 54 |
| 6 | Reports | 51 |
| 7 | Settings | 28 |
| 8 | Fits every screen | 25 |
| 9 | Built to be trusted (card) | 15 |
| 10 | Closing card | 5 |

Total 399 s (6:39). See `## Timing` for how the seconds were estimated.

## Cards

Placeholders: `{version}` is replaced by the app version without a leading "v" (for example 2.82.0),
`{tests}` by the measured passing test count (a plain integer), `{coverage}` by the measured line coverage
without a percent sign (for example 96.6), `{gate}` by the coverage gate without a percent sign (an integer,
75 today, read from the CI/validation script). The text writes the "v" and the "%" itself.

| Card | Line | Text |
|---|---|---|
| title | 1 | Pizza Express NZ POS |
| title | 2 | Presented by Arsh |
| title | 3 | Version {version} |
| title | 4 | Demo data |
| trust | 1 | Built to be trusted |
| trust | 2 | {tests} automated tests passing |
| trust | 3 | {coverage}% code coverage (gate: {gate}%) |
| trust | 4 | Release check: build, tests, coverage, package |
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
| s1-03 | 1 | The window fills my screen with sharp text, and the owner tools sit along the top. |
| s1-04 | 1 | Pressing F1 shows the keyboard shortcuts, so a busy cashier can skip the mouse. |
| s2-01 | 2 | Let's take an order. The first customer wants a large pizza with a cheesy crust. |
| s2-02 | 2 | They want two of them, so I set the quantity to two. |
| s2-03 | 2 | I tick pepperoni and mushroom, and the total changes with every click. |
| s2-04 | 2 | The status bar and the live total both include GST, so there are no surprises at the counter. |
| s2-05 | 2 | I add this pizza to the cart. It now has three lines: the pizza and its two toppings. |
| s2-06 | 2 | A second, different pizza next: a medium with ham and pineapple. |
| s2-07 | 2 | Then two cans of Coke, a bottled water, and a cheesy garlic bread on the side. |
| s2-08 | 2 | I add onion rings too, and the live total already includes everything I have ticked. |
| s2-09 | 2 | When it looks right, I press Confirm Order to review the cart. |
| s3-01 | 3 | This is the review screen. Every line, the amount before tax, the GST and the total are here. |
| s3-02 | 3 | I right-click a line to raise or lower the quantity. Two Cokes become three. |
| s3-03 | 3 | And back to two. The totals follow every change straight away. |
| s3-04 | 3 | If the customer drops the onion rings, I remove that line, and the total drops with it. |
| s3-05 | 3 | I can duplicate a line too, so a second garlic bread is one click. |
| s3-06 | 3 | I add a note to a line: a quick chip plus a few words of my own. It prints on the receipt. |
| s3-07 | 3 | The customer changes their mind about the medium pizza, so I choose Edit pizza. |
| s3-08 | 3 | I switch it to a large. The dialog shows the old price, the new price and the difference. |
| s3-09 | 3 | Clear Order asks first, so a stray click cannot wipe the cart. I say no and carry on. |
| s4-01 | 4 | Time to check out. I enter the customer, Arsh, and the delivery address. The app checks as I type. |
| s4-02 | 4 | PIZZA10 takes ten percent off. Bigger discounts, such as a free order, need the staff PIN. |
| s4-03 | 4 | The amount due now includes the discount, and GST is worked out on the discounted price. |
| s4-04 | 4 | If the customer hands over too little, the app says so. Fifty dollars works, and shows the change. |
| s4-05 | 4 | I submit the order. It is saved first, and only then does the receipt appear. |
| s4-06 | 4 | The receipt starts with the shop details and shows the order ID. |
| s4-07 | 4 | The next customer pays by card. It is the default pizza, so I go straight to checkout. |
| s4-08 | 4 | I pick Credit Card and type a payment reference. The app never keeps the full card number. |
| s4-09 | 4 | Submit saves the sale, and I skip the receipt this time. |
| s5-01 | 5 | Order History keeps every sale. I search for Arsh, and my order is right there. |
| s5-02 | 5 | View Details shows every line with the discount, the GST and the total. |
| s5-03 | 5 | Reprint Receipt rebuilds the receipt from the saved order, with the shop details on top. |
| s5-04 | 5 | Now a mistake. This earlier order was cancelled, so I select it and choose Void Order. |
| s5-05 | 5 | Voiding needs the staff PIN and a reason. The order stays in the list, marked Voided. |
| s5-06 | 5 | Remove Order is stronger. It always asks for the PIN again, and it needs a reason too. |
| s5-07 | 5 | The order is hidden from the list but never deleted. Show removed brings it back. |
| s5-08 | 5 | The totals at the top just dropped: voided and removed orders do not count. |
| s6-01 | 6 | Now the reports. Alt+R opens the Sales Report, which adds up every real order this month. |
| s6-02 | 6 | It shows orders, revenue, GST and the average order. Voided and removed orders are left out. |
| s6-03 | 6 | The payment split and the top items sit below, and my order is in the totals. |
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
| s9-01 | 9 | Before every release, one command builds and tests everything, and the numbers are on screen. |
| s9-02 | 9 | Your data stays on the shop PC, PINs are stored scrambled, and the whole stack costs nothing. |
| s10-01 | 10 | Thank you for watching. I'm Arsh. |

## Seed

The unrecorded seed pass: delete and re-create the demo data folder, launch the app (no PIN set, so no
login), set the Settings below (the PIN last, together with the others in one Save), place the eight orders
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
| 8 | Delivery | Zed Test | 0210000009 | 2 Example Close; Auckland; Auckland; 1023 | pizza(Small,Normal,1,Pepperoni) | Cash; 10.00; - | - | total $5.46; REMOVED on camera in scene 5, reason "Test order" |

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
`press-key` sends the key chord with `SendInput`. Steps 4.26 to 4.42 are the second, card-paid order (the
"quick order"; the customer is "Sam Quick"; no phone, city or region).

| Step | Scene | Action | Target | Value |
|---|---|---|---|---|
| 1.1 | 1 | launch | app with demo folder | PIZZAEXPRESS_DATA_DIR |
| 1.2 | 1 | type-pin | Staff Login keypad | StaffPin from Seed, then Unlock |
| 1.3 | 1 | assert | status bar left label | scene1.status |
| 1.4 | 1 | press-key | main window | F1 |
| 1.5 | 1 | assert | Keyboard Shortcuts dialog (title starts "Keyboard Shortcuts") list row | scene1.helpRow |
| 1.6 | 1 | click | "Close" in the Keyboard Shortcuts dialog | - |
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
| 2.25 | 2 | assert | live total label | scene2.liveAfterBread |
| 2.26 | 2 | check | cbOnionRings | - |
| 2.27 | 2 | assert | live total label | scene2.liveTotal |
| 2.28 | 2 | click | btnConfirmOrder | - |
| 3.1 | 3 | assert | status bar left label | scene3.statusConfirm |
| 3.2 | 3 | assert | txtSubtotal | scene3.reviewSubtotal |
| 3.3 | 3 | assert | txtTax | scene3.reviewGst |
| 3.4 | 3 | assert | txtTotalDue | scene3.reviewTotal |
| 3.5 | 3 | right-click-menu | lvOrder row "Coke - Can" | menuIncreaseQty |
| 3.6 | 3 | assert | txtSubtotal, txtTax, txtTotalDue | scene3.incSubtotal, scene3.incGst, scene3.incTotal |
| 3.7 | 3 | right-click-menu | lvOrder row "Coke - Can" | menuDecreaseQty |
| 3.8 | 3 | assert | txtTotalDue | scene3.reviewTotal |
| 3.9 | 3 | right-click-menu | lvOrder row "Onion Rings" | menuRemoveItem |
| 3.10 | 3 | assert | txtSubtotal, txtTax, txtTotalDue | scene3.removeSubtotal, scene3.removeGst, scene3.removeTotal |
| 3.11 | 3 | assert | status bar left label | scene3.statusRemoved |
| 3.12 | 3 | right-click-menu | lvOrder row "Cheesy Garlic Bread" | menuDuplicateLine |
| 3.13 | 3 | assert | txtSubtotal, txtTax, txtTotalDue | scene3.dupSubtotal, scene3.dupGst, scene3.dupTotal |
| 3.14 | 3 | right-click-menu | lvOrder row "Normal Crust Medium Pizza" | menuEditNotes |
| 3.15 | 3 | notes-dialog | chip "Well done" ticked; free text | Cut into 8 slices |
| 3.16 | 3 | assert | lvOrder note sub-row under the pizza | scene3.noteRow |
| 3.17 | 3 | assert | txtTotalDue | scene3.dupTotal |
| 3.18 | 3 | right-click-menu | lvOrder row "Normal Crust Medium Pizza" | menuEditPizza |
| 3.19 | 3 | edit-pizza-dialog | size radio "Large" | - |
| 3.20 | 3 | assert | edit-pizza price label | scene3.editPizzaLabel |
| 3.21 | 3 | click | Save button (text "Save") | - |
| 3.22 | 3 | assert | txtSubtotal, txtTax, txtTotalDue | scene3.finalSubtotal, scene3.finalGst, scene3.finalTotal |
| 3.23 | 3 | assert | status bar left label | scene3.statusFinal |
| 3.24 | 3 | click | btnClearOrder | - |
| 3.25 | 3 | assert | message box "Clear Order" text | scene3.clearPrompt |
| 3.26 | 3 | dismiss | message box "Clear Order" | No |
| 3.27 | 3 | assert | txtTotalDue | scene3.finalTotal |
| 3.28 | 3 | click | btnCheckOut | - |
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
| 4.14 | 4 | type | txtAmountPaid | 40.00 |
| 4.15 | 4 | click | btnPay | - |
| 4.16 | 4 | assert | message box "Payment Error" text | scene4.shortPayError |
| 4.17 | 4 | dismiss | message box "Payment Error" | OK |
| 4.18 | 4 | type | txtAmountPaid (select all, then type) | 50.00 |
| 4.19 | 4 | click | btnPay | - |
| 4.20 | 4 | assert | txtChange | scene4.change |
| 4.21 | 4 | click | btnSubmitOrder | - |
| 4.22 | 4 | click | receipt dialog button "Print" | - |
| 4.23 | 4 | wait-and-close | Print Preview window (title starts "Print Preview") | close with the window close button |
| 4.24 | 4 | assert | "Order Complete" message text | scene4.completeText |
| 4.25 | 4 | dismiss | message box "Order Complete" | Yes |
| 4.26 | 4 | assert | status bar left label | scene4.quickStatus |
| 4.27 | 4 | click | btnConfirmOrder (the default pizza is still pending, nothing to tick) | - |
| 4.28 | 4 | assert | txtSubtotal, txtTax, txtTotalDue | scene4.quickSubtotal, scene4.quickGst, scene4.quickTotal |
| 4.29 | 4 | click | btnCheckOut | - |
| 4.30 | 4 | type | txtFirstName | Sam |
| 4.31 | 4 | type | txtLastName | Quick |
| 4.32 | 4 | type | txtAddress | 1 Example Street |
| 4.33 | 4 | type | txtPostalCode | 1010 |
| 4.34 | 4 | select | cboPaymentMethod | Credit Card |
| 4.35 | 4 | type | txtCardOrPromo | DEMO-0004 |
| 4.36 | 4 | type | txtAmountPaid | 4.60 |
| 4.37 | 4 | click | btnPay | - |
| 4.38 | 4 | assert | txtAmountDue | scene4.quickTotal |
| 4.39 | 4 | assert | txtChange | scene4.quickChange |
| 4.40 | 4 | click | btnSubmitOrder | - |
| 4.41 | 4 | click | receipt dialog button "Skip" | - |
| 4.42 | 4 | dismiss | message box "Order Complete" | Yes |
| 5.1 | 5 | click | toolbar button "Order History" | - |
| 5.2 | 5 | assert | history stats label | scene5.statsBefore |
| 5.3 | 5 | type | history search box | Arsh |
| 5.4 | 5 | assert | history result count label | scene5.resultCountSearch |
| 5.5 | 5 | assert | history first row (cells after the Date/Time column) | history.mainRow |
| 5.6 | 5 | click | "View Details" (row selected) | - |
| 5.7 | 5 | assert | "Order Details" message text | history.detailDiscount, history.detailNet, history.detailGst, history.detailTotal |
| 5.8 | 5 | dismiss | message box "Order Details" | OK |
| 5.9 | 5 | click | "Reprint Receipt" | - |
| 5.10 | 5 | click | receipt dialog button "Print" | - |
| 5.11 | 5 | wait-and-close | Print Preview window | close with the window close button |
| 5.12 | 5 | clear | history search box | (empty) |
| 5.13 | 5 | assert | history result count label | scene5.resultCountAll |
| 5.14 | 5 | select | history row for customer "Olivia Test" | - |
| 5.15 | 5 | click | "Void Order" | - |
| 5.16 | 5 | optional-pin | Staff Login keypad (only if the PIN is asked again) | StaffPin from Seed, then Unlock |
| 5.17 | 5 | reason-dialog | list item "Customer cancelled", then button "Void Order" | - |
| 5.18 | 5 | assert | history row for "Olivia Test", Status cell | scene5.voidedStatus |
| 5.19 | 5 | click | "View Details" (voided row selected) | - |
| 5.20 | 5 | assert | "Order Details" message text | scene5.voidDetailStatus, scene5.voidDetailReason |
| 5.21 | 5 | dismiss | message box "Order Details" | OK |
| 5.22 | 5 | select | history row for customer "Zed Test" | - |
| 5.23 | 5 | click | "Remove Order" | - |
| 5.24 | 5 | type-pin | Staff Login keypad (always asked for Remove Order) | StaffPin from Seed, then Unlock |
| 5.25 | 5 | reason-dialog | list item "Test order", then button "Remove Order" | - |
| 5.26 | 5 | assert | history result count label (the removed order is hidden) | scene5.countAfterRemove |
| 5.27 | 5 | check | "Show removed" check box | - |
| 5.28 | 5 | assert | history row for "Zed Test", Status cell; result count label | scene5.removedStatus, scene5.countShowRemoved |
| 5.29 | 5 | uncheck | "Show removed" check box | - |
| 5.30 | 5 | assert | history stats label | scene5.statsAfter |
| 5.31 | 5 | click | "Close" | - |
| 6.1 | 6 | press-key | main window | Alt+R (opens the Sales Report) |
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
| scene1.helpRow | Alt+R Open Sales Report (period) |
| scene2.statusLarge | Cart is empty - current pizza $11.50 |
| scene2.livePizzaA | Live total (incl. GST): $26.45 |
| scene2.statusAfterA | 3 items in cart \| Total (incl. GST): $26.45 |
| scene2.liveAfterBConfig | Live total (incl. GST): $36.23 |
| scene2.statusAfterB | 6 items in cart \| Total (incl. GST): $36.23 |
| scene2.liveAfterCoke | Live total (incl. GST): $39.56 |
| scene2.liveAfterWater | Live total (incl. GST): $41.00 |
| scene2.liveAfterBread | Live total (incl. GST): $44.45 |
| scene2.liveTotal | Live total (incl. GST): $47.90 |
| scene3.statusConfirm | 10 items in cart \| Total (incl. GST): $47.90 |
| scene3.reviewSubtotal | $41.65 |
| scene3.reviewGst | $6.25 |
| scene3.reviewTotal | $47.90 |
| scene3.incSubtotal | $43.10 |
| scene3.incGst | $6.47 |
| scene3.incTotal | $49.57 |
| scene3.removeSubtotal | $38.65 |
| scene3.removeGst | $5.80 |
| scene3.removeTotal | $44.45 |
| scene3.statusRemoved | 9 items in cart \| Total (incl. GST): $44.45 |
| scene3.dupSubtotal | $41.65 |
| scene3.dupGst | $6.25 |
| scene3.dupTotal | $47.90 |
| scene3.noteRow | - Well done - Cut into 8 slices |
| scene3.editPizzaLabel | Was $8.50 Now $11.50 Difference +$3.00 (excl. GST) |
| scene3.finalSubtotal | $44.65 |
| scene3.finalGst | $6.70 |
| scene3.finalTotal | $51.35 |
| scene3.statusFinal | 10 items in cart \| Total (incl. GST): $51.35 |
| scene3.clearPrompt | This will remove all items from the order. Are you sure? |
| scene4.amountDueBeforePromo | $51.35 |
| scene4.promoStatus | PIZZA10: 10% off applied. Discount: $4.47 |
| scene4.promoDiscount | $4.47 |
| scene4.totalDue | $46.21 |
| scene4.shortPayError | Amount paid is less than the total due. Please pay your balance. |
| scene4.change | $3.79 |
| scene4.completeText | approx. 30 minutes |
| scene4.quickStatus | Cart is empty - current pizza $4.60 |
| scene4.quickSubtotal | $4.00 |
| scene4.quickGst | $0.60 |
| scene4.quickTotal | $4.60 |
| scene4.quickChange | $0.00 |
| scene5.statsBefore | All time: 10 orders \| Revenue: $164.04 \| Avg: $16.40 |
| scene5.resultCountSearch | 1 order |
| scene5.resultCountAll | 10 orders |
| history.mainRow | Arsh Demo \| Auckland \| Cash \| $46.21 \| Active |
| history.detailDiscount | Discount (PIZZA10) -$4.47 |
| history.detailNet | Net $40.18 |
| history.detailGst | GST (15%) $6.03 |
| history.detailTotal | TOTAL (NZD) $46.21 |
| scene5.voidedStatus | Voided |
| scene5.voidDetailStatus | Status : Voided |
| scene5.voidDetailReason | Reason : Customer cancelled |
| scene5.countAfterRemove | 9 orders |
| scene5.removedStatus | Removed |
| scene5.countShowRemoved | 10 orders |
| scene5.statsAfter | All time: 8 orders \| Revenue: $143.92 \| Avg: $17.99 |
| seed1.total | $10.58 |
| seed2.total | $20.01 |
| seed3.total | $14.67 |
| seed4.total | $14.38 |
| seed5.total | $14.66 |
| seed6.total | $13.11 |
| seed7.total | $20.36 |
| seed8.total | $5.46 |
| report.orders | 8 |
| report.total | $143.92 |
| report.gst | $18.78 |
| report.avg | $17.99 |
| report.dailyRow | 8 \| $143.92 \| $18.78 |
| report.payCash | Cash \| 4 \| $91.53 |
| report.payCredit | Credit Card \| 3 \| $37.72 |
| report.payDebit | Debit Card \| 1 \| $14.67 |
| eod.orders | 8 |
| eod.revenue | $143.92 |
| eod.gst | $18.78 |
| eod.avg | $17.99 |
| eod.trustSummary | Voided: 1 order(s), $14.66 / Removed: 1 order(s) / Discounts: $7.66 total / PIZZA10 x1 -$4.47 / PIZZA20 x1 -$3.19 |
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
`\|` stands for a literal pipe. `history.mainRow` skips the Date/Time column (the first column, which holds
the order time and is never asserted): it lists the Customer, Region, Payment, Total and Status cells.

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
  (The PIN prompt at "Remove Order" always appears and is typed on camera, step 5.24.)
- The "Order ID" printed on receipts and in the reprint title: it is random (8 hex characters).
- Inline red/green colouring of the postal code, phone and email boxes (colour only, not text).

## Coverage

Not machine-read. Every user-facing feature in the README ("Key Features"), the user stories (US-01 to
US-38) and the CHANGELOG (v2.70.0 to v2.82.0), and where the video covers it. "Seeded" means placed by the
unrecorded seed pass and visible later in History and the reports.

| Feature | Where | Status |
|---|---|---|
| Pizza sizes (US-01) | Small = start screen (scene 1/2), Large and Medium on camera (scene 2), Extra Large seeded (order 3) | shown |
| Crust types (US-02) | Cheesy on camera (scene 2), Normal on camera (pizza B), Sausage seeded | shown |
| Toppings and topping prices (US-03, US-04) | Pepperoni, Mushroom, Ham, Pineapple on camera; the group box title shows $0.75 | shown |
| Pizza quantity (US-30) and toppings scale with quantity (v2.76) | scene 2 quantity 2 (toppings 2 x 0.75) | shown |
| Several different pizzas in one order (US-31) | scene 2, Add Pizza to Cart twice | shown |
| Default pizza on startup (US-25) | start status "current pizza $4.60"; the quick order uses it unchanged (scene 4) | shown |
| Canned drinks, quantity, water (US-05 to US-07) | Coke x2 and Water on camera; other drinks seeded | shown |
| Numeric-only drink quantity (US-08) | would need typing a letter and showing nothing happens | not shown: no visible result worth the time |
| Side items, free dips (US-09, US-10) | Cheesy Garlic Bread and Onion Rings on camera; Poutine seeded; dips not used | shown (dips not shown: a free line adds nothing to the money chain) |
| Live total and status bar (v2.82) | scene 2 | shown |
| Itemised review, GST breakdown (US-11, US-12) | scene 3 | shown |
| Quantity up/down, duplicate (v2.73, v2.75) | scene 3 (Coke up/down, Garlic Bread duplicate) | shown (pizza-group duplicate not shown) |
| Remove a cart line (v2.72, US-14 related) | scene 3 (Onion Rings) | shown (added in round 2) |
| Clear Order with confirm (US-14) | scene 3, answered No on camera so the order survives | shown (added in round 2) |
| Cart line notes (v2.74) | scene 3 | shown |
| Edit pizza with price difference (US-32, v2.78) | scene 3 | shown |
| Go Back and Order Again (US-13) | keyboard Escape/Go Back buttons | not shown: pure navigation, no new information |
| Delivery information, regions (US-15, US-16) | scene 4, customer typed, region chosen | shown |
| NZ postal code, phone, email validation (US-21) | valid values typed with the checks running; error colours not shown | shown (error states not shown) |
| Payment methods (US-17) | Cash and Credit Card on camera, Debit Card seeded | shown |
| Cash amount, change, short-payment warning (US-18 to US-20) | scene 4: $40 refused, $50 gives $3.79 change | shown (warning added in round 2) |
| Promo code as a discount (US-36, v2.81) | PIZZA10 on camera; PIZZA20 seeded; 50%+ codes (FREESHIP) need the PIN: narrated only | shown (FREESHIP not shown: it would add a second PIN prompt and a free order that breaks the money chain) |
| Non-cash reference, no full card number | Credit Card with reference on camera (quick order) and seeded orders 2, 3, 6 | shown (added in round 2) |
| Order confirmation, delivery estimate, place another order (US-22, US-23) | scene 4 "Order Complete" box, Yes each time | shown |
| Exit after order (US-24) | Exit with confirm at the end of scene 8 | shown |
| Full state reset on new order (US-27) | the quick order starts clean after the main order | shown (implicitly) |
| Receipt with shop header, order ID, discount/net/GST order (v2.70, v2.80) | print preview after Submit (scene 4) | shown (image only, not asserted) |
| Receipt save to file / copy to clipboard | file dialog, clipboard | not shown: video rules (the Receipt Options dialog shows the buttons briefly, never clicked) |
| Order History search, details, sort, date filter | search and details on camera; sort and date range not used | shown (sort, date filter and Order ID search not shown: no new money information) |
| Reprint Receipt (v2.80, US-34) | scene 5 | shown |
| Void with reason (US-33, v2.80) | scene 5 | shown |
| Remove Order (not delete), always re-asks the PIN, Show removed (US-33, v2.80) | scene 5 | shown (added in round 2) |
| Order History CSV export | file dialog | not shown: video rules |
| Sales Report (date range, daily, top items, payments) | scene 6, default month; Today, This Week, This Month buttons not clicked | shown |
| Sales Report CSV export, End of Day CSV | file dialog | not shown: video rules |
| End of Day Z-report, voids and discounts summary (v2.81) | scene 6 | shown |
| End-of-day cash-up float, counted, over/short, saved (US-37, v2.81) | scene 6 | shown |
| Z-report print preview | scene 6 | shown |
| Shop details on receipts (v2.80, US-34) | seeded in Settings, visible in scene 7 and in the receipt previews | shown |
| Price settings (US-04 area) | scene 7 shows the price rows | shown (editing a price is not shown: the demo prices must stay as computed) |
| Staff PIN: keypad login, hashing, shared session (US-37 area, README Staff Trust) | scene 1, PIN keypad; scene 7 shows the placeholder instead of the PIN; Remove Order re-asks the PIN | shown |
| PIN lockout after repeated failures, legacy PIN upgrade, blank PIN (single operator) | wrong PINs would lock the keypad; legacy upgrade needs old data; blank PIN is the seed pass | not shown (blank PIN: seeded only) |
| Backup status in Settings (US-35, v2.80) | scene 7 "Last backup: today - 1 kept" | shown |
| Main-screen warning when backups are stale | needs an old or missing backup file | not shown: would need file manipulation |
| Manual backup, restore, auto-backup list | file dialogs and folder paths | not shown: video rules |
| Keyboard shortcuts (F1 list, Alt+C, Alt+K, Alt+Y, Alt+H, Alt+R, Alt+E, Alt+W, Esc) | F1 list on camera (scene 1), Alt+R opens the Sales Report (scene 6) | shown (added in round 2) |
| Screen fit, DPI awareness, minimum size, owner toolbar (US-38, v2.82) | scenes 1 and 8 | shown |
| Read-only calculated fields, contextual card field, Confirm gating (US-26, US-28, US-29) | calculated boxes and reference box visible in scenes 3 and 4 | shown (implicitly) |
| Failed save shows "Order Not Saved", collision-safe order IDs, culture-safe prices, unreadable-database recovery (v2.77) | need a failing disk or database | not shown: cannot be triggered safely |
| About box | shows the data folder path | not shown: video rules |

## Timing

Not machine-read. The pacing model (see the plan, Global Constraints "Pacing"): TTS rate -1 about 2.5
words per second, 0.5 s after each narration line, mouse move + hover + click about 0.7 s, typing 70 ms per
character, at least 1.2 s hold after every visible result. The driver starts a line's actions together
with its voice and waits for the longer of the two (decision D7), so a scene is about the sum over its lines
of max(voice, actions). Words are counted from the Narration table.

| Scene | Lines | Voice (s) | Actions longer than voice | Estimate (s) | Seconds column |
|---|---|---|---|---|---|
| 0 | 1 | 3.7 | card only | 5 (card) | 5 |
| 1 | 4 | 24.4 | PIN digits and F1 dialog fit inside the lines | 25 | 25 |
| 2 | 9 | 56.1 | second pizza + Add dialogs (+2), side ticks (+1) | 59 | 60 |
| 3 | 9 | 62.9 | notes dialog (+1), edit pizza and Clear Order (+1) | 65 | 65 |
| 4 | 9 | 60.9 | customer typing (+2), short-pay retry (+1), quick-order typing (+2) | 66 | 66 |
| 5 | 8 | 52.4 | PIN keypad, reason dialogs and Show removed (+1) | 53 | 54 |
| 6 | 7 | 49.5 | Z-report preview (+1.6) | 51 | 51 |
| 7 | 5 | 27.7 | optional PIN prompt if it appears (+5, not counted) | 28 | 28 |
| 8 | 4 | 24.0 | resize and maximize animation (+1) | 25 | 25 |
| 9 | 2 | 14.2 | card only | 15 (card) | 15 |
| 10 | 1 | 2.9 | card only | 5 (card) | 5 |

Total 399 s = 6:39, inside the 6:00 to 6:50 range; every scene is within the plan's +-30% of its target.
Longest stretch of actions with no narration: none planned (every action group sits under a line); the
longest action group is the quick-order checkout (about 8.6 s, spread over s4-07 and s4-08).

## Notes (spec items that cannot be shown as specified)

1. Pickup versus delivery, and the delivery fee. The app has no pickup option and no delivery fee: the
   Make Payment tab always asks for an address, and the only delivery feature is the delivery estimate
   (`DeliveryMinutes`, default 30, printed on the receipt and in the "Order Complete" message). The spec's
   `scene4.deliveryFee` is therefore dropped and every seed order has Type `Delivery`. The narration says
   "delivery address" and mentions no fee. Searched `*.cs` for a fee or delivery price: none exists
   (`AppConfig`, `CartService`, `CheckoutWorkflowService`).
2. Phone numbers. The contact-number validator accepts only an optional plus and 7 to 15 digits
   (`OrderValidator.ValidateContactNo`), so `021 000 0001` would be rejected. The demo uses `0210000001`
   and so on (still obviously fictional).
3. Customer name. "Arsh" is the first name; the app also requires a last name (`First Name is required`,
   `Last Name is required`), so the customer is "Arsh Demo". History search for "Arsh" finds only this order.
4. PIN asked again on void. The app reuses a PIN entered within 10 minutes (`OrderHistoryForm`
   `SensitiveActionAuthWindow`, `StaffAuthSession`), and the recorded run reaches scene 5 about 4 to 6 minutes
   after the login. The re-prompt will normally not appear at the void, so the narration only says that
   voiding "needs the staff PIN and a reason". "Remove Order" always re-asks the PIN
   (`TimeSpan.Zero`), so since round 2 the PIN keypad is shown on camera at the Remove step (5.24), and the
   narration says so.
5. Receipt on screen. The receipt can only be shown through the Print button of the receipt options dialog
   (Print Preview). That dialog also shows "Save to File" and "Copy to Clipboard" buttons for the second or
   two before the driver clicks Print or Skip; they are never clicked (file dialog, path and clipboard are not
   allowed in the video). The preview needs a Windows printer entry (Microsoft Print to PDF is enough); if the
   preview cannot open, the app shows its own warning dialog and the driver must stop.
6. Order Complete. "Submit Order" ends with a Yes/No box. "No" closes the whole app, so the driver always
   answers Yes. The box title is "Order Complete".
7. Currency format. The status bar, live total, promo message and History detail text use the machine's
   current culture; the Review and Payment boxes use en-NZ. The owner's PC must have a dollar currency
   symbol (en-NZ or en-US). The driver aborts with a clear message otherwise.
8. Pizza entry rule. After "Order Complete" and after "Add Pizza to Cart" the default pizza (Small, Normal,
   quantity 1, no toppings) is only counted by Confirm Order if a pizza control was changed since. Seed
   order 7 therefore enters its plain Small pizza first (the new-order default counts) with "Add Pizza to
   Cart", then the Large pizza, then Confirm. In every other order each pizza has at least one changed control.
   The quick order in scene 4 relies on the opposite rule on purpose: after "Order Complete" the default
   pizza is pending, so Confirm Order alone adds one Small Normal pizza.
9. Gear glyph. The toolbar button reads "<gear glyph> Settings" (U+2699 then a space). Find it by a text that
   ends with "Settings", not by exact match, so this file stays ASCII.
10. Status bar and live total labels (`ToolStripStatusLabel`) have no Name. The driver finds the left status
    text as the label that starts with "Cart is empty" or contains "in cart", and the live total as
    the label that starts with "Live total (incl. GST):". Other unnamed labels (History stats, Sales Report
    and End of Day KPI boxes, cash-up values) are found next to their caption label text.
11. Narration timing. Narration drives timing (decision D7); see `## Timing` for the model and the numbers.
    Cards 0 and 10 carry one short line each.
12. Exit. The only Exit click is step 8.6 at the end of the recorded scenes (the closing card is rendered
    by the compose step).
13. Not shown because they do not exist or cannot be shown cleanly: a delivery fee, pickup orders,
    named staff logins (the app has one shared PIN), "Export CSV" (file dialogs), Backup/Restore (file
    dialogs and paths), receipt Save/Copy, the About box (shows the data folder path). See `## Coverage`.
14. Clear Order is answered "No" on camera (a YesNo box titled "Clear Order"); "Yes" would empty the cart and
    the money chain. The driver must use the `respondNo` style of answer for that box only.
15. Round 2 data changes. Added seed order 8 (removed on camera), onion rings in the main order (removed on
    camera, money-neutral overall), and the quick card order "Sam Quick" ($4.60). Totals in History, Sales
    Report and End of Day are therefore 8 active orders, $143.92, GST $18.78, average $17.99.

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
| + Onion Rings (3.00) | 41.65 | 6.2475 -> 6.25 | 47.90 |

Scene 3 (Review boxes, no promo). After Confirm the cart has 10 lines (pizza A 3, pizza B 3, Coke, Water,
Onion Rings, Garlic Bread; sides are added in menu order Chicken Wings, Poutine, Onion Rings, Cheesy Garlic Bread):

| Step | Subtotal | GST | Total |
|---|---|---|---|
| after Confirm (10 lines) | 41.65 | 6.25 | 47.90 |
| Coke 2 -> 3 (+1.45) | 43.10 | 6.465 -> 6.47 | 49.57 |
| Coke 3 -> 2 | 41.65 | 6.25 | 47.90 |
| remove Onion Rings (-3.00, 9 lines) | 38.65 | 5.7975 -> 5.80 | 44.45 |
| duplicate Cheesy Garlic Bread (+3.00, 10 lines) | 41.65 | 6.2475 -> 6.25 | 47.90 |
| notes on pizza B (no money change) | 41.65 | 6.25 | 47.90 |
| Edit pizza B Medium -> Large: 10.00 + 1.50 = 11.50 (+3.00) | 44.65 | 6.6975 -> 6.70 | 51.35 |

Edit pizza label: was 8.50, now 11.50, difference +3.00 (`EditPizzaDialog.RefreshPrice`). Final cart: 10 lines
(pizza A 3, pizza B 3, Coke, Water, Garlic Bread, Garlic Bread copy). Notes row: chip "Well done" then free text
"Cut into 8 slices" gives "Well done - Cut into 8 slices" (`NoteFormatter`), rendered "  - Well done - Cut into 8 slices".
Clear Order is cancelled (No), so the cart and totals stay at 44.65 / 6.70 / 51.35.

Scene 4 (promo PIZZA10 on 44.65): discount round(4.465) = 4.47; net 40.18; GST 40.18 x 0.15 = 6.027 -> 6.03;
total due 46.21. The customer first hands over 40.00, which is less than 46.21, so Pay shows "Amount paid is
less than the total due. Please pay your balance."; then 50.00 is accepted, change 3.79. Review boxes keep
showing the undiscounted 44.65 / 6.70 / 51.35 (display only; `Form1.cs:1275-1282`). Stored: Subtotal 44.65,
Discount 4.47, Tax 6.03, Total 46.21.

Quick order (scene 4, "Sam Quick"): one default pizza Small Normal, 4.00; GST 0.60; total 4.60; Credit Card with
reference "DEMO-0004" (not 12+ digits, stored as typed), amount paid 4.60 exactly, change 0.00.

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
| 8 | Small 4.00 + Pepperoni 0.75 | 4.75 | 0 | 4.75 | 0.7125 -> 0.71 | 5.46 |
| main | see above | 44.65 | 4.47 (PIZZA10) | 40.18 | 6.027 -> 6.03 | 46.21 |
| quick | Small 4.00 | 4.00 | 0 | 4.00 | 0.60 | 4.60 |

Payment checks for the seed orders: seed 1 change 9.42; seed 2 paid 20.01 exact; seed 3 paid 14.67 exact;
seed 4 change 0.62; seed 5 change 5.34; seed 6 paid 13.11 exact; seed 7 change 4.64; seed 8 change 4.54.

Order History when scene 5 opens (10 orders, all Active; `OrderRepository.GetSummary` counts Active only):
revenue = 10.58 + 20.01 + 14.67 + 14.38 + 14.66 + 13.11 + 20.36 + 5.46 + 46.21 + 4.60 = 164.04 (running:
30.59, 45.26, 59.64, 74.30, 87.41, 107.77, 113.23, 159.44, 164.04); average 164.04 / 10 = 16.404 -> 16.40.
Label: "All time:  10 orders  |  Revenue: $164.04  |  Avg: $16.40"; list count "10 orders". Search "Arsh": "1 order".

After voiding seed 5 (Voided orders are excluded from the totals but stay in the list): active 9, revenue
164.04 - 14.66 = 149.38, average 16.5978 -> 16.60 (intermediate state, not asserted). After removing seed 8
(Removed orders leave the list unless "Show removed" is ticked, and are excluded from the totals): list
count 9 (10 with "Show removed"); active 8, revenue 149.38 - 5.46 = 143.92, average 143.92 / 8 = 17.99.
Label: "All time:  8 orders  |  Revenue: $143.92  |  Avg: $17.99".

Sales Report and End of Day (period = current month / today, the same eight active orders):

- Revenue 10.58 + 20.01 + 14.67 + 14.38 + 13.11 + 20.36 + 46.21 + 4.60 = 143.92.
- GST (sum of stored tax) 1.38 + 2.61 + 1.91 + 1.88 + 1.71 + 2.66 + 6.03 + 0.60 = 18.78.
- Average 143.92 / 8 = 17.99.
- Payment methods (ordered by revenue): Cash = 10.58 + 14.38 + 20.36 + 46.21 = 91.53 (4 orders); Credit
  Card = 20.01 + 13.11 + 4.60 = 37.72 (3); Debit Card 14.67 (1). Check 91.53 + 37.72 + 14.67 = 143.92.
- Daily Breakdown: one row for today, 8 orders, $143.92, $18.78.
- End of Day voids: seed 5 only, Total 14.66 (`GetStatusSummary`); removed 1 (seed 8).
- Discounts (active orders with a discount, ordered by amount): PIZZA10 x1 = 4.47; PIZZA20 x1 = 3.19; total 7.66.
- Cash-up: opening float 100.00 (Settings `CashFloat`); cash sales 91.53 (cash revenue; the voided order, the
  removed order and the card orders are excluded); expected in drawer = float + cash sales = 191.53
  (`EndOfDayForm.RecalcCash`); counted 191.03; over/short = 191.03 - 191.53 = -0.50, shown as "Short $0.50"
  (`DescribeVariance`).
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
| 1 | Keyboard help (F1) | dialog title starts "Keyboard Shortcuts" (an em dash follows); a list with columns "Shortcut" and "Action" (rows such as "Alt+R" / "Open Sales Report (period)"); button "Close" |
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
| 3 | Clear Order confirm | message box titled "Clear Order", text "This will remove all items from the order. Are you sure?", buttons "Yes" and "No" (click No) |
| 4 | Customer fields | `txtFirstName`, `txtLastName`, `txtAddress`, `txtCity`, `cboRegion` (drop-down list of NZ regions), `txtPostalCode` (4 digits), `txtContactNo` (7-15 digits), `txtEmail` (optional) |
| 4 | Promo | `txtPromoCode`, `btnApplyPromo` "Apply", `lblPromoStatus` |
| 4 | Payment | `cboPaymentMethod` (drop-down list: "Cash", "Credit Card", "Debit Card"), `txtCardOrPromo` (reference; enabled for non-cash only), `txtAmountDue` [Amount Due], `txtAmountPaid` [Amount Paid], `btnPay` "Pay", `txtChange` [Change], `btnSubmitOrder` "Submit Order", `btnGoBack` "Go Back" |
| 4 | Short payment | message box titled "Payment Error", text "Amount paid is less than the total due. Please pay your balance.", button OK |
| 4 | Receipt options dialog (after Submit) | title "Order Confirmed" followed by an em dash and "Receipt Options" (match by the start "Order Confirmed"); buttons "Save to File", "Copy to Clipboard", "Print", "Skip". Only "Print" and "Skip" are ever clicked |
| 4, 5, 6 | Print preview | window titled "Print Preview" followed by an em dash and "Order Receipt" or "End of Day Report" (match by the start "Print Preview"); close with the window close button |
| 4 | Message box at the end | title "Order Complete", text "Thanks for ordering at Pizza Express!... delivered in approx. 30 minutes...", buttons "Yes" and "No" (click Yes) |
| 5 | Order History window | title "Pizza Express - Order History"; search text box (the edit control beside the label "Search:"); check box "Show removed"; count label "N order(s)"; stats label starts "All time:"; list view with columns "Date / Time", "Customer", "Region", "Payment", "Total (NZD)", "Status"; buttons "View Details", "Void Order", "Reprint Receipt", "Remove Order", "Export CSV", "Close" (never click "Export CSV") |
| 5 | Reprint dialog | title "Reprint Receipt - Order <id>"; same four buttons as the receipt options dialog |
| 5 | Void flow | optional Staff Login dialog (see scene 1), then dialog titled "Void Order": list "Customer cancelled", "Wrong order", "Payment problem", "Test order", "Other" [Reason]; text box [Reason note]; buttons "Void Order" (enabled after a reason is picked) and "Cancel" |
| 5 | Remove flow | Staff Login dialog (always shown), then dialog titled "Remove Order" with the same list and a button "Remove Order" (enabled after a reason is picked) and "Cancel" |
| 5 | Message box "Order Details" | text lines like "Discount (PIZZA10)  -$4.47", "Net  $40.18", "GST (15%)  $6.03", "TOTAL (NZD)  $46.21", "Status      : Voided", "Reason      : Customer cancelled"; button OK |
| 6 | Sales Report window (Alt+R or toolbar "Sales Report") | title starts "Pizza Express" and ends "Sales Report" (em dash between); opens on the current month; KPI value labels sit under the captions "ORDERS", "REVENUE", "GST", "AVG ORDER"; lists under group titles "Daily Breakdown" (columns Date, Orders, Revenue, GST), "Top Items", "Payment Methods" (columns Method, Orders, Revenue); buttons "Today", "This Week", "This Month", "Run Report", "Export CSV" (never), "Close" |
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
`Forms/EditPizzaDialog.cs`, `Forms/ReceiptOptionsDialog.cs`, `Forms/ReceiptPrinter.cs`,
`Forms/KeyboardHelpDialog.cs`, `Program.cs`, `README.md` (feature list, lines 14-70), `USER_STORIES.md`
(summary table US-01 to US-38) and `CHANGELOG.md` (v2.70.0 to v2.82.0).
