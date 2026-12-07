# v2.82.0 Screen Fit - Design

## Problem

On the owner's 1920x1200 @125% screen the action buttons on Place Your Order are unreachable.

- F1 The app is DPI-unaware, so Windows bitmap-stretches it.
- F2 Form1 is fixed-pixel (no Dock/Anchor/layout panels); it needs about 1034 px of client height.
- F3 `ApplyUiPolish` maximizes then anchors `tabControl1`; tab pages do not scroll, so bottoms are cut off.
- F4 The code-built owner buttons overlap Order Again / Clear Order; About is clipped.
- F5 MinimumSize 784x732 is taller than common usable heights.
- F6-F9 Fixed points for the promo box and secondary dialogs; the logo costs 130 px on every tab.
- F10 Status bar can say "Cart is empty" beside a non-zero live total; low-contrast total.

## Target client sizes (logical, maximized)

1536x881, 1536x785, 1280x641, 1366x689, 1024x689.

## Pass criteria (every size, all three tabs)

- Every action and owner-toolbar button fully visible with no scrolling, above the status strip.
- No two interactive controls overlap.
- No control clipped by its parent unless that parent scrolls to it.
- No horizontal scrollbar at >= 1024 wide.
- Place Your Order content needs no scrolling at >= 1280x641. At 1024x689 content may scroll
  vertically; the action bar stays pinned.
- MinimumSize <= 1000x640.
- Same under simulated 125% and 150% scaling; text crisp (DPI aware).

## Decisions

- D1 `Form1.Layout.cs` (partial) with `BuildResponsiveLayout()`, called once at the end of construction,
  re-parents designer controls into layout panels. No hand edits to control creation in the Designer file.
  Names, Texts, handlers unchanged. Remove ApplyUiPolish steps 1-2 and 7; keep colours and button styling.
- D2 StatusStrip bottom; header top (<= 64 px) with logo (Zoom) left and owner toolbar right (History,
  Sales Report, End of Day, Settings, About); tabControl1 Dock Fill. Remove label21.
- D3 Each tab = TableLayoutPanel: scrollable content row + pinned AutoSize action bar. Back/destructive
  left, forward right. Tab1: Exit | Add Pizza to Cart, Confirm Order. Tab2: Order Again, Clear Order |
  Check Out. Tab3: Go Back | Pay, Submit Order.
- D4 Tab1: wrapping cards [Size + Crust + Toppings], [Drinks], [Other Items].
- D5 Tab2: lvOrder fills. Tab3: Customer and Payment cards side by side, wrapped when narrow; promo
  controls in a flow panel inside the payment card.
- D6 System DPI aware via the Microsoft-documented .NET Framework 4.8 mechanism. PerMonitorV2 is backlog.
- D7 Secondary windows: no redesign; open within 1280x641, no clipping.
- D8 Out of scope: money/cart/checkout/promo logic, persistence, receipts, button texts, control Names.
