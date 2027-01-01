# QA report: ui-fixes

- Branch: `feature/ui-fixes` (3 commits ahead of `main`), checked against `docs/plans/ui-fixes.md` and CLAUDE.md
- Date: 2027-01-01
- **Overall result: PASS. Three low-severity defects are open (D1 to D3). The browser (E2E) suite was not run here; it runs in GitHub CI.**

All 20 acceptance criteria pass. The evidence comes from Domain, Application, Infrastructure (Testcontainers Postgres) and bUnit tests, plus layout checks in headless Chromium against the running app (http://localhost:5033, sample data, New York time zone, today 2027-01-01). Playwright .NET can't download its browsers in this environment, so no E2E test ran here. The E2E project builds with `-warnaserror`, and its R expectations were updated to `2.00R` and `1.00R`.

QA added 7 tests in 2 new files. They are uncommitted.
- `tests/TradeJournal.Infrastructure.Tests/UiFixesQaTests.cs` (1 test, criterion 12). It runs the Style filter with a fixed clock, including trades opened just before and just after midnight in New York. Then it reads trades through the list, detail, journal and stats queries and checks that the audit row count didn't change and the stored style and row version are unchanged. The plan asked for an Infrastructure test that reading writes no audit row, but none existed. The developer's filter test uses the wall clock and only checks the "opened today" case when the test isn't running across midnight.
- `tests/TradeJournal.Web.Tests/UiFixesQaPagesTests.cs` (6 tests):
  - criterion 3, with the plan's exact example, on the trade page and in the list
  - criterion 7: with $ hidden, the list, journal and stats show Hidden with no currency code beside it and no hidden number in the markup
  - criterion 8: fill times have no seconds, and list dates have the time in a tooltip
  - criterion 14: leaving the page with unsaved changes asks first, and Stay keeps the page
  - criterion 19: the home page links

The Web suite then passed 10 runs in a row.

## Build and tests

| Step | Result |
|---|---|
| `dotnet build TradeJournal.slnx -warnaserror --no-incremental` | ok, 0 warnings, 0 errors (before and after the QA tests) |
| `dotnet test --filter "FullyQualifiedName!~TradeJournal.E2E"` | 862 passed, 0 failed |
| Domain.Tests | 329 passed |
| Application.Tests | 231 passed |
| Architecture.Tests | 8 passed |
| Infrastructure.Tests (Testcontainers) | 162 passed (161 from the developer, 1 added by QA) |
| Web.Tests (bUnit) | 132 passed (126 from the developer, 6 added by QA); 10 runs in a row with no failure |
| E2E (Playwright) | not run here (CI runs them): browsers can't be downloaded in this environment |

Layout checks: QA scripts in `/home/claude/qa-scripts` (`layout.mjs`, results in `layout.json`) ran against the running app at 390 px (phone) and 1440 px (desktop with the nav open). They also checked the live database, read-only.

## Acceptance criteria

| # | Criterion | Evidence | Result |
|---|---|---|---|
| 1 | Every listed page at 390 px: scroll width ≤ viewport | Headless run: `/`, `/trades`, closed and open stock trades, open, past-expiry and closed option trades, `/portfolios`, `/journal`, `/stats`, `/settings`, `/trades/new` (and `/journal/labels`) all had scrollWidth 390 = viewport 390. On a phone with Show DTE on, the grid scrolls inside its card (1163 of 358 px) and the Symbol column stays in view (`position: sticky`). | PASS |
| 2 | Trades grid at 1440 px with the nav open fits its card; R and Held visible | Drawer open. Grid container scrollWidth 1152 = clientWidth 1152. R spans 1134–1198 px and Held 1198–1255 px, inside the card's right edge (1416). Every row is one line (37 px). With Show DTE on, the grid scrolls inside the card (1163 of 1152), as the plan allows. | PASS |
| 3 | AAPL call expiring 2027-01-08, first bought 2026-12-20, viewed 2027-01-01: list and chip 7, DTE at entry 19; closed 2026-12-24: DTE at close 15, no chip | Domain `Ui_fixes_3_days_to_expiration_on_an_open_option_counts_the_days_left_from_today_in_new_york`, `Ui_fixes_3_..._closed_option_counts_from_the_close_date`, `Criterion_15_days_to_expiration_at_entry_...`. **QA** `Criterion_3_an_open_call_shows_7_days_left_on_the_chip_and_the_list_and_19_at_entry`, `Criterion_3_the_same_call_closed_on_2026_12_24_shows_dte_at_close_15_and_no_chip`. Live: the AAPL 2027-01-08 210 C chip says "7 DTE", the list says 7, and the Contract tab says "DTE at entry: 19". The closed QQQ trade shows "DTE at close 23" and no chip. | PASS |
| 4 | Open option past expiration: negative DTE, Past expiration shown | Domain `Ui_fixes_4_days_to_expiration_goes_negative_past_the_expiration`. Live: IWM 2026-12-31 shows a "-1 DTE" chip and "Past expiration" on its page, and the Past expiration icon with a tooltip in the list. | PASS |
| 5 | 447.0666… → 447.07; 0.0525 → 0.0525; typed 190.2 → 190.20; 1.2345 → 1.2345 | bUnit `Criterion_5_worked_out_averages_show_two_places_or_four_below_one`, `Criterion_5_typed_prices_show_as_typed`. Live: MSFT Avg entry 447.07 on the list and the page; the AAPL stock trade's average entry shows 190.20. | PASS |
| 6 | R always has two places on the list, trade page, journal and stats | bUnit `Criterion_6_r_always_shows_two_places` (TradeFormat and JournalFormat share `FormatR`). The targets editor uses the same format. Live: list 0.00R and 2.02R, page 0.37R, journal 1.98R, stats 0.96R and 6.72R. | PASS |
| 7 | List, journal and stats show `USD 208.00`; trade page `208.00`; hidden: `Hidden` with no code and no number | bUnit `Criterion_7_money_in_lists_carries_its_currency_code_and_hidden_never_does`. **QA** `Criterion_7_with_hiding_on_the_list_journal_and_stats_show_hidden_with_no_currency_code_and_no_number`, which searches the markup for a 3-letter code before Hidden and for the hidden P&L and quantity digits. Also `OptionHiddenAmountsQaTests` (list and page). Live: list "USD 208.00", journal "USD 208.00", stats tile "USD 1,941.90", breakdowns "USD 493.50", trade page "188.00", By currency and portfolios tables without a code (both have a Currency column). | PASS |
| 8 | No seconds on any time; option label `SYMBOL yyyy-MM-dd STRIKE C\|P` | Domain `OptionValueTests` (label), Infra `OptionLifecycleTests` (`AAPL 2027-01-15 200 C`). **QA** `Criterion_8_fill_times_have_no_seconds_and_the_list_shows_dates_with_the_time_in_a_tooltip`. Live: fills "2026-12-20 09:29", list "2026-12-28" with the tooltip "2026-12-28 09:28". The admin audit trail keeps seconds ("18:37:30"), as the plan says. | PASS |
| 9 | Stats: By currency fits or scrolls; no tile alone on a row at 1440; every breakdown tab reachable; R counts once; largest win/loss rows name one trade each | App `Criterion_9_largest_win_by_r_and_by_percent_each_name_their_own_trade`; bUnit `StatsPagesTests`. Live at 1440: all 7 tiles in one row; the By currency table is 1120 px in a 1120 px wrapper; all 10 tabs sit inside the tab bar, with no scroll buttons; 0 bucket chips, and each bar label carries its count ("1 to 2 (2)"); four rows such as "Largest win (%) 99.85% (SPY 2026-12-19 580 P)" and "Largest loss (R) -1.35R (NVDA)". | PASS |
| 10 | `/journal` with 11 trades at 1440 ≤ 60% of 4162 px (2497) | Live: 2355 px (56.6%). Cards are full width (1152 px) and 96–125 px tall. | PASS |
| 11 | Toggle groups as tall as the fields; at 390 px the filters fold behind "Filters (n)" | Live: toggle groups 40 and 40 px, fields 40 px, audit page boxes all 40 px. At 390 px the filter body is `display:none` behind "FILTERS". With `?status=Open&style=Swing` the button reads "FILTERS (2)", and opening it shows the filters without sideways scroll. | PASS |
| 12 | Open, never styled, opened 2026-12-28, viewed 2027-01-01: `Swing (auto)`, matches Swing not Day; opened today: `Day (auto)`; a style set by hand shows as set; reading writes no audit row | Domain `TradeStyleEffectiveTests` (7). App `Criterion_12_an_open_trade_held_overnight_shows_swing_...`. Infra `Ui_fixes_12_the_style_filter_keeps_hand_set_styles_...`, and **QA** `UiFixesQaTests.Criterion_12_the_style_filter_uses_the_effective_style_and_reading_writes_no_audit_row`: fixed clock, 23:30 New York the day before matches Swing, 00:30 today matches Day, hand-set, closed and planned trades match Day, no new audit rows, stored rows unchanged. Live: the MSFT and AAPL call pages say "Swing (auto)" while the database still stores `Day` with `style_set_by_user = false`, and `audit.audit_log` has only Login rows since the seed, none for Trade. The list shows "Long · Swing" without "(auto)": see D1. | PASS |
| 13 | Closed trade: no open quantity tile, "Final stop", "Final" chip | bUnit `Criterion_13_a_closed_trade_...`, `Criterion_13_an_open_trade_keeps_...`. Live: QQQ has no open tile, "Final stop 3.00" and a "Final" chip. | PASS |
| 14 | Each Save disabled until its section changes; "Unsaved changes"; leaving asks | bUnit `Criterion_14_each_save_is_off_until_its_section_changes_...`. **QA** `Criterion_14_leaving_the_trade_page_with_unsaved_changes_asks_first_and_stay_keeps_the_page`. Live on MSFT: the 3 Save buttons start disabled. After a notes edit, the "Unsaved changes" chip shows and Save details is enabled. Clicking "All trades" opened "Unsaved changes … STAY / LEAVE", and Stay kept the URL. Nothing was saved. | PASS |
| 15 | Targets over 100%: error shows once | bUnit `Criterion_15_the_over_100_error_shows_once` | PASS |
| 16 | Every delete confirmation's Delete is red | bUnit `Criterion_16_a_delete_confirmation_shows_a_red_delete_button`. All 7 confirmations (fill, trade, close as expired, portfolio, label, screenshot, leave) go through `ConfirmAsync`, which is destructive by default. Live: the Delete trade confirmation button is `mud-button-filled-error`, rgb(244, 67, 54). It was cancelled. | PASS |
| 17 | Snackbar doesn't cover Sign out | Live: a 6 MB screenshot was refused in the browser, so nothing was saved, and the snackbar showed at the bottom right (1054,826 to 1416,876). Sign out is at 1310,14 to 1416,50. No overlap. The container class is `mud-snackbar-location-bottom-right`. | PASS |
| 18 | Two portfolios, trade saved in the second: New trade picks the second | bUnit `Criterion_18_the_new_trade_form_picks_the_portfolio_of_the_last_trade`; App `Criterion_18_the_form_picks_the_portfolio_of_the_most_recent_trade`; Infra `LastUsedPortfolioIdAsync` (in the Ui_fixes_12 test). Live: the form picks "Swing account", which holds the most recently created trade (GOOGL). | PASS |
| 19 | Signed-in home links to New trade, Trades, Journal, Stats | **QA** `Criterion_19_the_signed_in_home_page_links_...`. Live: the 4 links go to `/trades/new`, `/trades`, `/journal` and `/stats`. | PASS |
| 20 | Clean `-warnaserror` build; existing tests pass, updated only for formats and DTE | Table above. The changed tests only touch the label format (`2027-01-15`), `0.00R`, DTE at entry (options criterion 15 now asserts `DaysToExpirationAtEntry` 32), the effective style in the filter test, and closed-trade tiles. | PASS (E2E not run here) |

## CLAUDE.md rules

| Rule | Check | Result |
|---|---|---|
| Audit every create, update and delete | No interceptor, entity or migration change. `TradeStyleRule.Effective` and `Trade.EffectiveStyle` are pure reads. The QA Infra test and the live `audit.audit_log` show that reads write nothing. The details form sends a style only when the user picks one that differs from the effective style, so saving notes on an overnight trade doesn't pin Swing. Picking a style still writes the usual `Update` row. | PASS |
| Hide $ enforced server-side | No money field was added to a DTO. The new stats fields are trade names, and `DaysToExpirationAtEntry` is a day count. `MoneyWithCode` returns plain "Hidden" when the amount is null. The QA bUnit test finds no code next to Hidden and no hidden digits on the list, journal or stats. | PASS |
| Ownership checks in Application | `LastUsedPortfolioIdAsync` filters by owner, and the handler keeps the result only if it is one of the caller's active portfolios. The Style filter stays inside the owner-scoped query. No new command or query skips `ICurrentUser`. | PASS |
| Dependency rule | Architecture.Tests 8 passed. Domain and Application use only the BCL `TimeProvider`, with no EF Core, Identity or MudBlazor. | PASS |
| Decimal money; no secrets | No `double` or `float` was added for money (the only `double` is the existing chart series). The diff has no keys, passwords or connection strings. | PASS |

Notes: `TradeRepository` takes an optional `TimeProvider` (it falls back to `TimeProvider.System`). DI registers `TimeProvider.System`, and `SystemDateTimeProvider` wraps the same provider, so the list's style and the filter's style use one clock in production. `ITradeRepository.LastUsedPortfolioIdAsync` is a default interface method that returns null. Only `TradeRepository` and the test fakes implement the interface, and all of them override it.

## Defects

1. **D1 (Low): the trades list doesn't show "(auto)" in the Side column.** UI change 8 specifies `Long · Swing (auto)`, but `TradeSummaryDto` carries no `StyleSetByUser`, so the list shows `Long · Swing` for hand-set and automatic styles alike.
   - Steps: open `/trades`, find MSFT (open since 2026-12-28, never styled), then open its page.
   - Expected: `Long · Swing (auto)` in the list.
   - Actual: the list shows `Long · Swing`; only the trade page shows `Swing (auto)`.
   - Criterion 12 is met on the trade page and by the filter.
2. **D2 (Low): journal day headings aren't `yyyy-MM-dd`.** The plan says dates are `yyyy-MM-dd` everywhere, but `JournalFormat.Day` still renders headings like "Friday 1 January 2027". This is unchanged from `main`, and no criterion names it.
   - Steps: open `/journal`.
   - Expected: `2027-01-01`, or `2027-01-01 (Friday)`.
   - Actual: `Friday 1 January 2027`.
3. **D3 (Low, cosmetic): the stats breakdown header says `$` while its cells name the currency.**
   - Steps: open `/stats` and look at Breakdowns.
   - Expected: a header of `Net P&L`, since each cell names its currency.
   - Actual: the header reads `Net P&L $` above cells such as `USD 493.50`.

## After QA (developer)

- D3 fixed: the breakdown header now reads `Net P&L`.
- D1 and D2 are kept by decision and the plan now says so: the list's Side cell leaves out "(auto)" so the row keeps fitting its card (the trade page chip shows it), and journal day headings keep their long form because they are headings, not data.
