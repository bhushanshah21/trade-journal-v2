# Plan: options

Status: draft for review. No application code is written until this plan is approved.
Depends on: `foundation`, `portfolios` and `stock-trades` (all merged to `main`). Build this on `feature/options`.

## Goal
Signed-in users record single-leg option trades (one call or one put, bought or sold to open) in their own portfolios, on the same trade model as stocks: plan the trade, open it with a fill, scale in and out, move the stop, set targets, and close it by trading out, letting it expire worthless, or by exercise or assignment. Every figure the stock trade shows (average entry and exit, P&L in $ and %, R, risk %, size %, holding time) works for options, with dollar figures scaled by the contract multiplier. Every change is audited, users only reach their own trades, and "hide dollar amounts" hides contract counts, fees and every $ figure on the server while premiums, strikes, %s and R still show.

## Assumptions and out of scope
Decisions already made: roadmap milestone 4 is "single-leg options on the same trade model"; everything from the stock trades plan still holds (manual entry, scale in and out, the admin target count setting, hide-$ rules, audit rules, ownership, soft delete).

**How options reuse the stock trade design.** One `Trade` aggregate with `Instrument = Option` plus the contract fields. Fills, the fill replay, derived status, exits by %, the stop history, targets, the Day or Swing rule, soft delete, concurrency and the audit interceptor are all reused unchanged except where listed under Domain changes. Prices on fills, stops and targets are the option premium per share, so the existing side rules work as they are: a bought option (Long) wants the premium to rise, a sold option (Short) wants it to fall.

Defaults chosen for this plan (change any of them in review):
- **Contract fields:** underlying symbol (the existing `Symbol` rules), call or put, strike, expiration date and contract multiplier. Shown as one label, for example `AAPL 15 Jan 2027 200 C`. No OCC symbol is stored; it can be derived later if import needs it.
- **Long and short.** Long is "buy to open" and Short is "sell to open", using the existing `TradeDirection`. The UI labels fills Buy to open, Sell to close, Sell to open and Buy to close.
- **Multiplier** is a whole number from 1 to 10,000, default 100. Stocks get a multiplier of 1, so one calculator handles both.
- **Contracts are whole numbers**, 1 to 1,000,000. An exit by % of the open position rounds down to whole contracts, 100% always closes exactly, and an exit that rounds to 0 contracts is refused ("That's less than one contract.").
- **Strike** follows the `Price` rules (greater than 0, at most 10,000,000, up to 4 decimal places). **Premium** follows the `Price` rules too, except an expiry fill, which is exactly 0.
- **Expiration** is a calendar date in America/New_York, from 2000-01-01 to 10 years after today. It can be in the past, so old trades can be logged. The first entry fill can't be dated after the expiration date, and no fill can be dated after the end of the expiration date in New York.
- **Contract fields can be changed while the trade has no fills**, and are locked once it has any, like direction. The instrument (stock or option) is chosen on create and never changes.
- **Closing an option.** A fill now has a reason: Trade (the default, and the only reason for stocks), Expired, Exercised or Assigned.
  - **Expired:** "Close as expired" records one exit fill for the whole open position at price 0 with 0 fees, dated 4:00 PM New York on the expiration date. It's refused before the expiration date.
  - **Exercised** (long options only) and **Assigned** (short options only): an exit fill at a price the user enters, normally the option's intrinsic value, with fees allowed. It's dated on or before the expiration date.
  - Exercise and assignment don't create or change a stock trade. Linking the resulting shares is out of scope; the user logs a stock trade by hand.
- **No automatic expiry.** An open option trade past its expiration date stays open until the user closes it, and the list and detail page show a "Past expiration" chip so it's easy to spot. There's no background job.
- **Stops and targets are on the option premium,** not the underlying price, because that's what the fills are in. Stops and targets on the underlying are out of scope.
- **Dollar figures use the multiplier.** Entry cost, gross and net P&L, and initial risk $ are price × contracts × multiplier. Prices, averages, P&L %, R and planned R don't change with the multiplier.
- **Position size %** = premium paid or received (total entry cost) ÷ portfolio starting balance × 100, for long and short options, so it means the same as for stocks.
- **Notional %** (new, options only) = strike × multiplier × total entry contracts ÷ starting balance × 100. It shows how much stock the position controls, which matters most for sold options where the premium understates exposure. It's a % and stays visible when amounts are hidden.
- **Days to expiration** (new, options only) = expiration date − New York date of the first entry fill, or − today's New York date while Planned. Shown on the detail page and list.
- **Greeks, implied volatility and the underlying price at entry** are not recorded in this milestone.
- **Hidden $ fields:** contracts are the existing `[Money] Quantity` and fees the existing `[Money] Fees`, so nothing new is hidden at the field level. Premiums, strike, expiration, multiplier, days to expiration, P&L %, account %, R, risk %, size % and notional % stay visible.
- **Messages for options** say "contracts" instead of "shares", for example "You can't sell more than the 3 contracts you hold.", and leave the number out while amounts are hidden.

