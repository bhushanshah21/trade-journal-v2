# Plan: UI fixes before the dashboard

Status: approved ("Fix all of them", 2027-01-01). Build on `feature/ui-fixes`.
Depends on: everything merged to `main` at 42c3ebb. Source: the screenshot review of 2027-01-01 (90 screens, 10 issues).

## Goal
Fix the 10 UI issues the screenshot review found, so the dashboard build starts from pages that fit a phone, tables that fit their cards, one set of number formats, and labels that mean what a trader reads them as. No new features, no new entities and no migration.

## Assumptions and out of scope
- **Phone width means 360 to 430 px.** Every signed-in page must fit 390 px with no sideways page scroll. A wide table may scroll inside its own card, never the page.
- **Days to expiration (issue 3) now means days left.** DTE = expiration date − today's New York date while the trade is planned or open, and expiration − the New York date it closed for a closed trade ("DTE at close"). It goes negative past expiration. The old figure (expiration − first entry date) stays on the Contract tab as "DTE at entry". This replaces options acceptance criterion 15's meaning: that example (first buy 2026-12-14, expiry 2027-01-15) is now "DTE at entry 32". The rule lives in one function, `TradeCalculator.DaysToExpiration`, so it is easy to change back. It also makes the dashboard's "expiring within 7 days" mean what it says.
- **Automatic style on open trades (issue 8) reflects holding so far.** While the user hasn't set the style and the trade is open, it shows Swing once today's New York date is later than the New York date it opened. This is computed on read (`TradeStyleRule.Effective`), not stored, so reading a trade never writes an audit row. The stored style still changes to Swing when the trade closes on a later date, exactly as today. The Style filter matches what the list shows. Planned and closed trades, and styles set by hand, are unchanged.
- **Number formats (issue 4), one rule each, all in `TradeFormat`:**
  - Prices a user typed (fill prices, stops, targets, planned entry) show as typed, 2 to 4 places.
  - Computed prices (average entry and exit) show 2 places, or 4 when below 1.00 (cheap option premiums).
  - R always shows 2 places: `0.00R`.
  - Money shows the currency code everywhere except where the same page or row already names it: `USD 208.00` in the trades list, journal cards and stats tiles and breakdowns; `208.00` on the trade page (its header names the currency), in the stats "By currency" table and the portfolios table (both have a Currency column). JPY keeps 0 places.
  - Times drop seconds: `2026-12-02 14:27`. The trades list shows dates only, with the time in a tooltip. The admin audit trail keeps seconds, because the order of events within a minute matters there.
  - Dates are `yyyy-MM-dd` everywhere, including option contract labels: `AAPL 2027-01-08 210 C`. Journal day headings keep their long form ("Friday 1 January 2027"), because they are headings, not data.
- **Trade page save buttons (issue 9).** The three sections keep their own Save buttons (each is its own command and audit row), but each button is disabled until its section changes, the section shows "Unsaved changes" while it differs from what's saved, and leaving the page with unsaved changes asks first.
- **Closed trades (issue 9).** The open quantity tile shows only while a trade is open or planned; a closed trade's stop tile reads "Final stop" and its stop history chip reads "Final".
- **Home page (issue 10).** The dashboard replaces it next, so it only gets quick links (New trade, Trades, Journal, Stats) under the summary. No other work on it.
- Out of scope: new figures, live prices, the dashboard itself, the P&L calendar.

## Domain changes
- `TradeCalculator.DaysToExpiration(expiration, closedAtUtc, nowUtc)`: days left as above. New `TradeMetrics.DaysToExpirationAtEntry`.
- `TradeStyleRule.Effective(style, setByUser, openedAtUtc, closedAtUtc, nowUtc)`: the style to show.
- `OptionExpiration.Format` uses `yyyy-MM-dd`, so contract labels change. Labels are computed, not stored, so nothing in the database changes.
- No new invariants. No entity changes.

## Application changes
- `TradeMapper` fills `DaysToExpiration` (days left), `DaysToExpirationAtEntry` and the effective `Style` in summary and detail DTOs.
- Stats: `LargestWin` and `LargestLoss` become separate figures for R and %, each naming its trade (`LargestWinRTrade`, `LargestWinPercentTrade` and so on), so a row never mixes two trades.
- No new commands, queries or authorization. Existing ownership checks are untouched.

