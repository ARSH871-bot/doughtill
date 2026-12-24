# Shop-ready till (v2.83 - v2.85) - design

Date: 2026-12-25. Owner: Arsh. Status: approved by the owner 2026-12-25 ("continue according to you").
Why now: the owner will put the product on a public portfolio only when it is 100% ready (2026-12-25). The till's own
remaining gaps are listed in `PROJECT_HANDOFF.md` "Next Best Work" and in `docs/LIFETIME_PRODUCT_STRATEGY.md`
(sections 2.4 early-MVP gates, 5.17 accessibility, distribution): this design closes all of them.

## 1. Intent

A trained operator can run a whole shop day without developer help, on any screen, with mouse, touch or keyboard alone,
and never lose an unfinished order to a crash or a closed window. A non-developer can install it and set up their shop
on first run. The strategy's early-MVP gates become true and are proven by a documented, simulated full shop day.

## 2. Goals (each a gate in the strategy doc)

1. **An unfinished order survives a crash or close** (strategy 2.4: "a draft/in-flight order is not lost").
2. **First-run setup a non-developer understands** (strategy 2.4, distribution section).
3. **Every critical flow has a keyboard path and a clear focus order; no essential action is mouse-only** (5.17).
4. **The small-screen follow-ups from v2.82** (drink quantity boxes, 44 px touch targets, an always-visible order summary,
   per-monitor DPI, a WCAG AA contrast pass).
5. **The demo/training data-folder setting is released** (`PIZZAEXPRESS_DATA_DIR`, already built with tests on the demo
   branch: commit 99a3cec) so demos and training never touch real shop data.
6. **A simulated full shop day is run and documented** as the early-MVP gate (strategy 14.3).

Non-goals: card-terminal integration, printers beyond the existing print path, multi-till, cloud features (separate
track), an installer (portable zip stays; installer later per the strategy), parked/multiple open orders.

Anti-goals: any change to money rules or totals; a recovered order whose totals come from anywhere but the cart's own
calculation; a setup screen that blocks a shop from trading; accessibility that is claimed but not tested.

## 3. Constraints (repo rules)

C# 7.3 / .NET Framework 4.8 / WinForms / SQLite + Dapper; tests first (MSTest + NSubstitute, STA smoke tests); the coverage
gate stays at 75% (currently 96.6%); one idempotent migration per schema change; CHANGELOG, USER_STORIES, PROJECT_HANDOFF,
CLAUDE.md and README kept in sync; `Validate-Release.ps1` all PASS before each release; commit, push, PR, merge and tag stay
owner-gated; ASCII in scripts and YAML; no Co-Authored-By trailers.

## 4. Approaches (Claude's call; owner may override)

- **A. Three small releases (chosen):** v2.83 safety (draft recovery + data-folder setting), v2.84 first-run setup,
  v2.85 access (keyboard paths, focus order, small-screen items, contrast, per-monitor DPI), then the simulated shop day.
  Matches the repo's "small versioned releases" habit and keeps each review small.
- B. One big release: fewer releases, but a large risky diff and one long review. Rejected.
- C. Accessibility first: it touches the most screens, so drafts and setup would be built on moving layouts. Rejected.

## 5. Design by release

### v2.83 - nothing lost
- **Draft recovery:** after every cart change the cart is saved as the single draft (migration `0008_AddDraftOrder`:
  one row - the serialized cart lines with group IDs, pizza choices, notes, quantities - plus the time saved and the app
  version). On start, if a draft exists: "Resume the unfinished order from 14:32 (3 items)?" Resume / Discard (Discard
  asks to confirm). A resumed cart is rebuilt through `CartStateService`, so totals are always recalculated, never read
  from the draft; payment and customer details are not saved (re-entered). The draft is cleared on a successful submit,
  Clear Order, or Discard. A draft that cannot be read is kept aside (renamed) and reported, never crashes start-up.
- **Data-folder setting released** (from the demo branch, with its tests and an About-box line), documented as
  "training / demo mode".

### v2.84 - easy first run
- **First-run setup** appears when the shop has never been set up (no shop name and the default PIN state): four short
  steps - shop details for receipts (name, address, phone, optional GST number), staff PIN (recommended, can skip), prices
  (shown with defaults, change now or later), opening cash float. "Skip for now" always works; it can be rerun from
  Settings. Existing shops never see it. FIRST-RUN.md and README are rewritten for non-developers, with screenshots.

### v2.85 - any screen, any input
- **Keyboard paths for every cart action** (not only the right-click menu): visible buttons or keys for increase,
  decrease, duplicate, remove, notes and edit pizza on the selected line; the Menu key / Shift+F10 opens the same menu; the
  F1 shortcut list updated.
- **Focus order and names:** every interactive control has an accessible name and a tab stop in reading order, checked by
  an automated test over every form; focus is always visible.
- **Small-screen items:** drink quantities as number boxes like the pizza quantity; buttons at least 44 px tall (scaled);
  an always-visible order summary (lines and total) on Place Your Order; PerMonitorV2 DPI awareness with each window
  re-checked when moved between monitors; contrast at least 4.5:1 for text (measured by a test from the colours used).
- **High contrast:** the app stays usable under Windows high-contrast themes (system colours respected where custom colours
  would hide text).

### After v2.85 - the shop-day gate
- **Simulated full shop day:** the demo robot runs a full day on demo data (opening with float, 30+ orders across all
  sizes, drinks, sides, promos, cash and card, edits, a void, a removal, a crash-and-resume, the sales report and the
  cash-up), asserting every total; the owner does a short manual check of the same flows on their own screen; the results
  are written to `docs/shop-day-<date>.md` and linked from the strategy doc.

## 6. Proof for each release
Unit tests for the new rules (draft serialisation round-trip, corrupt draft handling, first-run detection, contrast
calculation), STA smoke tests for the new screens and keyboard paths, the existing layout-fit tests extended to the new
summary panel and 44 px targets, migration fresh + upgrade tests, and `Validate-Release.ps1` all PASS with screenshots.

## 7. Decided by Claude, left to the builder
Claude's calls: three releases in that order; one draft (not parked orders); payment details never saved in a draft;
first-run shown only to never-set-up shops; summary panel on Place Your Order. Left to the builder: exact layouts, key
choices that do not clash with existing shortcuts, and the serialisation format (JSON inside the draft row).
Owner checks: the manual flow check on their own screen in the shop-day gate.