Out of scope: multi-leg options (spreads, straddles, condors) and rolling as one trade; linking assignment or exercise to a stock trade; automatic expiry; stops or targets on the underlying price; Greeks, IV, underlying price and live option prices; futures and other instruments; options on futures and index options settlement rules beyond entering the closing price by hand; journal views and stats (milestone 5); CSV import.

## Domain changes
- Enums: `InstrumentType` gains `Option`. New `OptionType { Call, Put }` and `FillReason { Trade, Expired, Exercised, Assigned }`.
- Value objects (with `Check…` messages like the existing ones): `Strike` (reuses the `Price` rules), `ContractMultiplier` (whole number 1 to 10,000), `ContractQuantity` (whole number, at least 1, at most 1,000,000), `OptionExpiration` (date range above), and `OptionContract(OptionType Type, Strike Strike, OptionExpiration Expiration, ContractMultiplier Multiplier)` with a `Label(Symbol)` method.
- `Trade`:
  - New properties: `int Multiplier` (1 for stocks), `OptionType? OptionType`, `decimal? StrikePrice`, `DateOnly? ExpirationDate`, and a computed `OptionContract? Contract`. Plain properties rather than an owned type, so the existing audit interceptor records them in the trade's `Create` and `Update` rows with no change.
  - Construction: the constructor takes an `OptionContract?`. With an instrument of `Stock`, it must be null and the multiplier is 1; with `Option`, it's required.
  - `EditContract(OptionContract, now)`: allowed only on an option trade with no fills. Stops and targets don't need re-checking, because their sides depend on the premium, not the contract.
  - Quantity checks: when `Instrument` is `Option`, `AddFill` and `EditFill` require a `ContractQuantity`, and `AddExitByPercent` rounds down to whole contracts and refuses 0.
  - `AddFill` gains `FillReason reason = Trade`. Reasons other than Trade are refused on stocks; Exercised only on a long option's exit, Assigned only on a short option's exit; Expired only through `CloseAsExpired`.
  - `CloseAsExpired(now)`: refuses unless the trade is an Open option and today in New York is on or after the expiration date; adds one exit fill for the open quantity at price 0, fees 0, reason Expired, dated 16:00 America/New_York on the expiration date.
  - The fill replay adds two checks for options: no fill dated after the end of the expiration date in New York, and an Expired fill must be the last fill and at price 0. All existing checks stay.
  - `IsPastExpiration(nowUtc)`: an Open option whose expiration date is before today in New York.
- `TradeFill` gains `Reason` (`FillReason`, default Trade). Its price may be 0 only when the reason is Expired.
- `TradeCalculator.Calculate` takes the multiplier from the trade (1 for stocks). Entry cost, exit value, gross P&L and initial risk are multiplied by it; averages, P&L %, R and planned R are unchanged. `TradeMetrics` gains `NotionalPercent` and `DaysToExpiration` (both null for stocks), and `TradePreview` gains `NotionalPercent`.
- `TradeStyleRule` is unchanged: an option closed on a later New York date than it opened becomes Swing unless the user set the style.

## Application changes
- DTOs: `TradeSummaryDto` and `TradeDetailDto` gain `Instrument`, `ContractLabel` (null for stocks), `OptionType`, `StrikePrice`, `ExpirationDate`, `Multiplier`, `DaysToExpiration` and `PastExpiration`. `TradeMetricsDto` gains `NotionalPercent`. `FillDto` gains `Reason`. None of these are money fields; `TradeMapper` still nulls the same money fields while amounts are hidden.
- `TradeListFilter` gains `InstrumentType? Instrument`.
- `GetTradeFormOptionsQuery` returns the default multiplier (100) as well.
- The preview query takes the instrument, strike and multiplier so the live preview shows risk %, size % and notional % for options.
- Commands:
  - `CreateTradeCommand` gains `Instrument` and an optional `OptionContractInput(OptionType, Strike, ExpirationDate, Multiplier)`; required when the instrument is Option and refused for stocks.
  - New `UpdateOptionContractCommand(Id, OptionContractInput, Version)`.
  - `AddFillCommand` and `UpdateFillCommand` gain `FillReason Reason` (default Trade).
  - New `CloseAsExpiredCommand(Id, Version)`.
