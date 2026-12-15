# Build: 001-options-expiry-late-fill

## Round 1

### Commits (branch `factory/001-options-expiry-late-fill`)
- `6506cee` Date the Close as expired fill at the later of 4:00 PM New York and the last fill (D1)
- `4961614` Test Close as expired after a late fill in the domain (D1 criteria 1-6)
- `7c941da` Test Close as expired after a late scale-in through the command (D1 criteria 6, 7)
- `7b9ef8c` Test the audit rows of Close as expired after a late fill (D1 criterion 8)
- `0fa4f18` Test the Close as expired tooltip and confirmation wording (D1 criterion 9)

### Changes
- `src/TradeJournal.Domain/Trades/OptionValues.cs`: new `OptionExpiration.ExpiryFillTimeUtc(DateTimeOffset? lastFillUtc)`, which returns the later of `MarketCloseUtc` and the last fill's time. `MarketCloseUtc` is unchanged.
- `src/TradeJournal.Domain/Trades/Trade.cs`, `CloseAsExpired`: the checks keep their order (not deleted, is an option, is Open, `MarketDate(now) >= expiration`). The fill is then dated `ExpiryFillTimeUtc(max ExecutedAtUtc of _fills)`. The XML doc is updated. On a tie, `Append` gives the expiry fill the next `Sequence`, so it replays and lists after the last fill.
- `src/TradeJournal.Application/Trades/TradeOptionCommands.cs`: only the doc comment changed.
- `src/TradeJournal.Web/Components/Pages/Trades/TradeDetail.razor`: the tooltip and the confirmation now add ", or at the last fill's time if later." Neither shows a contract count.
- No migration, DTO, entity or interceptor change.

### Acceptance criteria
1. Without a late fill, the expiry fill is at exactly 16:00 New York. Tests: `OptionFillTests.D1_criterion_1_with_no_fill_after_4pm_the_expiry_fill_is_at_exactly_4pm_new_york`, plus the existing `Criterion_5_close_as_expired_buys_back_the_whole_position_at_zero_at_4pm_new_york` and `Close_as_expired_works_after_the_expiration_date_too` (still green) and `D1_expiry_fill_time_helper_takes_the_later_of_4pm_and_the_last_fill`.
2. Late first buy: one sell of 1 at 0.00, fees 0, reason Expired, dated 17:00 New York. The trade is Closed with net P&L -500, and the expiry fill is last in `Fills`. Test: `OptionFillTests.D1_criterion_2_a_late_first_buy_dates_the_expiry_fill_at_that_buy`, a theory that runs it both on and after the expiration date.
3. Late scale-in: one sell of 2 at 17:30 New York, with no oversell error. Test: `OptionFillTests.D1_criterion_3_a_late_scale_in_is_closed_in_one_expiry_fill_without_an_oversell_error`.
4. Late partial exit: the remaining 1 contract is sold at 18:00 New York. Test: `OptionFillTests.D1_criterion_4_a_late_partial_exit_leaves_the_rest_for_the_expiry_fill_at_its_time`.
5. Tie on time: the expiry fill has a higher `Sequence` and is `Fills[^1]`. This is checked in tests 2 to 4. `D1_criterion_5_the_latest_fill_by_time_sets_the_expiry_time_not_the_latest_entered` also covers the assumption that the latest `ExecutedAtUtc` sets the time, not the latest fill entered.
6. Before the expiration date (04:59 UTC on 2027-01-15), it's refused with "This option hasn't expired yet." and nothing changes. Tests: `OptionFillTests.D1_criterion_6_close_as_expired_at_2359_new_york_the_day_before_is_refused_and_nothing_changes` and `OptionFillCommandTests.D1_criterion_6_close_as_expired_at_2359_new_york_the_day_before_is_refused_and_nothing_is_saved` (no save, same version).
7. Through the command: the trade is Closed, `CanCloseAsExpired = false`, and the Expired fill is at 17:30 New York with 2 contracts. Test: `OptionFillCommandTests.D1_criterion_7_close_as_expired_after_a_late_scale_in_closes_the_trade_at_the_last_fill_time`.
8. Audit: the correlation id has exactly one `TradeFill Create` row and one `Trade Update` row. The fill's after JSON has `ExecutedAtUtc` = 17:00 New York, Reason Expired and Price 0. The trade's after JSON has Closed and `ClosedAtUtc` = 17:00 New York. The stored fill matches, and net P&L is -500. Test: `OptionLifecycleTests.D1_criterion_8_close_as_expired_after_a_late_first_buy_audits_the_fill_at_that_time_and_the_trade_update`, against Testcontainers Postgres. A fixed `IDateTimeProvider` is registered through `TestHost.CreateAsync(configure:)` because the 2027 expiration is still in the future.
9. The tooltip and confirmation wording are checked with hide-$ on: the `MudTooltip.Text` parameter, and the dialog text, which contains no "1 contract". Cancelling leaves the trade Open. Test: `OptionPagesTests.D1_criterion_9_close_as_expired_tooltip_and_confirmation_mention_the_last_fill_time_without_contract_counts`.
10. See below.

### Project rules
- Audit: covered by criterion 8 (fill Create and trade Update, one correlation id, written by the existing interceptor).
- Hide $: no new DTO fields. The new UI text has no contract counts, and criterion 9 runs with hiding on.
- Ownership: unchanged. The command still loads through `TradeLoad.ForUpdateAsync`, and the existing intruder tests still pass.

### Build and tests
- `dotnet build -warnaserror`: 0 warnings, 0 errors.
- `dotnet test` (Docker running): Domain 244, Application 167, Architecture 8, Web 55, Infrastructure 130, E2E 24. 628 passed, 0 failed.
