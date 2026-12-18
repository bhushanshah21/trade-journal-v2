# QA report: journal

- Branch: `feature/journal` (16 developer commits on `main` 2292121), checked against `docs/plans/journal.md` and CLAUDE.md
- Date: 2026-12-18
- **Overall result: PASS. The browser (E2E) suite was not run here; it runs in GitHub CI.**

All 27 acceptance criteria are covered by passing Domain, Application, Infrastructure (Testcontainers Postgres) and bUnit tests. The app was also started against an empty Postgres 17 database to check the migration and the anonymous responses. This environment has no Playwright browsers, so no E2E test ran here, old or new. The E2E project builds with `-warnaserror`.

The review found three test-only defects and no defect in application code. QA fixed all three in tests (D1 to D3 below). A fourth (D4) is an older options test that failed once and couldn't be reproduced:

- D1: one of the six new Playwright flows would fail in CI. It clicks the "Journal" nav link with an exact role locator, but on `/stats` the filter bar also has a link named "Journal", so Playwright refuses the ambiguous locator.
- D2: a hidden-$ markup check in the E2E flows could fail at random because GUIDs in the page source can contain the hidden number.
- D3: one bUnit test failed once in 11 runs because of a render race.

The E2E fixes compile but couldn't be run here, so the first CI run is their real check.

QA also added 16 tests:

- edge cases for the stats calculator
- a reflection-based hide-$ guard over every number in the stats and journal DTOs
- anonymous redirect and 401 checks through the real app pipeline
- a check that pins the nav markup the E2E locator now relies on

## Build and tests

