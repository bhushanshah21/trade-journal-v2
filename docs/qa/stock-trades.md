# QA report: stock trades

- Branch: `feature/stock-trades`, checked against `docs/plans/stock-trades.md` and CLAUDE.md
- Date: 2026-12-13
- **Overall result: PASS, with the browser (E2E) suite not run in this environment**

All 25 acceptance criteria are covered by passing Domain, Application, Infrastructure (Testcontainers Postgres) and bUnit tests. The five new Playwright flows compile, but this environment can't download Chromium, so no E2E test ran here, old or new. Run `dotnet test tests/TradeJournal.E2E` locally before merging. No defects are open.

QA went back to the developer step once, for coverage gaps rather than defects: criterion 13 had no database test of the Swing audit `Update`, criterion 18 had no request test of a hidden 50% exit, criterion 22 checked only a details edit from a stale tab, and no page test showed "No stop" (criterion 10). Five tests were added and pass.

## Build and tests

| Step | Result |
|---|---|
| `dotnet build TradeJournal.slnx -warnaserror --no-incremental` | ok, 0 warnings, 0 errors |
| Domain.Tests | 171 passed, 0 failed |
| Application.Tests | 121 passed, 0 failed |
| Architecture.Tests | 8 passed, 0 failed |
| Web.Tests (bUnit) | 42 passed, 0 failed |
| Infrastructure.Tests (Testcontainers) | 105 passed, 0 failed |
| E2E (Playwright) | not run: "Playwright could not install Chromium" for all 20 flows (15 on `main`, 5 new) |
| **Total run** | **447 passed, 0 failed** |

Smoke run: the app started against an empty Postgres 17 database with `Database:MigrateOnStartup`, applied `InitialIdentityAndAudit`, `AddPortfolios` and `AddStockTrades`, and created `trades`, `trade_fills`, `trade_stops` and `trade_targets`. Anonymous requests to `/trades` and `/trades/{id}` returned 302 to `/account/login?ReturnUrl=...`.

## Acceptance criteria