- Validators: contract fields (type, strike, expiration range, multiplier); whole contracts for option quantities; reason allowed for the instrument and direction; exit by % refused when it comes to less than one contract (checked in the handler, since it needs the open quantity).
- Business rules in handlers, with plain messages: "This option expired on 15 Jan 2027." for fills after expiration; "This option hasn't expired yet." for an early Close as expired; "The contract can't change once the trade has fills."; "Exercise is for options you bought." and "Assignment is for options you sold."; contract wording in the oversell message, with the number left out while hidden.
- Authorization and ownership: unchanged; every new query and command takes the owner from `ICurrentUser` through the existing repository methods. No new roles.
- Concurrency: `UpdateOptionContractCommand` and `CloseAsExpiredCommand` carry the trade `Version` and raise the existing `ConcurrencyException`.

## Infrastructure changes
- `trades` gains `multiplier` integer not null default 1, `option_type` varchar(4) null, `strike_price` numeric(19,4) null, `expiration_date` date null. `trade_fills` gains `reason` varchar(10) not null default `'Trade'`. Enums stored as varchar, as before.
- Check constraints:
  - `ck_trades_instrument_fields`: a Stock has no option fields and multiplier 1; an Option has type, strike and expiration set and multiplier between 1 and 10,000.
  - `ck_trades_strike_positive`: strike null or greater than 0.
  - Replace `ck_trade_fills_price_positive` with `ck_trade_fills_price_by_reason`: price = 0 when the reason is Expired, otherwise price > 0.
  - Whole contracts aren't a database constraint (it depends on the trade's instrument); the Domain enforces it.
- Index: `trades (owner_user_id, instrument)` for the instrument filter. `trades (owner_user_id, expiration_date)` partial on `instrument = 'Option'` for the "Past expiration" chip and later stats.
- Migration name: `AddOptionTrades`. Existing rows get multiplier 1 and reason Trade from the defaults; earlier migrations stay untouched.
- **Audit coverage:** no interceptor change. The new trade columns appear in the trade's `Create` and `Update` rows (changed fields only), and `Reason` in the fill's rows. "Close as expired" writes the fill's `Create` row and the trade's `Update` row (status, closed time, maybe style) with one correlation id. Contract quantity and fees keep their `[Money]` redaction in the audit viewer; strike, expiration and multiplier are not money and always show.

## UI changes
- `/trades/new`: a Stock or Option toggle at the top (default Stock). Choosing Option shows call or put, strike, expiration (`MudDatePicker`) and multiplier (default 100), relabels Quantity as Contracts, and the price fields as Premium. The targets table and stop work as today. The live preview adds notional % for options.
- `/trades` list: an Instrument filter (All, Stocks, Options); the Symbol column shows the contract label for options; a "Past expiration" chip on open options after their expiration date; a DTE column hidden by default.
- `/trades/{id}`: the header shows the contract label, call or put chip, days to expiration and the "Past expiration" chip; metric tiles add notional %. A Contract section lets the owner edit the contract while there are no fills (read-only after). The Fills tab adds "Close as expired" (enabled on or after the expiration date while open) and a Reason column; the fill dialog for an option exit offers Trade, Exercised or Assigned as allowed for the direction, and labels sides as Buy to open, Sell to close and so on.
- Role access: unchanged; every signed-in user sees only their own trades.
- **Hidden $ behaviour (server-side):** contracts, fees, open contracts, entry cost, P&L $, total fees and risk $ are null in the DTOs and show "Hidden". Premiums, strike, expiration, multiplier, days to expiration, P&L %, account %, R, risk %, size % and notional % show. Adding a fill while hidden still takes contracts or a % of the open position; editing a fill while hidden keeps the stored contracts and fees; "Close as expired" needs no quantity. Messages never include hidden numbers.

