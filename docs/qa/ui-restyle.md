# QA report: ui-restyle

- Branch: `feature/ui-restyle` from `main` at `159e549` (after `ui-fixes` merged), checked against `docs/plans/ui-restyle.md` and CLAUDE.md
- Date: 2027-01-02
- **Overall result: PASS, with 3 deviations from the plan (D1 to D3) and 1 fixed test defect (D4). No open defect blocks the merge.**

The developer and QA passes ran in one Claude Code session, not as separate `developer` and `qa` agents, so `metrics/agent-runs.jsonl` has no agent-run lines for this feature. The plan approval is logged as an intervention.

Evidence comes from the unit suites, the Playwright E2E suite, and layout probes in headless Chromium against the running app (http://127.0.0.1:5080, sample data: 2 users, 3 portfolios each in USD and EUR, 16 trades including open, planned, closed, option and past-expiry trades, one user with amounts hidden).

## Build and tests

| Step | Result |
|---|---|
| `dotnet build -warnaserror` | ok, 0 warnings, 0 errors |
| Domain.Tests | 329 passed |
| Application.Tests | 231 passed |
| Architecture.Tests | 8 passed |
| Infrastructure.Tests (Testcontainers Postgres) | 162 passed |
| Web.Tests (bUnit) | 195 passed (132 before, 63 new in `Restyle/`) |
| E2E (Playwright .NET) | 38 tests (30 existing, 8 new in `RestyleFlowTests`). 38/38 in 3 full runs after the D4 fix. |

E2E ran on a local headless Chromium (`@sparticuz/chromium`) because `playwright install` can't download browsers here. `AppFixture` now takes `E2E_CHROMIUM_PATH` and `E2E_CHROMIUM_ARGS`; without them it behaves as before, so CI is unchanged.

Before and after screenshots (13 pages, desktop 1440 and phone 390, light and dark, with and without hidden amounts): `ui-screenshots-restyle/` in the project files, 104 images. After the fixes below, no page scrolls sideways at 390px.

## Acceptance criteria

| # | Criterion | Evidence | Result |
|---|---|---|---|
| 1 | .NET 10 and MudBlazor 9, no new package, no Domain/Application/Infrastructure change | `git diff main --stat` touches only `src/TradeJournal.Web`, `tests/`, `docs/` and `metrics/`. No `.csproj`, props or package file changed. The Inter font is a self-hosted file, not a package. | PASS |
| 2 | Dark or light from the device; Light, Dark, Device in the user menu apply at once and after reload and on sign-in | bUnit `ShellTests.Picking_dark_switches_the_theme_at_once_and_saves_it_in_the_browser_only`, `A_saved_dark_choice_applies_when_the_layout_loads`. E2E `Criteria_2_and_25_the_theme_follows_the_device_then_the_users_choice_even_on_the_sign_in_page`. `theme-init.js` sets the theme before first paint on static pages. | PASS |
| 3 | Text colours ≥ 4.5:1, borders and focus ring ≥ 3:1, light and dark | bUnit `AppThemeContrastTests` (5 tests). The light loss red was darkened to `#C81E1E` after the test measured 4.41:1 on the raised surface. | PASS |
| 4 | Inter from `wwwroot/fonts`, no Google Fonts request, tabular figures | E2E `Criterion_4_the_font_is_inter_from_the_app_and_nothing_goes_to_google_fonts`. `font-variant-numeric: tabular-nums` on body. | PASS |
| 5 | Visible focus ring on every stop, visual order | E2E `Criterion_5_every_stop_on_the_trade_page_shows_a_focus_ring`. The ring is a 2px `:focus-visible` outline; the page title that takes focus after navigation is exempt because it isn't a tab stop. | PASS |
| 6 | 1440: sections Overview, Trading, Setup (+ Admin for admins), current page highlighted, collapse remembered | bUnit `The_sidebar_has_overview_trading_and_setup_for_users_and_no_admin`, `Admins_get_the_admin_section`, `Collapsing_the_sidebar_is_remembered_in_the_browser`. E2E `Criterion_6_at_1440px_collapsing_the_sidebar_is_remembered_after_a_reload`. | PASS |
| 7 | 375: link tap closes the drawer; top bar has menu, name, New trade, user menu, no overlap | bUnit `On_a_phone_the_menu_opens_over_the_page_and_closes_after_a_link_is_followed`. E2E `Criterion_7_on_a_phone_the_menu_opens_over_the_page_and_closes_after_a_tap`. Screenshots `after-phone-*`. | PASS |
| 8 | "Amounts hidden" chip links to Settings only while hidden | bUnit `The_amounts_hidden_chip_shows_only_while_amounts_are_hidden_and_links_to_settings`, `The_chip_reads_the_users_setting_when_the_layout_loads`. On phones it shows as an icon with the same link. | PASS |
| 9 | User menu: email, Account, theme choice, Sign out | bUnit `The_user_menu_has_the_email_account_theme_choice_and_sign_out`. Every E2E flow signs out through the menu (`Steps.SignOutAsync`). | PASS |
| 10 | Each listed page has a `PageHeader` and `SectionCard`s | bUnit `Criterion_10_every_user_page_has_a_page_header_with_its_title`, `Each_admin_page_has_a_page_header`. | PASS |
| 11 | Signed figures with colour, arrow and spoken label; zero plain | bUnit `Profit_shows_a_plus_an_up_arrow_the_profit_colour_and_a_spoken_label`, `Loss_shows_a_minus_a_down_arrow_and_the_loss_colour`, `Zero_has_no_colour_and_no_arrow`, `A_figure_reads_with_its_sign`. Existing list, journal and stats tests updated to `+990.00`, `USD +990.00`, `+1.98R`, `−1.00R`. | PASS |
| 12 | Trade page tile groups Result, Position, Risk, Costs; Add fill, Add exit, More (Delete) in the header; tabs in sentence case | bUnit `Criterion_12_the_trade_page_groups_its_tiles_and_puts_its_actions_in_the_header`, `Criterion_12_delete_is_in_the_more_menu_in_the_error_colour`. E2E delete flows open More first. | PASS |
| 13 | Four tags: two chips and "+2" with a tooltip, in the list and the journal | bUnit `Four_labels_show_two_chips_and_plus_two_with_the_rest_in_the_tooltip`. The journal shows 2 chips. The trades list shows 1 chip and "+3": see D1. | PASS with deviation (D1) |
| 14 | Trades list at 1440: sticky header, numbers right-aligned, no column cut off | Probe at 1440 with the nav open: header cells `position: sticky`, number cells `text-align: right`, table 1142px in a 1142px container. The first probe found the table 26px too wide (the card's padding); fixed by dropping the padding on data grid cards above phone width. Below 1440 it scrolls inside its card with the symbol column pinned, as in `ui-fixes`. | PASS |
| 15 | 375: trades, journal, stats, audit fold filters behind "Filters (n)"; lists show stacked rows | bUnit `The_filters_button_counts_active_filters_and_more_filters_counts_the_folded_ones`. E2E `Criteria_7_15_and_24_at_375px_no_page_scrolls_sideways_and_lists_fold_their_filters` (trades rows). Audit has its own `audit-filter-toggle` with the count and `audit-rows`. | PASS |
| 16 | Active filter chip "Status: Open" with remove; removing clears it and updates the URL | bUnit `An_active_filter_shows_as_a_chip_and_removing_it_clears_that_filter_only`, `More_filters_opens_the_rest_and_keeps_the_same_filter_links`. | PASS |
| 17 | Dialogs full screen at 375; centred at 1440 with primary right, Cancel as text; destructive in error colour | Probe on the option trade: Add fill and Delete trade at 390 fill the screen (0,0 390×844); at 1440 centred (600px and 444px wide). Buttons: Cancel `text-default` left, Save `filled-primary` or Delete `filled-error` right. The delete was cancelled. | PASS |
| 18 | Error summary with a link to each field; field errors stay | bUnit `Criterion_18_a_failed_save_lists_each_problem_at_the_top_with_a_link_and_keeps_the_field_errors`. | PASS |
| 19 | Chart lines primary, loss bars red, profit bars green, grid in divider colour, dark follows theme | bUnit `Criterion_19_the_r_distribution_puts_losing_buckets_in_one_series_and_winning_ones_in_the_other`, `Criterion_19_the_charts_draw_in_the_palette_colours`. The R distribution is a stacked bar with a losing and a winning series. The money curve uses the info colour so the two curves differ. | PASS |
| 20 | Empty states with icon, title, line and action | bUnit `Criterion_20_empty_pages_show_an_empty_state_with_the_right_action`, `An_empty_state_has_an_icon_a_title_a_line_and_an_action`; the labels page test checks "No tags yet". | PASS |
| 21 | Hidden amounts show "Hidden" with an eye-off icon and no number in the markup | bUnit `Criterion_21_with_amounts_hidden_the_trade_page_tiles_say_hidden_with_the_icon`, `A_hidden_stat_tile_has_no_number_in_it`, `A_hidden_amount_shows_hidden_with_an_eye_off_icon`, plus the existing `OptionHiddenAmountsQaTests` and `UiFixesQaPagesTests` hidden checks, all passing. Screenshots `after-*-hidden-dollars-*`. | PASS |
| 22 | Reduced motion turns transitions off | E2E `Criterion_22_with_reduced_motion_transitions_are_off`. | PASS |
| 23 | Touch targets ≥ 44×44 below 960px | E2E `Criterion_23_touch_targets_are_at_least_44px_on_a_phone`. The first run found a 30px top-bar icon button; fixed. | PASS |
| 24 | `ui-fixes` checks still pass | All `UiFixes*` and `Criterion_*` tests from `ui-fixes` pass. No page scrolls sideways at 390px (13 pages, light and dark). The first probe found `/stats` at 432px: the screen-reader text inside the R columns escaped the table's scroll box; fixed with a positioning context. The Figures table now wraps so its values stay in view on a phone. | PASS |
| 25 | Sign-in card with logo at 375 and 1440, light and dark; errors as today | E2E theme test and the existing auth flows (wrong password, empty fields). Screenshots `after-*-sign-in.png`. | PASS |
| 26 | Same audit rows; theme and collapse write none and make no server call | No Application, Infrastructure or command changed; Infrastructure audit tests pass. The theme and sidebar state live in `localStorage` through JS interop (`UiPreferences`); bUnit checks the browser call and that no audit entry is written. | PASS |
| 27 | `-warnaserror` build and all tests pass; E2E flows pass; no secret committed | Table above. The diff has no keys, passwords or connection strings; the sample-data passwords live only in a local seed tool outside the repo. | PASS |

## CLAUDE.md rules

| Rule | Check | Result |
|---|---|---|
| Audit every create, update and delete | No entity, command, interceptor or migration changed. | PASS |
| Hide $ enforced server-side | No DTO changed; money stays null when hidden. The UI only changes how "Hidden" is drawn. | PASS |
| Ownership and admin checks | No query or page authorization changed; the Admin nav section shows only for admins and the admin pages keep their policies. | PASS |
| Dependency rule | Architecture.Tests 8 passed. | PASS |
| Decimal money; no secrets | No money type changed; no secret in the diff. | PASS |

## Deviations and defects

1. **D1 (Low, deviation): the trades list shows one tag chip, not two.** At 1440 with the nav open the table fits with 0px to spare; a second chip pushes the Tags column out of the card, which breaks criterion 14 and `ui-fixes` criterion 2. The list keeps `ui-fixes`' one chip and "+N" with the tooltip. The journal shows two.
2. **D2 (Low, deviation): Show DTE and Show deleted stay as switches in the page header**, not in an options menu, so existing tests and selectors keep working.
3. **D3 (Low, deviation): smaller choices.** Portfolio Edit and Delete are visible buttons on each card, not a card menu. The fill dialog has no calculated preview box (that would be new computation). Journal day totals add up the figures already in the DTOs. Close as expired stays in the trade header on phones. The audit action chip text keeps the enum names (for example `LoginFailed`). The trade page adds a "No stop" warning chip.
4. **D4 (Low, fixed): an E2E sign-in check sometimes failed.** `OptionFlowTests.Filter_the_list_by_options_and_see_the_contract_label` failed once in 4 local runs, and on PR 19's first CI run `TradeFlowTests.Plan_scale_in_...` failed in `Steps.ExpectSignedInAsAsync`. The helper opens the user menu to read the email, then presses Escape, and the menu sometimes ignores Escape because its keyboard handler isn't listening yet. `Steps.CloseUserMenuAsync` now presses Escape and, if the menu is still open after 2 seconds, clicks the menu button again. After the fix the suite passed 38 of 38 in 3 full local runs in a row.