## Infrastructure changes
- `TradeRepository` Style filter uses the effective style: Swing matches stored Swing, or an open trade the user never styled that opened before the start of today in New York; Day is the rest.
- No migration, no index changes. **Audit:** nothing new is written and no read path writes; existing audit coverage is unchanged.

## UI changes
1. **Phone width:** header rows (`MudStack Row`) wrap on small screens; trade page title and chips wrap under the symbol with actions on their own row; tables (fills, stops, portfolios, stats) sit in a horizontally scrolling wrapper; the trades grid scrolls inside its card; tiles use `xs=6`.
2. **Trades table:** one line per row: Symbol (with a Past expiration icon and tooltip beside it), Side (`Long · Swing`, direction and style merged), Status, Opened and Closed as dates (time in a tooltip), Avg entry, Avg exit, P&L, P&L %, R, Held, DTE (when shown), then Tags last with one chip plus "+N" (the rest in a tooltip). Numbers are right-aligned, cells don't wrap and padding is tighter; the empty Restore column only shows with Show deleted. The grid scrolls inside its card when it still doesn't fit (with Show DTE on, or on a phone, where the symbol column stays in view).
3. **DTE:** header chip and list column show days left (chip hidden on closed trades, tile labelled "DTE at close"); Contract tab shows "DTE at entry".
4. **Formats:** as above, via `TradeFormat`, `JournalFormat` and `BrowserTime`.
5. **Stats:** "By currency" gets its own full-width card under the tiles (and scrolls inside it when narrow); the 7 tiles sit in one auto-fitting row (two per row on a phone); Figures sits beside R distribution and the two equity curves sit side by side; breakdown tabs use short titles ("Setup", "Tag", …) and narrower tabs so all ten fit at desktop width; R distribution shows counts once (chips removed, counts in the bar labels); largest win and loss are four rows, each naming its trade.
6. **Journal:** cards are full width within each day with a horizontal layout on `md` and up (title and labels left, figures middle, notes and thumbnail right), so the page is about half as long.
7. **Filter bar:** toggle groups are the same height as the dense fields (40 px); the audit page's date box matches; on phones the filters fold behind a "Filters" button showing how many are set.
8. **Style:** the effective style everywhere: the trade page chip reads `Swing (auto)`; the trades list's Side cell reads `Long · Swing` without "(auto)", so the row keeps fitting its card.
9. **Trade page:** closed-trade tiles as above; save buttons as above.
10. **Smaller things:** the target total error shows once; Delete in confirm boxes is red (`Color.Error`); snackbars show bottom right, below the app bar; the new trade form picks the portfolio used most recently, or the only one; home gets quick links.
- **Role access:** unchanged.
- **Hidden $:** unchanged server-side. Every money figure that is null still shows "Hidden"; the currency code is never shown next to "Hidden". Moving columns doesn't change which DTO fields are null.

