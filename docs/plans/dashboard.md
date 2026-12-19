# Plan: dashboard

Status: draft for review. No application code is written until this plan is approved.
Depends on: `foundation`, `portfolios`, `stock-trades`, `options` and `journal` (all merged to `main`). Build this on `feature/dashboard`.

## Goal
Give users one page that answers "how am I doing, and what needs me?" across all their portfolios. The dashboard replaces the signed-in home page. For a period the user picks (today, this week, this month and so on) it shows headline results, a card per portfolio with its balance, return and open risk, every open position with its size and risk to the stop, a short list of trades that need attention, the R equity curve, the most recently closed trades and the best setups. Everything is computed from the trades already logged, nothing is stored, users only ever see their own portfolios and trades, and with "hide dollar amounts" on, every $ figure stays on the server while counts, %, R and ratios still show.

## Assumptions and out of scope
Decisions already made: the dashboard was described in chat as "a summary page across portfolios". It isn't on the foundation roadmap (which ended at journal views and stats); the foundation plan listed dashboards as out of scope for that milestone only. Everything from the earlier plans still holds (ownership, audit, hide-$, soft delete, average cost P&L, R from the initial stop, realised figures only, no live prices).

Defaults chosen for this plan (change any of them in review):
- **The dashboard is the home page.** Signed-in users land on it at `/`; the nav item "Home" becomes "Dashboard" (dashboard icon). The anonymous home page stays as it is. The current home page summary (`HomeSummary`, this month's four tiles) is replaced by the dashboard's headline tiles, so it's removed.
- **A period picker** with Today, This week, This month (default), This quarter, This year and All time. Periods are calendar periods in the browser's time zone, as on the stats page; weeks start on Monday; quarters are calendar quarters. A custom date range stays on `/stats`.
- **A portfolio scope** with "All portfolios" (default) or one portfolio. A portfolio id that isn't the user's, or is deleted, shows "That portfolio isn't available." and falls back to all portfolios.
- **Period and scope live in the URL** (`?period=month&portfolio=<id>`), so the dashboard can be bookmarked and Back works.
- **Period figures count trades closed in the period**, like `/stats` with the close date basis. They reuse `JournalStatsCalculator`, so win, loss, breakeven, win rate, profit factor, R figures and per-currency money match `/stats` exactly for the same dates and portfolio. Open and planned trades are left out of period figures.
- **Headline tiles** for the period: closed trades, win rate, net P&L (per currency), total R, profit factor and expectancy R. The tiles link to `/stats` with the same close-date range and portfolio. No comparison with the previous period.
- **A card per portfolio** (active portfolios only, sorted by name), showing:
  - starting balance, and **balance** = starting balance + the realised net P&L of all its trades so far, open trades' partial exits included. Deposits and withdrawals aren't modelled, so this is "starting balance plus realised P&L", and the card says so in a tooltip.
  - **all-time return %** = all realised net P&L ÷ starting balance.
  - for the period: net P&L $, return % (period net P&L of closed trades ÷ starting balance), closed trades, win rate and total R.
  - open positions, **open exposure %** and **open risk %** (both below).
  - links to `/trades` and `/stats` filtered to that portfolio.
  A portfolio with no trades shows "No trades yet" and a New trade button.
- **An "All portfolios" totals row** under the cards: counts, win rate and R combined; money per currency, never added across currencies; no combined %, because % of different starting balances can't be added. It only shows when there is more than one portfolio.
- **Open exposure** of an open trade = open quantity × average entry × multiplier (the cost of what is still held, fees left out). Exposure % = exposure ÷ the portfolio's starting balance. The existing size % uses the total entry cost, so it doesn't fall as the trade scales out; exposure does.
- **Open risk** of an open trade = what is lost if the active stop is hit on the open quantity: (average entry − active stop) × open quantity × multiplier for a long, (active stop − average entry) × open quantity × multiplier for a short, fees left out. If that is zero or less (the stop is at or past the entry), the trade is **risk free** and adds 0. A trade with no stop has no open risk figure; it shows "No stop", is left out of the totals, and the card says how many trades have no stop. Open risk % = open risk ÷ starting balance. A portfolio's open risk % is the sum over its open trades.
- **Open positions table**: every open trade in the scope, oldest opened first, with the contract or symbol, portfolio, direction, opened date, time held, exposure %, open risk % (or "Risk free" or "No stop"), realised P&L so far ($), and for options days to expiration with the "Past expiration" chip from the options milestone. It shows up to 50 rows and then "See all open trades", which opens `/trades` filtered to open trades in the scope. Open positions don't depend on the period.
- **Needs attention**: up to 10 trades of each kind, each linking to the trade, with "and N more" when there are more:
  - open trades with no stop;
  - options past expiration that are still open;
  - open options expiring within 7 days (days to expiration 0 to 7, as the options milestone counts them in New York);
  - trades closed in the period with no rating and no notes ("Not reviewed yet").
  The section is hidden when nothing needs attention.
- **R equity curve** for the period: cumulative R of the period's closed trades by close time, and the cumulative $ curve per currency when amounts show (the same curves as `/stats`).
- **Recently closed**: the 5 most recently closed trades in the scope, whatever the period, with R, P&L % and P&L $.
- **Top setups**: the 3 setups with the highest total R in the period, from the existing setup breakdown, with trades, win rate and total R. Trades without a setup are left out. Hidden when no closed trade in the period has a setup.
- **Current streak**: the run of wins or losses at the end of all closed trades in the scope by close time (for example "3 wins"). A breakeven ends a streak and shows "No streak".
- **One load, computed on read.** The dashboard loads the user's trades in the scope once (with fills and stops, as `/stats` does) and computes everything in memory. Nothing is stored and there is no migration. The bar is the same as `/stats`: 5,000 trades in under 2 seconds.
- **Nothing on the dashboard can be changed in place.** It is read-only and links to the pages where changes are made.

Out of scope: a P&L calendar or month heatmap (its own plan comes next; it may add a small calendar to the dashboard); comparing with the previous period; deposits, withdrawals and a true running cash balance; unrealised P&L and live prices; currency conversion and a combined total across currencies; custom widgets, rearranging or hiding dashboard sections; saving a default period or portfolio; goals and targets (such as a monthly R goal); admin dashboards across users; email or push alerts for the attention list.

## Domain changes
- `OpenPositionCalculator` (Domain/Dashboard, pure, no I/O): `Calculate(Trade trade, TradeMetrics metrics, decimal? startingBalance)` returns `OpenPosition(decimal OpenQuantity, decimal Exposure, decimal? ExposurePercent, decimal? OpenRisk, decimal? OpenRiskPercent, bool RiskFree, bool HasStop)` for an open trade, using the average entry, the active stop and the multiplier as described under Assumptions. Throws `DomainException` for a trade that isn't open. Percentages are null without a starting balance. `decimal` throughout.
- `DashboardPeriod { Today, Week, Month, Quarter, Year, AllTime }` and `DashboardPeriods.Range(DashboardPeriod, DateTimeOffset nowUtc, TimeZoneInfo zone)` returning `(DateTimeOffset? FromUtc, DateTimeOffset? ToUtc)`: the first and last tick of the period's local calendar days in UTC, correct across daylight saving changes; both null for All time.
- `AttentionKind { NoStop, PastExpiration, ExpiringSoon, NotReviewed }`.
- `DashboardCalculator` (pure): from the scope's trades as `JournalStatsTrade` (the type `/stats` uses), the scope's portfolios (id, name, currency, starting balance), the period range, `nowUtc` and the time zone, returns `Dashboard`:
  - `Period`: the `JournalStats` of the trades closed in the range, from `JournalStatsCalculator` (so the figures match `/stats`).
  - `Portfolios`: per portfolio, the figures listed under Assumptions (`PortfolioSummary`), including balance, all-time return %, the period figures, open count, exposure %, open risk %, open risk $ and the count of open trades without a stop.
  - `Totals`: per-currency money, combined counts, win rate and R across the scope.
  - `OpenPositions`: `(Trade, TradeMetrics, OpenPosition)` for every open trade, oldest opened first.
  - `Attention`: per kind, the matching trades in the order described (oldest first for open ones, newest closed first for Not reviewed) and the total count.
  - `RecentlyClosed`: the 5 most recently closed trades.
  - `TopSetups`: the top 3 rows of the period's setup breakdown by total R, ties by trade count, then by name.
  - `CurrentStreak`: `(TradeOutcome? Outcome, int Length)`.
- No entity changes. No new audited state.

## Application changes
- Query (any signed-in user, own data only): `GetMyDashboardQuery(DashboardPeriod Period, Guid? PortfolioId, string? TimeZoneId)` → `DashboardDto`. An unknown or missing time zone falls back to UTC (`TimeZones.FindOrUtc`).
  - Loads the user's portfolios (`IPortfolioRepository.ListForOwnerAsync(owner, includeDeleted: false)`). A `PortfolioId` not among them raises `NotFoundException`, like any other user's portfolio.
  - Loads the scope's trades once with `ITradeRepository.ListForJournalAsync(owner, new JournalFilter(PortfolioId: ...))` (no deleted trades), calculates each with `TradeCalculator`, and calls `DashboardCalculator`.
  - Label names for the recently closed trades come from `ITradeLabelRepository.GetForOwnerAsync`, as on the journal.
- Validator: `Period` in the enum, `TimeZoneId` at most 100 characters.
- DTOs (Application/Dashboard), built only by a new `DashboardMapper`, which nulls every money field while the owner hides amounts:
  - `DashboardDto(AmountsHidden, Period, FromUtc?, ToUtc?, Headline, Portfolios, Totals, OpenPositions, OpenPositionsTotal, Attention, RCurve, CurrencyCurves, RecentlyClosed, TopSetups, CurrentStreak)`.
  - `DashboardHeadlineDto(Trades, WinRate, NetPnl per currency, TotalR, ProfitFactor (per currency, or one figure for one currency, as on `/stats`), ExpectancyR)`.
  - `PortfolioSummaryDto(Id, Name, CurrencyCode, StartingBalance?, Balance?, AllTimeNetPnl?, AllTimeReturnPercent, PeriodNetPnl?, PeriodReturnPercent, PeriodTrades, PeriodWinRate, PeriodTotalR, OpenTrades, OpenTradesWithoutStop, ExposurePercent, OpenRisk?, OpenRiskPercent, HasTrades)`.
  - `OpenPositionDto(TradeId, PortfolioId, PortfolioName, CurrencyCode, Instrument, DisplayName, Direction, OpenedAtUtc, HoldingTime, ExposurePercent, OpenRiskPercent, RiskFree, HasStop, RealisedNetPnl?, DaysToExpiration, PastExpiration)`.
  - `AttentionGroupDto(Kind, TotalCount, Items)` with `AttentionItemDto(TradeId, DisplayName, PortfolioName, Status, OpenedAtUtc, ClosedAtUtc, DaysToExpiration)`; no money in it.
  - `RecentlyClosed` reuses `JournalCardDto` through `TradeMapper.ToCardsAsync`, so it already hides P&L $; `TopSetups` reuses `BreakdownRowDto` through the journal mapping with its P&L $ column emptied while hidden.
  - Money fields (`StartingBalance`, `Balance`, `AllTimeNetPnl`, `PeriodNetPnl`, `OpenRisk`, `RealisedNetPnl`, headline and totals net P&L, the $ curves) are nullable and null while hidden. Exposure $ is not sent at all; only its % is.
- Authorization: the existing `AuthorizationBehavior` (signed in, not locked); ownership by passing `ICurrentUser.UserId` to every repository call. No `RequiresRole`; an Admin sees only their own dashboard.
- No commands.

## Infrastructure changes
- None to the schema: no new tables, no migration, no new indexes. The scope load is the existing `ListForJournalAsync` with an owner and optional portfolio filter, which uses the existing `trades (owner_user_id, ...)` indexes.
- `IMoneyFieldCatalog` and the audit redaction are unchanged, because no new audited fields exist.
- **Audit coverage:** not affected. The dashboard only reads, and reads aren't audited, like `/stats` and `/journal`. Nothing on the page writes; the links go to pages whose changes are already audited.

## UI changes
- `Home.razor` (`/`): signed-in users see the dashboard; anonymous users see today's sign-in panel. `HomeSummary.razor` is removed. Nav: "Home" becomes "Dashboard" with a dashboard icon, still at `/`.
- **Top bar**: the period picker (`MudToggleGroup` with the six periods) and the portfolio scope (`MudSelect`, "All portfolios" first). Changing either updates the URL and reloads the figures. The period's dates show under it ("1 to 31 December 2026").
- **Headline tiles** (`MudPaper`), each a link to `/stats` with the close-date range and portfolio, built with `JournalFilterQueryString.Uri` (closed basis).
- **Portfolio cards** (`MudCard` in a `MudGrid`, one to three per row by width) as listed under Assumptions, and the "All portfolios" row when there is more than one portfolio.
- **Open positions** (`MudTable`, dense, read-only) with the columns under Assumptions; each row opens the trade; "See all open trades" links to `/trades?status=Open` with the portfolio.
- **Needs attention** (`MudList` grouped by kind with a count chip per kind); hidden when empty.
- **R equity curve** (`MudChart`, line), and one $ curve per currency when amounts show.
- **Recently closed** (compact rows: contract or symbol, close date, R, P&L %, P&L $) and **Top setups** (a `MudSimpleTable`), side by side on wide screens.
- **Current streak** as a chip next to the headline tiles.
- Empty states: no portfolios: "Create your first portfolio" with a button to `/portfolios`; portfolios but no trades: "Log your first trade" with New trade; nothing closed in the period: the tiles show 0 and "No closed trades in this period", and the rest of the page still shows.
- Errors show as snackbars as today.
- Role access: every signed-in user, Admin included, sees only their own dashboard. Anonymous users get the existing anonymous home page.
- **Hidden $ behaviour (server-side):**
  - The DTO carries null for starting balance, balance, all-time and period net P&L, open risk $, realised P&L of open positions, headline and totals net P&L, and empty $ curves, so the page shows "Hidden" and never receives the numbers.
  - All-time and period return %, win rate, profit factor, R figures, exposure %, open risk %, counts, the streak and the R curve still show.
  - Recently closed rows and top setups follow the journal's rules (P&L $ null, the $ column dropped).
  - There are no screenshots on the dashboard.

## Acceptance criteria
1. Given a signed-in user, when they open `/`, then they see the dashboard with "This month" selected and "All portfolios" as the scope; the nav item is "Dashboard"; anonymous visitors to `/` still see the sign-in panel.
2. Given a time zone of America/New_York and now 2026-03-10 15:00 UTC, when the user picks each period, then the ranges are: Today 2026-03-10; This week 2026-03-09 (Monday) to 2026-03-15; This month 1 to 31 March; This quarter 1 January to 31 March; This year 2026; All time no range; and each range starts and ends at local midnight in UTC across the 8 March daylight saving change.
3. Given closed trades in the period with net P&L of +200, +100, 0, −50 and −150 and R of 2.0, 1.0, 0, −0.5 and −1.5 in one USD portfolio, when the user opens the dashboard, then the tiles show 5 trades, win rate 40.00%, net P&L 100, total R 1.0, profit factor 1.50 and expectancy 0.20 R, the same as `/stats` for the same dates.
4. Given a trade closed on the last day of last month in the user's time zone, then it counts in "This quarter" (when in the same quarter) but not in "This month".
5. Given a USD portfolio with a starting balance of 10,000, closed trades with net P&L of +300 and −100 this month and +200 last month, and an open long trade with a realised partial exit of +50, when the user opens the dashboard with This month, then the card shows balance 10,450, all-time return 4.50%, period net P&L 200, period return 2.00%, 2 period trades and 1 open position.
6. Given an open long of 100 shares at an average entry of 50 with an active stop of 48 in that portfolio, then its exposure is 50.00%, its open risk 200 and open risk 2.00%, and the card's open risk is 2.00%.
7. Given an open short of 10 shares at an average entry of 100 with a stop of 105, then its open risk is 50; when the stop moves to 98, then the trade shows "Risk free" and adds 0 to the card's open risk.
8. Given an open option trade of 2 contracts, multiplier 100, average premium 3.00 and an active stop of 1.50, then its exposure is 600 ÷ starting balance and its open risk is 300.
9. Given an open long that bought 100, sold 60, and has 40 left at an average entry of 50, then exposure uses 40 × 50 = 2,000, not the total entry cost.
10. Given an open trade without a stop, then it shows "No stop" in the open positions table, is left out of the open risk total, the card says "1 open trade has no stop", and it appears under Needs attention as "No stop".
11. Given open options expiring in 0, 7 and 8 days and one past expiration, then the 0 and 7 day ones show under "Expiring within 7 days", the 8 day one doesn't, and the past one shows under "Past expiration"; each links to its trade.
12. Given trades closed this month with no rating and no notes, one with a rating only, and one with notes only, then only the first kind shows under "Not reviewed yet".
13. Given 12 open trades without a stop, then Needs attention lists 10 and says "and 2 more"; given nothing needs attention, the section isn't shown.
14. Given 60 open trades, then the open positions table shows the 50 oldest opened and "See all open trades" opens `/trades` filtered to open trades in the scope.
15. Given USD and EUR portfolios, then each card shows its own currency, the totals row shows net P&L once per currency and no combined %, and win rate and R combine both.
16. Given the user picks one portfolio, then only that portfolio's card, its open positions, attention items, curve, recent trades and setups show, and the URL holds its id; a reload or Back keeps the period and scope.
17. Given a portfolio id in the URL that belongs to another user, is deleted, or doesn't exist, then the page says "That portfolio isn't available." and shows all of the signed-in user's portfolios; nothing of the other user's is shown and the query raises not found.
18. Given user A's portfolios and trades, when user B (including an Admin) opens the dashboard, then none of A's portfolios, trades, figures or labels appear.
19. Given closed trades in the scope ending loss, win, win, win by close time, then the streak shows "3 wins"; given the last one is a breakeven, then it shows "No streak".
20. Given setups ORB (total R 3.0), Pullback (2.0), Breakout (−1.0) and Gap (0.5) in the period, then Top setups lists ORB, Pullback and Gap in that order.
21. Given more than 5 closed trades, then Recently closed shows the 5 with the latest close times, whatever the period picked.
22. Given a user with "hide dollar amounts" on, when they open the dashboard, then every money field in the DTO is null or empty and shows "Hidden", the page source has none of those numbers, and returns %, win rate, profit factor, R figures, exposure %, open risk %, counts, the streak and the R curve still show.
23. Given a user with no portfolios, then the dashboard shows "Create your first portfolio"; with portfolios but no trades, "Log your first trade"; with nothing closed in the period, the tiles show 0 and "No closed trades in this period" while open positions and attention still show.
24. Given the headline tiles and a portfolio card's links, when the user follows them, then `/stats` and `/trades` open with the same close-date range and portfolio filter, and `/stats` shows the same headline figures.
25. Given 5,000 trades with 4 fills each for one user, when they open the dashboard with All time, then it loads in under 2 seconds against the test database.
26. Given the dashboard is opened, then no audit row is written.
27. Given the repo, when `dotnet build -warnaserror` and `dotnet test` run, then both pass, the architecture tests still pass, and no secret is committed.

## Test plan
- Domain.Tests: `OpenPositionCalculator` for long, short, option multiplier, scaled-out quantity, stop at and past the entry (risk free), no stop, no starting balance, and a non-open trade refused (6, 7, 8, 9, 10); `DashboardPeriods.Range` for each period, Monday weeks, quarter edges, year edge and both daylight saving changes in America/New_York and Europe/London (2, 4); `DashboardCalculator` table tests: period figures equal `JournalStatsCalculator` for the same trades (3), balance and returns with partial exits on an open trade (5), per-portfolio open risk sums and the no-stop count (6, 7, 10), attention kinds, their order, limits and "more" counts (10, 11, 12, 13), open positions order (14), per-currency totals with no combined % (15), streaks with breakevens (19), top setups order and ties (20), recently closed (21).
- Application.Tests (fakes): ownership for `GetMyDashboardQuery`, including Admin and another user's, a deleted and an unknown portfolio id raising not found (17, 18); one load of the scope's trades (25); `DashboardMapper` nulls every money field when hidden and fills them when not, with a reflection walk over every `decimal` in `DashboardDto`, as `JournalHiddenAmountsQaTests` does for the journal (22); unknown time zone falls back to UTC (2); validator.
- Infrastructure.Tests (Testcontainers Postgres): the dashboard query end to end against seeded portfolios and trades in two currencies (5, 15); deleted trades and portfolios left out (17); no audit row written on a dashboard load (26); timing with 5,000 seeded trades (25).
- Web.Tests (bUnit): period picker and scope read and write the URL and survive Back (1, 16); tiles, cards, totals row, open positions table with "Risk free", "No stop", days to expiration and the past expiration chip (5, 6, 7, 10, 11, 14, 15); attention list with "and N more" and hidden when empty (13); "That portfolio isn't available." (17); "Hidden" for null money and none of the numbers in the markup (22); empty states (23); tile and card links carry the close-date range and portfolio (24); nav label and anonymous home page (1).
- E2E (Playwright): log in, create two portfolios and a few trades, check the cards, open positions and attention list, follow a tile to `/stats` and see the same figures (3, 5, 24); switch period and scope and reload (16); turn on hide $ and check "Hidden" while % and R still show (22); a second user sees none of the first user's portfolios (18).
- CI (27): existing workflow, no changes needed.

## Ordered task list
1. Add `OpenPositionCalculator` and `OpenPosition`, with Domain tests.
2. Add `DashboardPeriod` and `DashboardPeriods.Range`, with Domain tests across time zones and daylight saving changes.
3. Add `AttentionKind`, `DashboardCalculator` and its result types, with table-driven Domain tests.
4. Add the dashboard DTOs and `DashboardMapper` with hide-$ handling, with Application tests including the reflection walk.
5. Add `GetMyDashboardQuery`, its validator and handler, with ownership and fallback tests.
6. Add the Infrastructure tests: end to end with two currencies, deleted rows left out, no audit rows, and the 5,000-trade timing test.
7. Add the dashboard page shell on `/` with the period picker, the portfolio scope and URL state, rename the nav item, and remove `HomeSummary`, with bUnit tests.
8. Add the headline tiles, streak chip and portfolio cards with the totals row and their links, with bUnit tests.
9. Add the open positions table and the Needs attention list, with bUnit tests.
10. Add the R and $ equity curves, Recently closed and Top setups, with bUnit tests.
11. Add the empty states and the "That portfolio isn't available." message, with bUnit tests.
12. Add the E2E flows and update the existing E2E and bUnit tests that relied on the old home page summary.

## Audit and hidden-$ summary
- Audited: nothing new. The dashboard only reads, and reads aren't audited. It has no commands and adds no tables or fields.
- Hidden $: the dashboard DTO nulls starting balance, balance, all-time and period net P&L, open risk $, realised P&L of open positions, headline and totals net P&L, and the $ curves; exposure is only sent as a %. Returns %, win rate, profit factor, R figures, exposure %, open risk %, counts, the streak and the R curve still show. Recently closed and top setups follow the journal's existing rules.

## Risks
- "Balance" is starting balance plus realised P&L. Users who deposit or withdraw will see a balance that doesn't match their broker, and returns and open risk % are against the starting balance, not today's money. The tooltip says so; deposits and withdrawals are a later feature, and would change how every % in the app is worked out.
- Open risk ignores fees and gaps past the stop, so the real loss can be larger. The figure is "risk at the stop", and the page says so.
- Every open trade without a stop is left out of open risk, so a portfolio can look safer than it is. The card's "no stop" count and the attention list make those trades visible.
- With All time and thousands of trades, the dashboard loads and calculates every trade on each visit. Criterion 25 sets the bar; stored per-trade summaries are the next step if a user outgrows it, the same as for `/stats`.
- The home page changes. Existing E2E flows and bUnit tests that check the old home page summary have to be updated (task 12).
- Return %, open risk % and exposure % stay visible while amounts are hidden. Together with a known starting balance they reveal dollar figures, but the starting balance is itself hidden, as it is everywhere else in the app.
- "Not reviewed yet" uses "no rating and no notes" as its test. A user who reviews trades without writing anything will see them listed; tags or mistakes don't count as a review.