## Acceptance criteria
1. Given portfolio "Main" (USD, 25,000), when the user creates a long call on AAPL, strike 200, expiring 2027-01-15, multiplier 100, planned premium 5.00, initial stop 3.00, targets T1 8.00 50% and T2 10.00 50%, and no fill, then it's saved as a Planned option labelled `AAPL 15 Jan 2027 200 C`, and the audit `Create` row for the trade holds the instrument, option type, strike, expiration and multiplier.
2. Given that trade, when the owner buys 2 contracts at 5.00 with no fees, then it's Open with 2 open contracts, average entry 5.00, entry cost 1,000, initial risk 400, risk % 1.60, size % 4.00 and notional % 160.00.
3. Given that trade, when the owner sells 1 contract at 8.00 and then exits 100% at 10.00, then the second exit is exactly 1 contract, the trade is Closed, average exit 9.00, gross and net P&L 800, P&L % 80.00, account % 3.20 and R 2.0.
4. Given an option trade, when the owner enters 1.5 contracts, then it's refused with "Contracts must be a whole number."; given 3 open contracts, an exit of 50% sells 1 contract; given 1 open contract, an exit of 50% is refused with "That's less than one contract."
5. Given a short put on SPY, strike 500, expiring 2027-01-15, sold 1 contract at 4.00 with initial stop 8.00, when the owner uses "Close as expired" on or after 2027-01-15, then a buy of 1 contract at 0.00 with reason Expired, dated 4:00 PM New York on 2027-01-15, closes the trade with net P&L 400 and R 1.0, and the fill `Create` and trade `Update` audit rows share one correlation id.
6. Given an open option expiring 2027-01-15, when the owner uses "Close as expired" before that date, adds a fill dated 2027-01-16 New York time, or adds an entry fill after an Expired fill, then each is refused with a plain message and nothing changes.
7. Given a long call, when the owner adds an exit with reason Exercised at 12.00, then it's accepted and closes like any exit; reason Assigned on a long or Exercised on a short is refused, and any reason other than Trade on a stock is refused.
8. Given a Planned option trade, when the owner changes the strike or expiration, then it's saved with an audit `Update` of only the changed fields; given the same trade with a fill, the change is refused with "The contract can't change once the trade has fills."
9. Given a create request for an Option without a strike, or a Stock with a strike, or a multiplier of 0 or 10,001, or an expiration before 2000-01-01, then it's refused on the right field and nothing is saved or audited.
10. Given stock trades created before this change, when the migration runs, then each has instrument Stock, multiplier 1 and fill reason Trade, and every figure on them is the same as before (the stock trades criteria 5 to 10 still pass).
11. Given a long call with planned premium 5.00, when the initial stop is 5.00 or more, it's refused; given a short put sold at 4.00, a stop below 4.00 or a target above 4.00 is refused.
12. Given a user with hiding on, when they list or open an option trade, then contracts, fees, open contracts, entry cost, P&L $, total fees and risk $ are null in every DTO and show "Hidden", while premiums, strike, expiration, multiplier, days to expiration, P&L %, R, risk %, size % and notional % show, and the page source doesn't contain the hidden numbers.
13. Given an option trade whose owner hides amounts, when an admin opens its fill audit entries, then `Quantity` and `Fees` are null and `Reason` shows; the trade's audit rows show strike, expiration and multiplier.
14. Given a user with stock and option trades, when they filter the list by Options, then only option trades show, each with its contract label; an Open option past its expiration date shows "Past expiration", and a Closed one doesn't.
15. Given an option whose first buy is on 2026-12-14 New York time and which expires 2027-01-15, then days to expiration shows 32.
16. Given the new trade form, when the user picks Option, then the contract fields appear with multiplier 100, the quantity label reads Contracts, and the live preview shows risk %, size % and notional % without any $ figure.
17. Given user A's option trade, when user B (including an Admin) sends a get, contract update, fill, Close as expired, delete or restore request for it, then each fails as not found and nothing changes or is audited.
18. Given the same option trade open in two tabs, when both save a contract change or Close as expired, then the second is refused with the "changed somewhere else" message.
19. Given an option opened and closed on different New York dates with an automatic style, then it becomes Swing with an audit `Update`, as for stocks.
20. Given the repo, when `dotnet build -warnaserror` and `dotnet test` run, then both pass, the architecture tests still pass, and no secret is committed.

