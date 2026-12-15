# Fix D1: Close as expired after a fill dated after 4:00 PM New York

## Goal
An option owner whose trade has a fill dated after 4:00 PM New York on the expiration date (allowed today, since fills are accepted until midnight New York) can use "Close as expired" instead of getting a misleading sequence or oversell error. The expiry fill is dated at the later of 4:00 PM New York on the expiration date and the last existing fill's time. Close as expired is still refused before the expiration date (QA defect D1 in `docs/qa/options.md`).

## Acceptance criteria
1. Given a long AAPL 200 call expiring 2027-01-15 with no fills after 4:00 PM New York on that date, when the owner closes it as expired, then the expiry fill is dated exactly 2027-01-15 16:00 New York (21:00 UTC), as today. (Domain.Tests, existing tests stay green)
2. Late first buy: given that call with its only fill a buy of 1 contract at 5.00 dated 2027-01-15 17:00 New York, when the owner closes it as expired on or after 2027-01-15, then one sell of 1 contract at 0.00, fees 0, reason Expired, dated 2027-01-15 17:00 New York, is added. The trade is Closed with net P&L -500 (multiplier 100), and the expiry fill is the last fill in `Trade.Fills`. (Domain.Tests)
3. Late scale-in: given that call bought 1 contract at 5.00 on 2027-01-14 10:00 New York and 1 more at 4.00 on 2027-01-15 17:30 New York, when the owner closes it as expired, then one sell of 2 contracts at 0.00 dated 2027-01-15 17:30 New York closes the trade; no oversell error. (Domain.Tests)
4. Late partial exit: given 2 contracts bought before 4:00 PM and 1 sold at 18:00 New York on the expiration date, when closed as expired, then the expiry fill sells the remaining 1 contract at 18:00 New York. (Domain.Tests)
5. Tie on time: when the expiry fill has the same timestamp as the last fill, it still replays after it (ordered by `Sequence`) and the trade closes. Covered by criteria 2 to 4. (Domain.Tests)
6. Before the expiration date: given an open option expiring 2027-01-15, when Close as expired is used at 2027-01-14 23:59 New York (2027-01-15 04:59 UTC), then it's refused with "This option hasn't expired yet." and nothing changes. (Domain.Tests, Application.Tests)
7. Through the command: given criterion 3's trade owned by the current user, when `CloseAsExpiredCommand` runs, then it succeeds, the detail DTO shows Closed with `CanCloseAsExpired = false`, and the Expired fill's time is 17:30 New York. (Application.Tests)
8. Audit: closing criterion 2's trade as expired writes one fill `Create` row (with the 17:00 New York time) and one trade `Update` row, sharing one correlation id, in the same transaction. (Infrastructure.Tests)
9. The Close as expired tooltip and confirmation text on `/trades/{id}` say the open contracts close at 0.00 at 4:00 PM New York on the expiration date, or at the last fill's time if later. (Web.Tests)
10. `dotnet build -warnaserror` and `dotnet test` pass. (all projects)

## Project rules that apply
- **Audit trail:** no interceptor change. The expiry fill `Create` and trade `Update` (status, closed time, maybe style) rows are written as today; criterion 8 checks them.
- **Hide $:** no new DTO fields. Quantity and fees stay `[Money]` and null while hidden. The new tooltip and confirmation text must not include contract counts.
- **Ownership:** unchanged. `CloseAsExpiredCommand` already loads the trade through the owner-scoped repository. No new command.
- **Decimal money:** price and fees stay `decimal` 0m.
- **Soft delete:** unchanged (`EnsureNotDeleted` stays first).
- **Migrations:** none.

## Design
- **Domain** `src/TradeJournal.Domain/Trades/Trade.cs`, `CloseAsExpired`: compute `executedAt = max(contract.Expiration.MarketCloseUtc, latest ExecutedAtUtc in _fills)` and pass it to `Append` in place of `MarketCloseUtc`. Keep the existing checks in order (option, Open, `MarketDate(now) >= expiration`). Update the XML doc comment. The replay's "no fill at or after `EndUtc`" check still holds, because every existing fill is already before `EndUtc`.
- **Optional:** add a helper such as `OptionExpiration.ExpiryFillTimeUtc(DateTimeOffset? lastFillUtc)` in `OptionValues.cs` if that reads more clearly. Either way, `MarketCloseUtc` stays as it is.
- **Application** `src/TradeJournal.Application/Trades/TradeOptionCommands.cs`: update the doc comment only.
- **Web** `src/TradeJournal.Web/Components/Pages/Trades/TradeDetail.razor` (tooltip near line 93, confirmation near line 448): reword as in criterion 9. MudBlazor components stay the same.
- **Tests:**
  - `tests/TradeJournal.Domain.Tests/OptionFillTests.cs`: criteria 1 to 6.
  - `tests/TradeJournal.Application.Tests/OptionFillCommandTests.cs`: criteria 6 and 7.
  - `tests/TradeJournal.Infrastructure.Tests/OptionLifecycleTests.cs`: criterion 8.
  - `tests/TradeJournal.Web.Tests/OptionPagesTests.cs`: criterion 9.
- No new entities, DTOs, pages or migration.

## Out of scope
- Refusing fills dated after 4:00 PM, or changing the midnight New York fill cutoff.
- Per-product close times (for example 4:15 PM for ETF options).
- Changing the "Expired fill must be last" replay rule, or how a later edit that moves a fill past the expiry fill is handled (it stays refused by the replay).
- Rewording the generic sequence and oversell messages.
- Closing as expired on the expiration date before 4:00 PM New York: the existing behaviour stays.
- Rewriting expiry fills already stored.

## Assumptions
- "Last fill's time" means the latest `ExecutedAtUtc` among the trade's current fills, not the latest fill entered.
- When the times are equal, the expiry fill uses the same timestamp and orders after the last fill by `Sequence`. No extra tick is added.
- `ClosedAt` and holding time follow the expiry fill's time, so they move later for these trades. The New York date doesn't change, so the Day or Swing style is unaffected.
- E2E isn't needed for this low-severity edge case. Domain, Application, Infrastructure and bUnit tests cover it.