| # | Criterion | Evidence | Result |
|---|---|---|---|
| 1 | Planned long with stop and two targets saved; `Create` rows for trade, stop and both targets with actor and owner | `TradeRequestTests.A_planned_long_trade_is_saved_with_its_stop_and_targets`; `TradeLifecycleTests.Creating_a_planned_trade_audits_the_trade_its_stop_and_its_targets_in_one_request`; bUnit `Saving_a_planned_trade_with_a_live_preview_opens_its_page` | PASS |
| 2 | New trade form shows as many target rows as the setting (3, then 5) | bUnit `The_new_trade_form_shows_as_many_target_rows_as_the_setting` (theory: unset, 3, 5) | PASS |
| 3 | Lowered setting keeps a trade's 5 targets editable; new trade shows 3 | Domain `A_lowered_setting_keeps_and_allows_editing_the_rows_a_trade_already_has`; `TradeRequestTests.Lowering_the_target_setting_keeps_a_trades_existing_rows`; bUnit `Existing_targets_above_the_setting_keep_their_rows` | PASS |
| 4 | Over 100%, half-filled row, wrong-side target, too many rows refused on targets, nothing saved | Domain `Bad_targets_are_refused_and_nothing_changes`, `Short_targets_must_be_below_the_entry`; `TradeRequestTests.Bad_targets_are_refused_and_nothing_is_saved`; bUnit `Saving_bad_targets_shows_the_message_and_saves_nothing`, `The_targets_total_runs_and_warns_over_one_hundred_percent` | PASS |
| 5 | First buy opens the trade; fill `Create` and trade `Update` share a correlation id | Domain `A_first_buy_opens_a_long_and_copies_the_owner_to_the_fill`; `TradeLifecycleTests.The_first_buy_audits_the_fill_create_and_the_trade_update_with_one_correlation_id` | PASS |
| 6 | Scale-in and partial exit: avg entry 105, gross 750, open 150, still Open | Domain `TradeCalculatorTests.Criterion_6_scale_in_and_partial_exit`, `TradeLifecycleTests.Scale_in_partial_exit_and_close_by_percent` | PASS |
| 7 | Exit 100% sells exactly 150, Closed, avg exit 116.25, net = 2,250 − fees, P&L % on 21,000 | Domain `Criterion_7_close_by_percent`, `An_exit_by_percent_rounds_down_to_4_decimals`; bUnit `An_exit_can_close_the_position_by_percent` | PASS |
| 8 | Oversell, sell before first buy, buy after close refused, nothing changes | Domain `Overselling_is_refused_with_the_held_quantity_and_nothing_changes`, `A_sell_dated_before_the_first_buy_is_refused`, `A_fill_after_the_position_closed_is_refused`; `TradeRequestTests.Selling_before_the_first_buy_or_past_the_position_is_refused` | PASS |
| 9 | Short 100 at 50, stop 55, cover at 45: positive net, R about 1.0, Closed | Domain `Criterion_9_short_trade`, `A_short_opens_with_a_sell_closes_with_a_buy_and_cant_overbuy` | PASS |
| 10 | Risk 500, risk % 2.00, size % 40.00, R 2.0 on 1,000; "No stop" without a stop | Domain `Criterion_10_risk_size_and_r`, `Without_a_stop_r_and_risk_are_null`; `TradeRequestTests.Fills_open_and_close_the_trade_with_risk_figures`; bUnit `The_trade_page_shows_the_figures_and_the_stop_history`, `Without_a_stop_the_trade_page_says_no_stop_for_r_and_risk` | PASS |
| 11 | Stop history 95, 98, 102 with times; active 102; R on 95; moves audited `Create`, undo audited `Delete` | Domain `Stop_history_keeps_the_initial_stop_and_every_move_and_undo_removes_the_latest`, `R_uses_the_initial_stop_not_a_later_move`; `TradeRequestTests.Stops_move_and_undo_and_undo_needs_a_move`; `TradeLifecycleTests.Stop_moves_and_undo_are_audited_and_the_history_is_kept` | PASS |
| 12 | Long initial stop at or above entry refused; later move above entry accepted | Domain `A_long_initial_stop_at_or_above_the_planned_entry_is_refused`, `A_later_move_above_the_entry_is_accepted`; `TradeRequestTests.A_stop_on_the_wrong_side_is_refused_on_the_stop_field` | PASS |
| 13 | Same New York date is Day; next date becomes Swing with an audit `Update`; hand-set Day stays | Domain `TradeStyleRuleTests` (7 tests, including UTC midnight and daylight saving); `TradeLifecycleTests.Closing_on_the_next_new_york_date_makes_an_automatic_style_swing_with_an_audit_update` | PASS |
| 14 | Deleting the last exit reopens with the right quantity; fill `Delete` holds before values | Domain `Deleting_the_last_exit_reopens_a_closed_trade`; `TradeRequestTests.Deleting_the_last_exit_reopens_the_trade`; `TradeLifecycleTests.Deleting_the_last_exit_reopens_the_trade_and_audits_the_fill_delete_with_its_values` | PASS |
| 15 | Fill edit that would oversell refused, stored fills unchanged | Domain `An_edit_that_would_oversell_is_refused_and_the_fill_is_unchanged` | PASS |
| 16 | Another user or an admin: not in list, every by-id request not found, nothing changed or audited; can't create in A's portfolio | `TradeOwnershipTests` (3 tests, user and admin); `TradeLifecycleTests.Another_user_or_an_admin_cant_reach_a_trade_and_nothing_is_changed_or_audited` | PASS |
| 17 | Hide $: quantities, fees, P&L $, risk $ null in every DTO; page shows "Hidden" and no number in the markup | `TradeRequestTests.Hidden_amounts_are_null_in_every_dto_and_an_edit_without_them_keeps_the_stored_values`; bUnit `With_hiding_on_the_list_says_hidden_and_the_amount_is_not_in_the_markup`, `With_hiding_on_the_trade_page_says_hidden_and_the_quantities_are_not_in_the_markup`; E2E flow written, not run | PASS |
| 18 | Hidden price-only edit keeps quantity and fees, audit has only the price; hidden 50% exit stores the right quantity | `TradeLifecycleTests.Editing_only_the_price_of_a_fill_keeps_quantity_and_fees_and_audits_only_the_price`; `TradeRequestTests.With_hiding_on_an_exit_of_half_the_position_stores_the_right_quantity_without_showing_it`; bUnit `Editing_a_fill_while_hidden_shows_hidden_fields_and_keeps_the_stored_quantity_and_fees` | PASS |
| 19 | Admin audit view redacts fill `Quantity` and `Fees` while the owner hides amounts | `TradeLifecycleTests.The_admin_audit_viewer_redacts_fill_quantity_and_fees_while_the_owner_hides_amounts`; Domain `Quantity_and_fees_are_money_fields_and_the_version_is_not_audited` | PASS |
| 20 | Delete is soft with children kept and a `Delete` row; Show deleted and Restore with a `Restore` row | `TradeLifecycleTests.Delete_and_restore_are_soft_and_audited_and_the_portfolio_rules_hold` (checks EF's command log for no SQL `DELETE`); `TradeRequestTests.Delete_and_restore_a_trade_and_restore_waits_for_its_portfolio`; E2E flow written, not run | PASS |
| 21 | Currency change refused with any trade; portfolio delete refused with an active trade | `TradeRequestTests.A_portfolio_with_trades_keeps_its_currency_and_cant_be_deleted_while_a_trade_is_active`; `TradeLifecycleTests.Delete_and_restore_are_soft_...` | PASS |
| 22 | Second tab refused with "changed somewhere else" for details, fill, stop or targets | `TradeRequestTests.A_second_tab_is_refused_for_every_kind_of_change` (4 cases), `A_stale_version_is_refused_as_changed_somewhere_else`; `TradeLifecycleTests.Two_tabs_saving_the_same_version_the_second_is_refused`, `A_child_change_between_load_and_save_is_caught_by_the_trade_row_version` | PASS |
| 23 | Failure later in the save rolls back the change and every audit row | `TradeLifecycleTests.A_failure_later_in_the_same_save_rolls_back_the_trade_its_children_and_their_audit_rows` | PASS |
| 24 | "Trades" in the nav for signed-in users; anonymous `/trades` and `/trades/{id}` go to login | bUnit `NavMenuTests` (link after Portfolios, absent for anonymous); smoke run (302 to login for both); E2E `Anonymous_visitors_opening_trades_are_sent_to_sign_in` written, not run | PASS |
| 25 | Build with `-warnaserror` and tests pass, architecture tests pass, no secret committed | Table above; `TradeSchemaTests` (tables, indexes, 10 constraints) and `PortfolioSchemaTests.The_model_matches_the_migrations`; diff scanned for keys and passwords, none found | PASS (E2E not run here) |

## CLAUDE.md rules

| Rule | Check | Result |
|---|---|---|
| Audit every create, update and delete | Trade, fill, stop and target changes each write rows in one correlation; soft delete and restore map to `Delete` and `Restore` | PASS |
| Hide $ enforced server-side | `TradeMapper` nulls quantities, fees and $ figures; edits with null quantity or fees keep the stored values; the oversell message leaves out the share count | PASS |
| Ownership checks in Application | Every handler loads by owner id from `ICurrentUser`; create checks the portfolio belongs to the caller | PASS |
| Dependency rule | Architecture.Tests 8 passed (symbol check rewritten without a regex to keep Domain on base-library references) | PASS |
| Decimal money | `numeric` columns and `decimal` throughout; fees checked against the portfolio currency's minor units | PASS |
| Soft delete | Global query filter; `IgnoreQueryFilters` only for "Show deleted" and the portfolio rules | PASS |
| Never edit merged migrations | Only `AddStockTrades` added; earlier migrations untouched | PASS |
| No secrets in repo | None in the diff | PASS |

## Deviations from the plan (accepted)

- Commands carry `TradeStyle? Style`, where null means automatic on create and "keep" on edit; the UI offers "Automatic". While a trade is open, the automatic style is Day.
- `OpenedAtUtc` and `ClosedAtUtc` are stored (derived from the fills) so the list can filter and sort on them; `TradeListFilter` takes `DateTimeOffset` bounds.
- `TradeStop` has a `Sequence` column so history order doesn't depend on timestamps; correcting the initial stop keeps its original time.
- Child foreign keys are `NO ACTION` with EF client cascade instead of `RESTRICT`; same effect for soft-deleted trades.
- Fees are capped at 1,000,000,000; exit % allows 2 decimals.
- A stop or target needs a reference entry (the planned entry or the first fill). Changing the planned entry re-checks the stop and target sides; editing fills doesn't.
- Direction can't be changed after create.
- Creating a trade in someone else's portfolio is a business-rule error ("Choose one of your portfolios.") rather than not found.
- Restoring a trade whose portfolio is deleted is refused until the portfolio is restored.
- Audit JSON writes enums by name, and the audit viewer's entity-type filter lists every audited type.
- The trade page uses tabs (Fills, Stop history, Targets, Details) with all panels rendered.
- `TestHost` clears Npgsql pools on dispose, because the larger suite hit Postgres's connection limit.
- The E2E flow for an admin lowering the target count wasn't written; criteria 2 and 3 are covered by bUnit and Application tests.

## Defects

None open.