| Step | Result |
|---|---|
| `dotnet build TradeJournal.slnx -warnaserror --no-incremental` | ok, 0 warnings, 0 errors (before and after the QA test changes) |
| Domain.Tests | 319 passed, 0 failed (315 from the developer, 4 added by QA) |
| Application.Tests | 228 passed, 0 failed (225 + 3 QA) |
| Architecture.Tests | 8 passed, 0 failed |
| Web.Tests (bUnit and endpoint) | 110 passed, 0 failed (102 + 8 QA). Before the D3 fix, 1 of 11 full runs failed on D3. After the fix, D3 never failed again in about 90 more full runs. One of those runs failed once on a different, older test (D4). |
| Infrastructure.Tests (Testcontainers) | 160 passed, 0 failed. The 5,000-trade stats query took 435 ms. |
| E2E (Playwright) | Not run here (no browsers in this container; they weren't installed). Builds with `-warnaserror`. 28 flows: 22 on `main` plus 6 new. |
| **Total run** | **825 passed, 0 failed** (main had 604 non-E2E tests) |

Each test project was run on its own (`dotnet test tests/<project> --no-build`).

**Smoke run.** A throwaway Postgres 17 container was used, with `Database__MigrateOnStartup=true`. The app applied all five migrations, ending with `20261218171453_AddJournal`. The database then had:

- `trade_labels`, `trade_label_links`, `trade_screenshots` and `trade_screenshot_contents`
- `ux_trade_labels_owner_kind_name`, `ux_trade_label_links_trade_id_label_id`, `ix_trade_label_links_label_id`, `ix_trade_screenshots_trade_id_sequence`
- `ix_trades_owner_user_id_opened_at_utc`, `ix_trades_owner_user_id_closed_at_utc` and the expression index `ix_trades_owner_user_id_upper_setup`
- the two check constraints on `trade_screenshots`

The FKs to `users` and `trade_labels` are RESTRICT (`r`), and the FKs to `trades` are NO ACTION (`a`). Anonymous `GET /journal`, `/stats` and `/journal/labels` returned 302 to `/account/login?ReturnUrl=...`. An anonymous `GET /trades/{guid}/screenshots/{guid}` returned 401 with no redirect. The container and the app were stopped afterwards, and no credentials were written to the repo.

## Acceptance criteria

| # | Criterion | Evidence | Result |
|---|---|---|---|
| 1 | New tags Breakout, Earnings and mistake Moved stop create 3 labels; trade shows them; Create rows for each label and link plus trade Update, one correlation id, user as owner | Infra `JournalAuditTests.Adding_new_tags_and_a_mistake_audits_each_label_each_link_and_the_trade_in_one_request`; App `LabelCommandTests.New_names_create_labels_saved_with_the_trade_in_one_save`; Domain `LabelTests.Setting_labels_adds_links_for_the_trade_and_its_owner`; bUnit `TradeJournalSectionsTests.Saving_new_tags_and_a_mistake_creates_the_labels_and_shows_them_on_the_trade`, `The_new_trade_form_saves_its_tags_and_mistakes`; E2E flow 1 (written, not run) | PASS |
| 2 | "breakout " reuses the existing tag | App `An_existing_name_is_reused_ignoring_case_and_spaces`; Domain `Breakout_and_breakout_are_the_same_label_name`; Infra `Labels_are_stored_listed_with_counts_and_found_by_normalized_name_for_their_owner_only`, `JournalLabelFlowTests`; bUnit `Typing_an_existing_name_with_other_case_and_spaces_uses_the_existing_tag` | PASS |
| 3 | Empty, more than 40 characters, control characters, or more than 20 labels: refused with a message, nothing saved or audited | Domain `LabelTests` (name bounds, 20-limit); App `Bad_names_and_more_than_20_labels_are_refused_and_nothing_is_saved` (zero saves), `Twenty_labels_are_accepted_and_repeated_names_count_once`; Infra `JournalSchemaTests.Constraints_reject_bad_rows_at_the_database`; bUnit `A_name_that_is_too_long_is_refused_with_a_message_and_nothing_is_saved` | PASS |
| 4 | Rename shows on all 3 trades; one Update row with old and new name; a taken name of the same kind is refused | App `Renaming_shows_on_every_trade_and_a_taken_name_is_refused`; Infra `Renaming_writes_one_update_with_both_names_and_deleting_writes_a_delete_for_each_link_and_the_label`, `A_name_taken_for_that_kind_is_refused_by_the_database_with_a_plain_message`; bUnit `Renaming_a_tag_changes_it_everywhere_and_a_taken_name_is_refused` | PASS |
| 5 | Delete after confirmation: trades lose it; Delete rows for 3 links and the label | Infra same test as 4, `Removing_a_label_removes_its_links_from_every_trade_including_deleted_ones`; App `Deleting_a_label_removes_it_from_every_trade_and_the_list_counts_active_trades`; bUnit `Deleting_a_tag_confirms_with_its_trade_count_and_removes_it_from_every_trade` | PASS |
| 6 | 2 MB PNG with caption appears, bytes match, Create row has format, size, hash, caption and no image data | Infra `Screenshot_changes_are_audited_with_metadata_only_and_the_admin_sees_no_image_data` (2 MB), `JournalScreenshotFlowTests`, `A_trade_loads_with_its_label_links_and_screenshot_metadata_but_never_the_bytes`; App `A_png_with_a_caption_is_stored_byte_for_byte_and_listed_on_the_trade`; bUnit `Uploading_a_png_with_a_caption_stores_it_and_shows_it`; E2E flow 2 | PASS |
| 7 | GIF, SVG or text named chart.png, 6 MB JPEG, 11th file: refused with a plain message, nothing stored | Domain `Gif_svg_text_and_empty_input_are_not_screenshots`, `A_screenshot_is_1_byte_to_5_MB`, `A_trade_can_have_up_to_10_screenshots`; App `Files_that_arent_png_jpeg_or_webp_are_refused_and_nothing_is_stored`, `A_file_over_5_mb_is_refused_without_reading_past_5_mb_plus_1_byte`, `An_eleventh_screenshot_is_refused_before_its_bytes_are_read`; Infra check constraints; bUnit `A_file_that_is_not_a_png_jpeg_or_webp_or_is_too_big_is_refused_and_nothing_is_stored` | PASS |
| 8 | Caption edit, move up, delete apply; deleted bytes gone; each audited | Domain move, remove and caption tests; App `Captions_order_and_deletes_apply_and_a_deleted_screenshots_bytes_are_gone`; Infra `Deleting_a_screenshot_deletes_its_bytes`, audit test as 6 (caption Update, two sequence Updates on move, Delete + trade Update); bUnit `A_caption_can_be_edited_a_screenshot_moved_up_and_one_deleted`; E2E flow 2 | PASS |
| 9 | User B or Admin: list, filter by id, open, commands, screenshot request: not found or empty, nothing changes; anonymous screenshot 401 | App `Another_user_cant_reach_a_users_labels_or_label_their_trades`, `Another_user_cant_read_or_change_a_users_screenshots`, `Another_users_trades_never_reach_the_journal_or_stats` (user and admin each), `Another_users_label_id_in_the_filter_matches_nothing`; Infra filter and screenshot flow tests; endpoint `ScreenshotEndpointTests.Another_user_gets_404_...`, `An_anonymous_request_gets_401_not_a_login_redirect`; **QA:** `JournalAnonymousQaTests.Anonymous_screenshot_requests_get_401_and_no_redirect` (also upper case and trailing slash); E2E flow 5 | PASS |
| 10 | Detected content type, `nosniff`, `private, no-store`, file name not the uploaded one | `ScreenshotEndpointTests.The_owner_gets_the_image_with_its_type_a_fixed_name_and_no_caching_or_sniffing` (`screenshot.png` / `screenshot.jpg`, inline) | PASS |
| 11 | Combined filters on /trades, /journal, /stats; "ORB" = "orb "; two tags AND; filter in URL survives reload and view switch | Infra `JournalFilterRepositoryTests.Each_stored_filter_field_matches_alone_and_combined`; App `JournalFilterTests` (setup, AND labels, outcome, has stop, sorts); bUnit `The_query_string_writes_and_reads_every_field`, `The_grid_reads_the_filter_from_the_url_and_two_tags_match_only_trades_having_both`, `Changing_a_filter_writes_it_to_the_url_and_the_view_links_carry_it`, `Going_back_to_an_earlier_url_applies_its_filter`, `The_journal_reads_its_filter_from_the_url`, `The_stats_filter_comes_from_the_url`; E2E flow 1 | PASS (see open item 1) |
| 12 | Close-date range matches the close day in the user's time zone; open and planned never match | Infra `Date_ranges_match_the_open_date_or_the_close_date_and_close_sorts_put_unclosed_trades_last`; App `The_close_date_basis_matches_close_times_and_never_open_or_planned_trades`; bUnit `A_close_date_range_matches_the_close_day_and_leaves_out_open_and_planned_trades` | PASS |
| 13 | +200, +100, 0, −50, −150: wins 2, losses 2, breakevens 1, win rate 40.00%, net 100, profit factor 1.50 | Domain `Criterion_13_...`; App `The_headline_stats_match_the_worked_example`; bUnit `Criteria_13_and_14_the_headline_figures_for_five_closed_trades`; E2E flow 3 (its own 3-trade example) | PASS |
| 14 | Average R 0.20, median 0, total 1.0, expectancy 0.20, win streak 2, loss streak 2, drawdown 2.0 R | Domain `Criterion_14_r_figures_streaks_and_drawdown`, `The_median_of_an_even_count_is_the_mean_of_the_middle_two`; App and bUnit as 13 | PASS |
| 15 | R of −2.5, −2, −1, −0.3, 0, 1, 2.9, 3 give buckets 1, 1, 2, 1, 1, 1, 1 | Domain `Criterion_15_r_buckets_include_their_lower_edge`; bUnit `Criterion_15_the_r_distribution_buckets` | PASS |
| 16 | No-stop trade counts in trades, win rate, P&L but no R figure; page says how many | Domain `Criterion_16_...`; bUnit `Criteria_16_and_17_trades_without_a_stop_and_open_and_planned_trades_are_counted_and_named` | PASS |
| 17 | Open and planned trades never counted; page says how many open trades were left out | Domain `Criterion_17_open_planned_and_deleted_trades_never_count`; App `Open_planned_and_deleted_trades_are_left_out_and_the_filter_applies`; bUnit as 16; E2E flow 3 | PASS |
| 18 | USD and EUR: net P&L, fees and profit factor per currency; account % per portfolio; win rate and R combine | Domain `Criterion_18_...`; bUnit `Criterion_18_money_and_profit_factor_show_per_currency_and_account_percent_per_portfolio`; **QA:** `JournalHiddenAmountsQaTests` (USD + EUR, two portfolios) | PASS |
| 19 | A trade tagged Breakout and Earnings counts once under each; month and weekday use the user's time zone | Domain `Criterion_19_...`, `Month_and_weekday_use_the_users_time_zone_across_a_daylight_saving_change`; App `Month_breakdowns_use_the_users_time_zone_and_an_unknown_one_falls_back_to_utc`; bUnit `Criterion_19_a_trade_with_two_tags_counts_once_under_each` | PASS |
| 20 | Hide $: every money field null in DTOs and "Hidden" on /stats, /journal, /trades, home; source has none of the numbers; counts, win rate, profit factor, %, R, R curve still show | App `Hidden_amounts_null_every_dollar_figure_and_keep_the_rest`, `Journal_cards_show_labels_..._hide_dollars_when_asked`; bUnit `Criterion_20_with_amounts_hidden_money_says_hidden_and_the_page_has_none_of_the_amounts`, `With_amounts_hidden_cards_say_hidden_and_the_page_has_no_dollar_amounts`, `With_amounts_hidden_the_home_page_says_hidden`, existing /trades hidden tests; **QA:** `JournalHiddenAmountsQaTests` walks every decimal in `JournalStatsDto`, `JournalCardDto` and the grid rows (two currencies, fees, breakdowns, curves). Only counts, %, R and ratios are left, and the same walk finds the money figures when hiding is off. E2E flow 4 | PASS |
| 21 | Hide $: no image request until Show; Show loads that one only | App `Screenshots_are_deferred_while_amounts_are_hidden`; bUnit `With_amounts_hidden_no_image_is_requested_until_show_is_pressed_on_that_one`, `With_amounts_hidden_the_first_screenshot_waits_for_show`, `With_amounts_shown_images_load_with_the_page`; E2E flow 4 (counts image requests) | PASS |
| 22 | Admin audit view of label and screenshot rows: names and metadata only, no image data, money redaction unchanged | Infra `Screenshot_changes_are_audited_with_metadata_only_and_the_admin_sees_no_image_data`, `The_audit_viewer_lists_the_journal_entity_types_before_any_row_exists`; the existing redaction tests on `main` still pass | PASS |
| 23 | Two tabs: second label or screenshot change refused with "changed somewhere else" | App `A_stale_version_is_refused_and_nothing_is_saved`, `A_stale_version_is_refused_for_every_screenshot_change`; Infra `Two_tabs_changing_labels_or_screenshots_on_the_same_version_the_second_is_refused`, `A_label_or_screenshot_change_between_load_and_save_is_caught_by_the_trade_row_version`; bUnit `A_change_made_in_another_tab_refuses_the_save_and_reloads_the_trade` | PASS |
| 24 | A later failure in the same save rolls back the change, the bytes and the audit rows | Infra `A_failure_later_in_the_same_save_rolls_back_labels_screenshots_bytes_and_their_audit_rows` | PASS |
| 25 | 5,000 closed trades with 4 fills each: /stats under 2 s | Infra `Stats_for_5000_closed_trades_with_4_fills_each_load_in_under_2_seconds`: 435 ms through the whole query pipeline (repository, calculator, mapper) | PASS |
| 26 | Nav has Journal and Stats; home shows this month's stats; anonymous /journal, /stats, /journal/labels go to login | bUnit `Journal_and_stats_follow_trades_for_signed_in_users`, `The_home_page_shows_this_months_headline_stats_and_links`; **QA:** `JournalAnonymousQaTests.Anonymous_visitors_to_the_journal_pages_are_sent_to_login` (real pipeline, 302 to `/account/login`), `NavMenuQaTests`; smoke run; E2E flows 1, 3, 6 | PASS |
| 27 | `-warnaserror` build and `dotnet test` pass, architecture tests pass, no secret committed | Table above; Architecture.Tests 8 passed; diff scanned for keys, passwords and connection strings (only the placeholder `Password=unused` in `EndpointFactory`) | PASS (E2E not run here) |

## CLAUDE.md rules

| Rule | Check | Result |
|---|---|---|
| Audit every create, update and delete | `TradeLabel`, `TradeLabelLink` and `TradeScreenshot` are `IAuditable` and go through the existing interceptor in the trade's transaction. Rename writes one Update. Label delete writes a Delete per link and one for the label. `TradeScreenshotContent` isn't auditable, and no audit JSON holds bytes (rows stay under 4 KB with a 2 MB upload). A rollback leaves no audit rows (criteria 1, 4 to 6, 8, 24). | PASS |
| Hide $ enforced server-side | `JournalStatsMapper` and `TradeMapper` are the only builders of the new DTOs. With hiding on, every money figure is null or empty, which the QA reflection walk confirms. Breakdown tables drop the $ column. Journal cards null P&L $. Screenshot images aren't rendered until Show. The markup tests strip GUIDs before looking for hidden numbers. Profit factor and account % stay visible, as the plan decides. | PASS |
| Ownership checks in Application | Every new repository read takes the owner id from `ICurrentUser`. Label ids of another user in a filter match nothing. Screenshot reads check the trade's owner and then the content's owner. Admins get not found too. | PASS |
| Dependency rule | Architecture.Tests 8 passed. Domain/Journal and Application/Journal use only the base library and FluentValidation. | PASS |
| Decimal money | All money in Domain, Application and DTOs is `decimal`. A QA test sums 50 trades at the domain maximums (1,000,000,000 shares at 10,000,000, fees 1,000,000,000) without overflow. `MudChart` takes `double`, so values are converted for drawing only. | PASS |
| Soft delete | Trades stay soft-deleted, and stats and labels count only active trades. Labels are hard-deleted, as the plan decides, with each removal audited. | PASS |
| Never edit merged migrations | Only `AddJournal` and the snapshot were added or changed | PASS |
| No secrets in repo | None in the diff. The smoke run used a random password in an environment variable only. | PASS |

## Developer deviations

| # | Deviation | Verdict |
|---|---|---|
| 1 | FKs to `trades` are NO ACTION with EF `ClientCascade` instead of RESTRICT | Acceptable. Trades are only soft-deleted, so the FK never fires on a normal path. NO ACTION and RESTRICT both refuse a delete that would orphan a row; they differ only in when the check runs within a statement. The label and user FKs are RESTRICT, as planned (checked in the smoke database). |
| 2 | No separate `trade_label_links(trade_id)` index | Acceptable. The unique `(trade_id, label_id)` index leads with `trade_id` and serves the same lookups. |
| 3 | Screenshot metadata and URLs are in the DTOs while hide-$ is on; images load only on Show | Acceptable. DTOs stay on the server under interactive server rendering. With hiding on, the rendered markup has no `<img>` or URL until Show (bUnit and E2E flow 4 check for image requests). |
| 4 | The endpoint returns 403 for a locked account; 401 only for anonymous screenshot paths | Acceptable. The plan asks for 401 for anonymous requests, and every other anonymous path still redirects to login (`Other_pages_still_redirect_anonymous_users_to_login`). |
| 5 | A breakeven ends both win and loss streaks | Acceptable. The plan doesn't define it, criterion 14's example still gives 2 and 2, and it's pinned by QA `A_breakeven_ends_both_streaks`. |
| 6 | Grid sort isn't stored in the URL | Acceptable. Criterion 11 requires the filter in the URL, not the sort. |
| 7 | The portfolio filter lists active portfolios only | Acceptable. The trades of deleted portfolios can't be filtered by their portfolio, but still show unfiltered. |
| 8 | Date basis default per page (`dates=` overrides) | Acceptable, as the plan decides. See open item 1 for a side effect worth a product decision. |
| 9 | Tag and mistake ids, not names, in the URL | Acceptable. Ids survive a rename. Another user's id matches nothing. |
| 10 | No-stop R shows "—" on cards | Acceptable. The stats page names the no-stop count, and the grid keeps "No stop". |
| 11 | One caption applies to every file in a multi-file upload | Acceptable, and the caption can be edited per screenshot afterwards. |
| 12 | The multi-currency profit factor tile lists each currency | Acceptable. It matches "Profit factor is shown per currency". |

## Defects

D1 to D3 are test-only and fixed by QA. D4 is an older test that failed once and is left open. None is in application code.

1. **D1 (Medium, test-only, fixed by QA; not run here): E2E flow 1 would fail in CI with a strict-mode violation.**
   - Steps: run `JournalFlowTests.Tag_a_trade_and_add_a_mistake_then_filter_by_the_tag_and_keep_the_filter_on_the_journal_and_stats`. At its last step it is on `/stats` and calls `page.GetByRole(AriaRole.Link, new() { Name = "Journal", Exact = true }).ClickAsync()`.
   - Expected: the nav menu's Journal link is clicked.
   - Actual (from the markup): `/stats` has two links named exactly "Journal". One is the nav link `a[href='/journal']`. The other is the filter bar's "Same filter in: Journal" button, a `MudButton` with an `Href`, which renders an enabled `<a>` (bUnit `StatsPagesTests` reads its `href` on `/stats`). Playwright refuses an action on a locator that matches two elements.
   - Fix: `JournalSteps.NavLink(page, name)` scopes the locator to `.mud-navmenu`. The "Stats" click in flow 3 uses it too, for consistency. `NavMenuQaTests` pins the markup it relies on: one Journal link and one Stats link inside `.mud-navmenu`.
2. **D2 (Low, test-only, fixed by QA; not run here): the E2E hide-$ flow could fail at random.** `With_hide_dollar_amounts_on_the_stats_say_hidden_and_screenshots_wait_for_show` checked that the page source of `/stats` and `/` doesn't contain `6170`. That number is made only of hex digits, so it can turn up inside any of the random GUIDs in the page (MudBlazor ids, trade ids). This is the same weakness as D2 in the options report. The check now strips GUIDs first (`JournalSteps.WithoutGuids`), like the option flow.
3. **D3 (Low, test-only, fixed by QA): `JournalFilterTests.Changing_a_filter_writes_it_to_the_url_and_the_view_links_carry_it` failed once in 11 full Web runs.**
   - Actual: `Expected ... href to be "/journal?symbol=MSFT" ..., but "/journal"`.
   - Cause: the symbol box answers on a debounce timer. The grid can show its new rows before the filter bar re-renders with the new filter, and the test checked the view links right after waiting only for the rows.
   - Fix: the view-link checks are now inside `WaitForAssertion`. Afterwards, 25 full Web runs in a row passed.

4. **D4 (Low, test reliability, not fixed, cause not found): `OptionHiddenAmountsQaTests.Criterion_12_with_hiding_on_the_list_hides_an_options_multiplied_pnl_and_the_markup_has_no_hidden_number` failed once.**
   - What happened: it failed once in a batch of 25 full Web runs, 1.4 s into the run. The log kept only the test name, not the assertion message.
   - Could not reproduce: it then passed 40 times run alone, 30 times in full runs, and 24 times in full runs with two suites at once to add CPU load.
   - Not changed by this branch: options QA added this test on `main`, and this branch doesn't touch it. But the page it renders, `/trades`, now has the journal filter bar, which adds about 25 MudBlazor ids and more loading when the page opens.
   - Ruled out: random ids. The ids are 8 random letters and digits, and only `4817` is short enough to turn up inside one. The odds of that are about 1 in 10,000 per run, far too low for what was seen.
   - Most likely cause: the first `WaitForAssertion` uses bUnit's default 1 s timeout, which can run out while the suite is still starting up (JIT, parallel classes).
   - Not a product defect as far as the evidence shows. Watch it in CI. If it recurs, give its first wait an explicit timeout and keep the failure message.

## Open items for the product owner

1. **A date range changes meaning when you switch views.** The grid and the journal filter dates by open date by default, and the stats page by close date. `dates=` is written to the URL only when the user presses the Opened or Closed toggle. So a range set on `/trades` and carried to `/stats` with "Same filter in: Stats" matches close dates there, and the counts can differ. The UI does label it ("Closed between"). This follows the plan's per-page defaults, but if "same filter" should mean the same trades, write `dates=` whenever a range is set.
2. **A stale tab can bring back a deleted label.** The plan's Risks section says that saving a deleted label from a stale tab "is refused as 'That tag no longer exists.'". The planned command is name-based find-or-create (`SetTradeLabelsCommand(TradeId, TagNames, ...)`), so the stale tab silently creates the label again. Deleting a label doesn't bump the trade version, so the version check doesn't catch it. No criterion covers this. Decide whether that's acceptable or whether the delete should bump the affected trades' versions.
3. **Unsaved picker edits are lost on reload (minor UX).** After any screenshot change, the trade page reloads the trade and resets the tag and mistake pickers to the saved values. Unsaved picker edits are lost, as unsaved edits in the other sections already are today.
4. **Ratios stay visible while hidden (as planned).** Profit factor and account % show while amounts are hidden. The plan's Risks already notes that, with win rate and a known average, they narrow down the hidden dollar figures.

## QA commits

- Tests: `JournalStatsQaTests` (Domain, 4), `JournalHiddenAmountsQaTests` (Application, 3), `JournalAnonymousQaTests` (Web endpoint, 7), `NavMenuQaTests` (bUnit, 1), the D3 wait in `JournalFilterTests`, and the D1 and D2 fixes in `tests/TradeJournal.E2E/JournalFlowTests.cs`.
- This report.