## Test plan
- Domain.Tests: `ContractQuantity`, `ContractMultiplier`, `Strike`, `OptionExpiration` and `OptionContract` bounds and labels (4, 9); trade construction rules for stock and option (9); contract edits locked after fills (8); whole-contract fills and exit by % rounding (4); `CloseAsExpired` timing, price and placement, fills after expiration, reasons by instrument and direction (5, 6, 7); stop and target sides for long and short options (11); style rule on an option (19); `IsPastExpiration` around New York midnight (14). `TradeCalculator` table tests with multiplier 100: long call, short put, partial exits, notional %, days to expiration, and stocks unchanged with multiplier 1 (2, 3, 5, 10, 15).
- Application.Tests (fakes): validators for contract fields and reasons (7, 9); mapper keeps the contract fields and nulls money fields while hidden (12); oversell message says contracts and drops the number while hidden (12); instrument filter (14); ownership for the new commands, including Admin (17); version mismatch on contract update and Close as expired (18); form options and preview for options (16).
- Infrastructure.Tests (Testcontainers Postgres): `AddOptionTrades` applies on a database with stock trades and backfills multiplier and reason (10); check constraints reject a stock with option fields, an option without them, and a non-Expired fill at price 0 (9, 6); audit rows for contract fields, fill reason and Close as expired with a shared correlation id (1, 5, 8, 13); redaction of option fill quantity and fees (13); instrument filter and paging (14); `xmin` conflict for the new commands (18).
- Web.Tests (bUnit): Option toggle shows the contract fields and relabels quantity (16); detail page shows the contract label, DTE, notional % and "Past expiration" (14, 15); "Close as expired" enabled only on or after expiration (5, 6); fill dialog offers the allowed reasons (7); "Hidden" for null money fields on an option trade with no hidden number in the markup (12).
- E2E (Playwright): plan a long call, buy 2, sell 1, close the rest, check the metrics and audit rows (1, 2, 3); sell a put and close it as expired (5); filter the list by Options and see the label (14); hide $ on an option trade (12).
- CI (20): existing workflow, no changes needed.

## Ordered task list
1. Add `InstrumentType.Option`, `OptionType`, `FillReason` and the option value objects (`Strike`, `ContractMultiplier`, `ContractQuantity`, `OptionExpiration`, `OptionContract`), with Domain tests.
2. Add the contract fields and multiplier to `Trade`, construction rules for stock and option, and `EditContract`, with Domain tests.
3. Add whole-contract fills, exit by % rounding to contracts, fill reasons, the expiration checks in the replay, and `CloseAsExpired`, with Domain tests.
4. Apply the multiplier in `TradeCalculator` and add notional % and days to expiration, with table tests including the stock regression.
5. Add the EF configuration, the `AddOptionTrades` migration with defaults, check constraints and indexes, and schema and backfill tests.
6. Extend the DTOs, `TradeMapper`, the list filter, form options and preview for options, with Application tests.
7. Extend the create command and add `UpdateOptionContractCommand`, with validators and tests.
8. Extend the fill commands with reasons and add `CloseAsExpiredCommand`, with tests for messages, hidden numbers, ownership and concurrency.
9. Add the Infrastructure audit tests for contract fields, fill reasons, Close as expired, redaction and rollback.
10. Update `/trades/new` with the Option toggle, contract fields and preview, with bUnit tests.
11. Update `/trades` with the instrument filter, contract label, DTE column and "Past expiration" chip, with bUnit tests.
12. Update `/trades/{id}` with the contract section, notional % and DTE tiles, reasons in the fills table and dialog, and "Close as expired", with bUnit tests.
13. Add the E2E flows.

## Audit and hidden-$ summary
- Audited: the new trade fields (instrument, option type, strike, expiration, multiplier) in the trade's `Create` and `Update` rows; the fill reason in fill rows; "Close as expired" as a fill `Create` plus a trade `Update` in one transaction and one correlation id. No interceptor change.
- Hidden $: contracts and fees stay `[Money]`, and every $ figure (entry cost, P&L $, fees, risk $, open contracts) is null in the DTOs while the owner hides amounts, now scaled by the multiplier before being nulled. Premiums, strike, expiration, multiplier, days to expiration, P&L %, account %, R, risk %, size % and notional % show. Messages never include hidden numbers, and the audit viewer still nulls quantity and fees.

## Risks
- Premium, multiplier and size % are visible while contracts are hidden, so someone who knows the starting balance could work out dollar figures, as with stocks. Notional % adds one more such figure. This follows the CLAUDE.md rule that percentages still show.
- Sold options can lose far more than the premium. Position size % on premium understates that, which is why notional % is shown; risk % depends on the user setting a premium stop.
- Stops and targets on premium suit most option traders, but some manage by the underlying price. Adding underlying-based stops later would need a second price series on the stop history.
- Expiration uses New York dates for every option, which fits US-listed options only, like the Swing rule.
- Exercise and assignment are recorded as a closing price the user types; nothing checks that it matches intrinsic value, and the resulting stock position isn't created.
- A stock trade's multiplier is now a stored 1. Every calculation path must read it, or stock figures would still be right but option figures 100 times too small; the regression and option table tests cover both.