## Acceptance criteria
1. Given a signed-in user with data, when they open `/`, `/trades`, a stock trade, an option trade, `/portfolios`, `/journal`, `/stats`, `/settings` and `/trades/new` at 390 px wide, then the page's scroll width is no more than the viewport width.
2. Given the trades list at 1440 px wide with the nav open, then the grid fits its card with no sideways scroll, and the R and Held columns are visible.
3. Given an open AAPL call expiring 2027-01-08, first bought 2026-12-20, when viewed on 2027-01-01 (New York), then the list and chip show 7 DTE and the Contract tab shows DTE at entry 19. Closed on 2026-12-24, it shows DTE at close 15 and no chip.
4. Given an option past expiration and still open, then DTE is negative and the Past expiration chip shows.
5. Given average entry 447.066666…, then it shows 447.07; given average premium 0.0525, it shows 0.0525; a typed price 190.2 shows 190.20; a typed price 1.2345 shows 1.2345.
6. Given any R, then it shows with two places (`0.00R`, `2.02R`) on the list, trade page, journal and stats.
7. Given amounts shown, then list, journal and stats money show `USD 208.00` and the trade page shows `208.00`; given amounts hidden, they show `Hidden` with no currency code and no number in the markup.
8. Given any time shown, then it has no seconds; given an option, its label reads `SYMBOL yyyy-MM-dd STRIKE C|P`.
9. Given `/stats`, then the By currency table fits or scrolls within its card, the 7 tiles leave no tile alone on a row at 1440 px, every breakdown tab is reachable, R bucket counts show once, and largest win/loss rows each name one trade.
10. Given `/journal` with 11 trades at 1440 px, then the page is no more than 60% of its old height (4162 px).
11. Given the filter bar, then the toggle groups are the same height as the fields beside them; at 390 px the filters are folded behind a "Filters" button that shows the number set.
12. Given an open trade the user never styled, opened on 2026-12-28 New York time, when viewed on 2027-01-01, then it shows `Swing (auto)` and matches the Swing filter but not Day; the same trade opened today shows `Day (auto)`. Given a style set by hand, it is shown as set. Reading the trade writes no audit row.
13. Given a closed trade, then there is no open quantity tile, the stop tile reads "Final stop" and the stop chip reads "Final".
14. Given the trade page, then each section's Save is disabled until that section changes, shows "Unsaved changes" while changed, and leaving with unsaved changes asks for confirmation.
15. Given targets that add up to more than 100%, then the error shows once.
16. Given any delete confirmation, then the Delete button is red.
17. Given a snackbar, then it doesn't cover Sign out.
18. Given two portfolios and a trade saved in the second, when the user opens New trade, then the second portfolio is picked.
19. Given the signed-in home page, then it shows links to New trade, Trades, Journal and Stats.
20. The build is clean with `-warnaserror` and every existing test passes, updated only where this plan changes a format or the DTE meaning.

## Test plan
- Domain.Tests: `DaysToExpiration` open, planned, closed, past expiry, New York midnight (3, 4); `DaysToExpirationAtEntry` (3); `TradeStyleRule.Effective` table (12); contract label format (8).
- Application.Tests: mapper fills DTE, DTE at entry and effective style (3, 12); stats largest win/loss name one trade each (9); hidden-$ DTOs unchanged (7).
- Infrastructure.Tests: Style filter with an overnight open trade, hand-set style and closed trade (12); reading a trade writes no audit row (12).
- Web.Tests (bUnit): `TradeFormat` price, R, money and time tables (5, 6, 7, 8); trade page closed tiles, save buttons and unsaved marker (13, 14); targets error once (15); confirm dialog colour (16); new trade default portfolio (18); home links (19); hidden-$ markup has no numbers or currency code (7).
- Layout checks (QA, headless Chromium): scroll width at 390 px on every page in 1, grid fit at 1440 px (2), stats layout (9), journal height (10), filter heights (11), snackbar position (17). Before and after screenshots in `/mnt/project-files/ui-screenshots-after/`.
- E2E (Playwright): existing flows updated for the new label and time formats.

## Tasks
1. Formats: `TradeFormat` price, average, R, money-with-code, `BrowserTime` without seconds, contract label date; tests.
2. DTE days left and DTE at entry in Domain, mapper and trade page; tests.
3. Effective style in Domain, mapper and Style filter; tests.
4. Layout shell: wrapping headers, scroll wrapper for tables, snackbar position, red Delete in confirms.
5. Trades table columns and fit.
6. Trade page: header wrap, closed-trade tiles, save buttons with unsaved marker and leave warning, targets error once.
7. Filter bar heights and phone fold; audit date box.
8. Stats layout and largest win/loss rows.
9. Journal card layout.
10. Portfolios page phone fit; new trade default portfolio; home links.
11. Update E2E expectations for new formats.

## Risks
- The DTE change alters the meaning of a number users may have read before; the Contract tab keeps the old figure, and the report calls it out.
- The effective style filter adds a time-dependent condition to the trades query; it uses the indexed opened date and the start of today in New York, computed once per query.
- Changing the contract label format changes text E2E tests look for; task 11 updates them.
