# Plan: pnl-calendar

Status: draft for review. No application code is written until this plan is approved.
Depends on: `foundation`, `portfolios`, `stock-trades`, `options` and `journal` (all merged to `main`). It doesn't depend on the dashboard plan, and either can be built first. Build this on `feature/pnl-calendar`.

## Goal
Show users their results day by day on a calendar. A month view lays out each day's closed trades as a coloured cell with the trade count, total R and net P&L, adds a total for each week, and sums up the month (green and red days, best and worst day, net P&L, win rate, total R). A year view shows the twelve months as small heatmaps with their totals. Clicking a day lists its trades. The calendar uses the same filters as the trades grid, journal and stats, computes everything from the trades already logged, shows users only their own trades, and with "hide dollar amounts" on, keeps every $ figure on the server while counts, R, % and the colours still show.

## Assumptions and out of scope
Decisions already made: the P&L calendar was described in chat as "a month view of daily results". The journal plan left a P&L calendar heatmap out of scope, so this picks it up. Everything from the earlier plans still holds (ownership, audit, hide-$, soft delete, average cost P&L, R from the initial stop, realised figures only, money never added across currencies).

Defaults chosen for this plan (change any of them in review):
- **A trade's day is the day it closed**, in the browser's time zone, as on `/stats` with the close date basis. Only closed trades count; open and planned trades are left out and the page says how many open trades the filter left out. Partial exits on a trade that is still open don't show until it closes. This keeps every calendar figure equal to `/stats` for the same dates. Spreading P&L over the days of each exit fill is out of scope (see Risks).
- **A new page, `/calendar`,** with a "Calendar" nav item (calendar icon) after Stats. It opens on the current month.
- **Weeks start on Monday** and the month grid always shows whole weeks, with days of the next and previous months greyed out and empty. Weekends are shown like any other day.
- **Day cell:** the day number, the number of closed trades, the total R (signed, for example "+1.5 R", or "No R" when none of the day's trades had a stop) and the net P&L, one line per currency. While amounts are hidden the $ line is left out, and when the filter is one portfolio the cell shows the day's return % (day net P&L ÷ starting balance) in its place.
- **Day colour** comes from the sign of the day's net P&L: green when it's above 0 in every currency that day, red when below 0 in every currency, grey when it's exactly 0, and an amber outline ("Mixed") when currencies disagree. Only the sign is used, so the colour works with amounts hidden, the same way win and loss show today.
- **Colour strength** has four levels from the day's |total R| compared with the largest |total R| of any day on the page: level = ⌈|R| ÷ largest × 4⌉, at least 1 for any day with trades (so a day with 0 R or no R is level 1). Days without trades have no colour. R is used because it has no dollar amount in it and can be compared across currencies.
- **Colour is never the only sign**: every cell shows its R with a + or − sign and has a label for screen readers ("Tuesday 1 December: 2 trades, +1.5 R, net 150 USD").
- **Week totals** in an eighth column: trades, win rate, total R and net P&L per currency (left out while hidden). A week that runs into the next or previous month only counts the days of this month, so the week totals add up to the month.
- **Month summary** above the grid: net P&L per currency, closed trades, win rate, total R, profit factor, green, red, breakeven and mixed days, trading days (days with at least one closed trade), average R per trading day, and the best and worst day by total R (ties go to the earlier day; days with no R are skipped). The figures come from `JournalStatsCalculator` over the month's trades, so they match `/stats` for the same month.
- **Year view** (a Month or Year switch): twelve small month grids of coloured squares (same colours, strength measured against the largest day of the year), each with its trades, total R and net P&L per currency underneath, and the year's totals at the top. Clicking a month opens its month view.
- **Moving around:** previous and next buttons, a Today button, and a month picker (`MudDatePicker` opened on months, or on years in the year view). The month or year is in the URL (`?month=2026-12` or `?year=2026`), so a calendar can be bookmarked and Back works. Months from January 2000 up to the end of next year can be shown.
- **The shared filters apply** (portfolio, instrument, status, symbol, direction, style, setup, tags, mistakes, outcome, has stop, rating), carried in the URL with the same keys as `/trades`, `/journal` and `/stats`. The filter's own date range and date basis are ignored here, because the calendar's month sets the dates; the filter bar hides its date range on this page. The view links on the filter bar (Trades, Journal, Stats) gain a Calendar link, and the calendar's links to those pages carry the month as a close-date range.
- **Clicking a day** opens a `MudDialog` listing that day's closed trades, newest close first, as compact journal cards (contract or symbol, direction, setup, tags, R, P&L %, P&L $), each linking to the trade, with "Open in journal" and "Stats for this day" links carrying the filter and the day as a close-date range. It reuses `ListMyJournalQuery`, 20 cards at a time.
- **On a narrow screen** the month grid becomes a list of the month's trading days, each with the same figures and colour, and the week totals become a row after each week.
- **Computed on read.** The calendar loads only the closed trades in the month or year (and the filter), calculates each with `TradeCalculator`, and works out the days in memory. Nothing is stored and there is no migration. The bar: a year with 5,000 closed trades in under 2 seconds.
- **The calendar is read-only.** Changes happen on the pages it links to.

Out of scope: spreading P&L over the days of individual exit fills; notes or ratings for a day (a daily journal entry would need a new entity and its own audit); a calendar on the dashboard (it can reuse this page's components once both are built); weeks starting on Sunday or a setting for it; hiding weekends; comparing months side by side; exporting the calendar; unrealised P&L of open trades; currency conversion and a combined total across currencies; holidays and market sessions.

## Domain changes
- `DayResult { Win, Loss, Breakeven, Mixed }` (Domain/Calendar).
- `PnlCalendarCalculator` (pure, no I/O): from the closed trades as `JournalStatsTrade` (the type `/stats` uses), a `DateOnly` first and last day, the time zone and an optional starting balance (set when the filter is one portfolio), returns `PnlCalendar`:
  - `Days`: for each local calendar day in the range that has closed trades, `CalendarDay(Date, Trades, Wins, Losses, Breakevens, TradesWithR, TotalR?, NetPnl per currency, ReturnPercent?, Result, Level)`. `TotalR` is null when none of the day's trades has an R. `ReturnPercent` is null without a starting balance.
  - `Weeks`: for each Monday-to-Sunday week that touches the range, the same aggregates over the days inside the range, plus `WinRate`.
  - `Months`: for a year range, the same aggregates per month.
  - `Summary`: the `JournalStats` of all the range's trades from `JournalStatsCalculator`, plus `GreenDays`, `RedDays`, `BreakevenDays`, `MixedDays`, `TradingDays`, `AverageRPerTradingDay?`, `BestDay?` and `WorstDay?` (by total R, ties to the earlier day).
  - `Level` is worked out against the largest |total R| of any day in the range, as described under Assumptions.
  Uses `decimal` and never divides by zero.
- `CalendarMonth` value object (`Year`, `Month`, validated 2000-01 to the end of next year) with `FirstDay`, `LastDay`, `GridStart` (the Monday on or before the first day), `GridEnd` (the Sunday on or after the last day), `Previous` and `Next`.
- No entity changes. No new audited state.

## Application changes
- Query (any signed-in user, own data only): `GetMyPnlCalendarQuery(JournalFilter Filter, int Year, int? Month, string? TimeZoneId)` → `PnlCalendarDto`. With `Month` null it is the year view.
  - The handler replaces the filter's date basis with Closed and its range with the first tick of the first day and the last tick of the last day in the time zone (UTC), then loads with `ITradeRepository.ListForJournalAsync` and applies `JournalFilterApplier` (outcome, has stop), as `GetMyJournalStatsQuery` does.
  - The open trades left out are counted with the same filter, without the date range.
  - The starting balance is passed to the calculator only when the filter is one portfolio of the user's.
  - An unknown time zone falls back to UTC (`TimeZones.FindOrUtc`).
- Validator: the filter (`JournalFilterValidator`), `Year` and `Month` in range (2000 to next year, 1 to 12), `TimeZoneId` at most 100 characters.
- DTOs (Application/Calendar), built only by a new `PnlCalendarMapper`, which nulls every money field while the owner hides amounts:
  - `PnlCalendarDto(AmountsHidden, Year, Month?, FirstDay, LastDay, Summary, Days, Weeks, Months, OpenTradesLeftOut)`.
  - `CalendarSummaryDto(Trades, Wins, Losses, Breakevens, WinRate, NetPnl per currency, ProfitFactor, TotalR, GreenDays, RedDays, BreakevenDays, MixedDays, TradingDays, AverageRPerTradingDay, BestDay, WorstDay)`.
  - `CalendarDayDto(Date, Trades, Wins, Losses, Breakevens, TotalR, NetPnl per currency, ReturnPercent, Result, Level)`; `CalendarWeekDto(WeekStart, Trades, WinRate, TotalR, NetPnl per currency)`; `CalendarMonthDto(Month, Trades, WinRate, TotalR, NetPnl per currency, Days)`.
  - Every `NetPnl` is a list of `CurrencyAmount` and is empty while hidden. `Result`, `Level`, counts, R, win rate, profit factor and return % always show.
- The day dialog uses the existing `ListMyJournalQuery` with the filter and the day as a close-date range. No new query.
- Authorization: the existing `AuthorizationBehavior` (signed in, not locked); ownership by passing `ICurrentUser.UserId` to every repository call. A portfolio or label id of another user in the filter matches nothing, as on `/stats`. No `RequiresRole`; an Admin sees only their own calendar.
- No commands.

## Infrastructure changes
- None to the schema: no new tables, no migration. The range load uses the existing `trades (owner_user_id, closed_at_utc)` index from the journal milestone.
- **Audit coverage:** not affected. The calendar only reads, and reads aren't audited, like `/stats`. Nothing on the page writes.

## UI changes
- Nav: "Calendar" (calendar icon) after "Stats".
- `JournalFilterBar` gains a `ShowDateRange` parameter (default true), set to false on `/calendar`, and a Calendar view link next to Trades, Journal and Stats. On the calendar the other view links carry the shown month as a close-date range.
- `/calendar`:
  - The filter bar; under it a header with the month or year name, previous and next buttons, Today, the month picker and a Month or Year switch (`MudToggleGroup`).
  - The month summary as tiles (`MudPaper`), and a line saying how many open trades were left out.
  - The month grid: a CSS grid of 7 day columns and a Week column, using MudBlazor theme colours (`Success`, `Error`, `Warning` outline, `Default`) at four strengths. Each day with trades is a button that opens the day dialog; days outside the month are greyed out.
  - The year view: twelve small grids, each a link to its month.
  - "Stats for this month" (or year) linking to `/stats` with the range.
  - Empty state: "No closed trades in December 2026" (with Clear filters when filtered); the grid still shows.
  - On small screens, the list layout described under Assumptions.
- The day dialog as described under Assumptions.
- Errors show as snackbars as today.
- Role access: every signed-in user, Admin included, sees only their own calendar; anonymous users opening `/calendar` go to login.
- **Hidden $ behaviour (server-side):**
  - Day, week, month and year net P&L are empty lists in the DTO, so the cells, week column, summary tiles and year view show no $ and the page never receives the numbers; the summary's net P&L tile says "Hidden".
  - Colours, strength levels, counts, R, win rate, profit factor, green and red day counts, best and worst day, and return % (one portfolio) still show.
  - The day dialog's cards follow the journal's rules (P&L $ null, screenshots not loaded).

## Acceptance criteria
1. Given a signed-in user, when they open `/calendar`, then the current month in their time zone shows as a grid of whole Monday-to-Sunday weeks, and the nav has "Calendar"; anonymous visitors go to login.
2. Given closed trades in one USD portfolio in December 2026: on Tuesday 1 December +200 (2.0 R) and −50 (−0.5 R), on 2 December −150 (−1.5 R), on 3 December 0 (0 R), and on 8 December +100 (1.0 R), when the user opens December 2026, then 1 December shows 2 trades, +1.5 R, net 150 and green; 2 December 1 trade, −1.5 R, net −150 and red; 3 December 1 trade, 0 R, net 0 and grey; 8 December 1 trade, +1.0 R, net 100 and green.
3. Given those trades, then the strength levels are 4 for 1 and 2 December, 1 for 3 December and 3 for 8 December.
4. Given those trades, then the week of 30 November shows 4 trades, win rate 25.00%, 0 R and net 0, and the week of 7 December shows 1 trade, win rate 100.00%, 1.0 R and net 100.
5. Given those trades, then the month summary shows 5 trades, win rate 40.00%, net P&L 100, total R 1.0, profit factor 1.50, 2 green days, 1 red day, 1 breakeven day, 4 trading days, an average of 0.25 R per trading day, best day 1 December and worst day 2 December, the same headline figures as `/stats` for 1 to 31 December by close date.
6. Given the time zone America/New_York, when a trade closes at 2026-12-02 03:00 UTC, then it counts on 1 December; and across the March and November daylight saving changes every trade lands on its local close day.
7. Given a trade that closed on 1 December but was opened in November, then it shows on 1 December and nowhere in November.
8. Given an open trade with a partial exit and a planned trade, then neither appears on any day, and the page says "1 open trade isn't shown until it closes."
9. Given closed trades without a stop on a day, then they count in its trades and net P&L, the day shows "No R" when none of its trades has an R, and it gets strength level 1.
10. Given on one day a USD trade of +100 and a EUR trade of −50, then the day shows both amounts, has the amber "Mixed" outline, and counts as a mixed day, not green or red.
11. Given the week of 30 November 2026, then November's view counts only 30 November in that week's totals and December's counts only 1 to 6 December, so each month's week totals add up to the month.
12. Given the year view for 2026, then each month shows its trades, total R and net P&L per currency, the year totals equal the sum of the months, and clicking December opens December's month view.
13. Given the user filters by a tag, a setup or one portfolio, then the days, weeks and summary only count matching trades, the filter stays in the URL across previous, next, Today and the year switch, and the filter bar shows no date range.
14. Given the filter is one portfolio with a starting balance of 10,000, then 1 December also shows a return of 1.50%; with all portfolios, no day return % shows.
15. Given the user clicks 1 December, then a dialog lists its 2 trades, newest close first, each linking to the trade, and "Open in journal" and "Stats for this day" open those pages filtered to that close day and the same filter.
16. Given the user opens `/calendar?month=2026-07`, `?year=2025`, or a month outside 2000-01 to the end of next year, then the first two show that month and year, and the last shows the current month with "That month can't be shown."
17. Given user A's trades, when user B (including an Admin) opens the calendar, or puts A's portfolio or label ids in the filter, then none of A's trades or figures appear.
18. Given a user with "hide dollar amounts" on, when they open the month view, the year view or a day dialog, then every net P&L in the DTO is empty or null, no $ shows and the page source has none of those numbers, while colours, levels, counts, R, win rate, profit factor, day counts, best and worst day and return % still show.
19. Given a month with no closed trades matching the filter, then the grid shows with no coloured days and "No closed trades in December 2026", with Clear filters when filtered.
20. Given every day cell with trades, then its label for screen readers names the day, trade count, R and (when shown) net P&L, and it can be opened with the keyboard.
21. Given a narrow screen, then the month shows as a list of trading days with the same figures and colours, and a week total row after each week.
22. Given 5,000 closed trades with 4 fills each in one year for one user, when they open that year's view, then it loads in under 2 seconds against the test database.
23. Given the calendar is opened, then no audit row is written.
24. Given the repo, when `dotnet build -warnaserror` and `dotnet test` run, then both pass, the architecture tests still pass, and no secret is committed.

## Test plan
- Domain.Tests: `CalendarMonth` bounds, grid start and end for months starting on a Monday and on a Sunday, previous and next across years (1, 16); `PnlCalendarCalculator` table tests: the worked example's days, levels, weeks and summary (2, 3, 4, 5), local day assignment across both daylight saving changes in America/New_York (6, 7), no-R days (9), mixed currencies (10), weeks split at month edges (11), year months and totals (12), day return % with and without a starting balance (14), best and worst day ties, empty range; summary figures equal `JournalStatsCalculator` for the same trades (5).
- Application.Tests (fakes): the handler replaces the filter's dates and basis, applies outcome and has-stop afterwards, and counts open trades left out (8, 13); ownership including Admin and another user's portfolio and label ids (17); `PnlCalendarMapper` empties every money field when hidden and fills them when not, with a reflection walk over every `decimal` in `PnlCalendarDto` (18); validator for year, month and time zone (16).
- Infrastructure.Tests (Testcontainers Postgres): the query end to end with seeded trades in two currencies and time zone edges (6, 10); deleted trades left out; no audit row on a load (23); year timing with 5,000 seeded trades (22).
- Web.Tests (bUnit): month grid layout, colours, levels and greyed days (1, 2, 3); week column (4); summary tiles and the left-out line (5, 8); year view and its links (12); URL state for month, year and filter, and the hidden date range in the filter bar (13, 16); day dialog and its links (15); "Hidden" and no amounts in the markup (18); empty state (19); screen-reader labels and keyboard (20); narrow layout (21); nav link and anonymous redirect (1).
- E2E (Playwright): close trades on two days, open the calendar, check the cells and summary, open a day and follow "Stats for this day" (2, 5, 15); go to the previous month and back with a tag filter kept (13); turn on hide $ and check no $ while R and colours show (18); a second user sees none of the first user's days (17).
- CI (24): existing workflow, no changes needed.

## Ordered task list
1. Add `CalendarMonth`, with Domain tests.
2. Add `DayResult` and `PnlCalendarCalculator` with its result types, with table-driven Domain tests.
3. Add the calendar DTOs and `PnlCalendarMapper` with hide-$ handling, with Application tests including the reflection walk.
4. Add `GetMyPnlCalendarQuery`, its validator and handler, with filter, ownership and fallback tests.
5. Add the Infrastructure tests: end to end, deleted trades left out, no audit rows, and the year timing test.
6. Add the `ShowDateRange` parameter and the Calendar view link to the filter bar, with bUnit tests.
7. Add the `/calendar` page with the header, URL state, nav link and month summary, with bUnit tests.
8. Add the month grid with colours, levels, the week column and screen-reader labels, with bUnit tests.
9. Add the day dialog, with bUnit tests.
10. Add the year view, with bUnit tests.
11. Add the narrow-screen list layout and the empty state, with bUnit tests.
12. Add the E2E flows.

## Audit and hidden-$ summary
- Audited: nothing new. The calendar only reads, and reads aren't audited. It has no commands and adds no tables or fields.
- Hidden $: every day, week, month, year and summary net P&L is empty in the DTO, and the summary tile says "Hidden". Colours (from the sign only), strength levels (from R), counts, R, win rate, profit factor, day counts, best and worst day (by R) and return % for one portfolio still show. The day dialog follows the journal's rules.

## Risks
- Putting a trade's whole P&L on its close day means a swing trade that scaled out over a week shows everything on the last day, and partial exits of open trades don't show at all. That matches `/stats`, but not a broker statement that books each exit on its own day. Booking by exit fill is a later option; it would need per-fill realised P&L, which `TradeCalculator` already works out internally.
- The colour shows whether a day was up or down even with amounts hidden. Win and loss are already visible everywhere with amounts hidden, so this reveals nothing new, but it is visible to anyone looking at the screen.
- With several currencies a day can be up in one and down in another. "Mixed" is honest but less striking than one colour; a combined total would need currency conversion, which is out of scope.
- Strength levels are relative to the largest day on the page, so the same day can look stronger or weaker in the month view than in the year view. The R figure in each cell is the absolute value.
- Return % per day is against the starting balance, not the balance on that day, the same as account % everywhere else in the app.
- A CSS grid built by hand needs care to stay readable on small screens and with high-contrast settings. The list layout and the screen-reader labels cover this, and the bUnit tests check them.
