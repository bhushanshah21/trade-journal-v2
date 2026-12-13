# Plan: stock-trades

Status: draft for review. No application code is written until this plan is approved.
Depends on: `foundation` and `portfolios` (both merged to `main`). Build this on `feature/stock-trades`.

## Goal
Signed-in users record stock trades in their own portfolios by hand: plan a trade (entry, stop, targets), open it with a first fill, scale in and out with more fills, move the stop, and see the trade close when the position reaches zero. Every trade shows its average entry and exit, P&L in $ and %, R-multiple, risk and position size as % of the portfolio, and holding time. Every change is audited, users only ever reach their own trades, and when "hide dollar amounts" is on, quantities, fees and every $ figure stay on the server while prices, %, R and size % still show.

## Assumptions and out of scope
Decisions already made (from the design discussion): day or swing trades; scale in and out; manual entry only, no CSV import; the target count comes from the admin setting (1 to 10, default 3), each target has a price and a % of the position to exit there, the %s can't add up to more than 100, and trades that already have more targets than a lowered setting keep them; hide-$ hides dollar amounts but %s and R still show, and admins can't see a user's hidden dollar amounts; everything is audited.

Defaults chosen for this plan (change any of them in review):
- **Long and short.** Long opens with a buy and exits with sells; short opens with a sell and exits with buys. Direction is set when the trade is created and can't change once it has fills.
- **Status is derived from fills,** never set by hand: no fills is Planned, an open position is Open, and a position back at zero is Closed. It's stored so lists can filter by it, and the aggregate recomputes it on every fill change.
- **A closed trade takes no new entry fills.** The user starts a new trade instead. Editing or deleting a fill can reopen a trade (for example deleting the last exit), and that's allowed.
- **No oversell.** Fills are applied in time order and the running position can never cross zero (a long can't sell more than it holds, and the same for a short). A fill after the position reached zero is refused.
- **Fills can be edited and deleted** to fix mistakes, as long as the whole sequence stays valid. Fill rows are hard-deleted with an audit `Delete` row; only trades are soft-deleted.
- **Quantity** is a decimal greater than 0, at most 1,000,000,000, with up to 4 decimal places (fractional shares). **Price** is greater than 0, at most 10,000,000, with up to 4 decimal places (sub-penny). **Fees** are 0 or more, within the portfolio currency's decimal places. Fill time can't be more than 5 minutes in the future.
- **Exits by % of the open position.** An exit fill takes either a quantity or "% of the open position" (1 to 100, where 100 means close it). The server works out the quantity, rounded down to 4 decimal places, with 100% always closing exactly. This lets users scale out while quantities are hidden.
- **Average cost method.** Average entry is the quantity-weighted average of entry fill prices; fees are not folded into prices. Each exit realises (exit price − average entry) × quantity, signed for direction. Net P&L = realised gross P&L − all fees.
- **P&L %** = net P&L ÷ total entry cost (Σ entry quantity × price) × 100. **Account %** = net P&L ÷ portfolio starting balance × 100. Both are shown.
- **Open trades show realised figures only.** There are no live prices, so there's no unrealised P&L; the UI labels the figures "realised so far".
- **Initial stop and risk.** The initial stop is the first stop row. Initial risk $ = |average entry − initial stop| × total entry quantity. R-multiple = net P&L ÷ initial risk $. Risk % = initial risk $ ÷ portfolio starting balance × 100. With no stop, R and risk % show "No stop" rather than a number.
- **Stop rules.** The stop is optional. The initial stop must be on the losing side of the planned entry (or of the first entry fill when there's no planned entry): below it for a long, above it for a short. Later moves can be any positive price, so a trailing stop can lock in profit. The user can correct the initial stop and remove the latest move (undo); every change is audited. The full history stays visible.
- **Position size %** = total entry cost ÷ portfolio starting balance × 100. Both % figures use the starting balance because there is no running balance yet.
- **Holding time** runs from the first entry fill to the last exit fill, or to now while open.
- **Day or swing.** The user picks it on the trade (default Day). If they never changed it and the trade closes on a different calendar date in America/New_York than it opened, it becomes Swing automatically, which is audited like any change. Once the user sets it by hand, it's never changed for them.
- **Targets.** Rows are numbered T1 to Tn. A row may be left blank; a filled row needs both a price and a %. Price must be on the winning side of the planned entry (or first entry fill). % is more than 0 and at most 100, up to 2 decimal places, and filled rows add up to at most 100. The form shows max(admin setting, the trade's existing target count) rows, so a lowered setting never drops rows. Each target also shows its planned R ((target − entry) ÷ (entry − stop)) when there's a stop. Marking targets as hit is out of scope.
- **Trade fields in this milestone:** portfolio, symbol, direction, day or swing, planned entry (optional), setup (free text, up to 100 characters), notes (up to 4,000 characters) and a 1 to 5 rating (optional). Tags, mistakes and screenshots wait for the journal milestone.
- **Symbol** is trimmed and upper-cased, 1 to 12 characters of letters, digits, `.` and `-` (for example `BRK.B`).
- **Instrument** is stored as `Stock`, the only value for now, so the options milestone can add `Option` without a data change.
- **A trade belongs to one portfolio for life** and its money is in that portfolio's currency. Moving a trade between portfolios is out of scope.
- **Portfolio rules added now:** a portfolio's currency can't change once it has any trade (deleted ones included), and a portfolio can't be deleted while it has trades that aren't deleted (message: "Delete this portfolio's trades first.").
- **Hidden $ fields.** Quantity and fees are treated like money (`[Money]`) because a share count next to prices gives away dollar amounts. Prices, stops, targets, %s, R and size % stay visible.
- **Calculations are computed on read** in the Domain from the fills, not stored. The journal milestone may add stored summaries for fast stats.
- **Another user's trade id** is treated as not found, as with portfolios. Admins get no access to other users' trades; they see changes only through the audit viewer, with hide-$ redaction.
- **Soft delete and restore** for trades, as for portfolios, with a "Show deleted" switch.

Out of scope: options (milestone 4); journal views, filters by tag or setup, calendars, charts and stats (milestone 5); tags, mistakes and screenshots; CSV import; live or delayed prices and unrealised P&L; marking targets as hit; moving trades between portfolios; running portfolio balance; currency conversion; admin views of other users' trades.

## Domain changes
- Enums (Domain/Trades): `InstrumentType { Stock }`, `TradeDirection { Long, Short }`, `TradeStyle { Day, Swing }`, `TradeStatus { Planned, Open, Closed }`, `FillSide { Buy, Sell }`.
- Value objects: `Symbol` (trim, upper-case, pattern, length), `Quantity` (> 0, ≤ 1e9, ≤ 4 dp), `Price` (> 0, ≤ 1e7, ≤ 4 dp), `TargetPercent` (> 0, ≤ 100, ≤ 2 dp), `Rating` (1 to 5). Each throws `DomainException` with a user-facing message and has a static `Check…` returning the message or null, like `Portfolio.CheckStartingBalance`.
- `Trade` aggregate root, `IAuditable`, `IOwnedByUser`, `ISoftDeletable`:
  - `Id` (Guid v7), `OwnerUserId`, `PortfolioId`, `Instrument`, `Symbol`, `Direction`, `Style`, `StyleSetByUser`, `Status`, `PlannedEntryPrice` (nullable), `Setup`, `Notes`, `Rating`, `CreatedAtUtc`, `UpdatedAtUtc`, soft-delete fields, `[AuditIgnore] Version` (xmin).
  - Children: `IReadOnlyList<TradeFill> Fills`, `IReadOnlyList<TradeStop> Stops`, `IReadOnlyList<TradeTarget> Targets`, changed only through `Trade` methods.
  - Methods: `AddFill(side, quantity, price, fees, executedAtUtc, now)`, `AddExitByPercent(percent, price, fees, executedAtUtc, now)`, `EditFill(fillId, side, quantity?, price, fees?, executedAtUtc, now)` (null quantity or fees keeps the stored value), `RemoveFill(fillId, now)`, `SetInitialStop(price, now)`, `MoveStop(price, now)`, `UndoLastStopMove(now)`, `ClearStop(now)`, `SetTargets(IReadOnlyList<(int Number, Price?, TargetPercent?)>, int maxRows, now)`, `EditDetails(style?, plannedEntry, setup, notes, rating, now)`, `Delete(byUserId, now)`, `Restore(now)`.
  - Every fill change replays the fills in time order (ties broken by creation order) and checks the invariants before committing: first fill opens in the trade's direction, the position never crosses zero, nothing comes after it reaches zero, direction can't change once there are fills. Then it recomputes `Status` and applies the automatic Swing rule.
  - Every child change bumps `UpdatedAtUtc` on the trade, so the trade row's `xmin` moves and concurrent edits to any part of a trade conflict.
  - Owner can't change after construction; a deleted trade can't be changed.
- `TradeFill` entity, `IAuditable`, `IOwnedByUser`: `Id`, `TradeId`, `OwnerUserId` (copied from the trade so audit redaction knows the owner), `Side`, `[Money] Quantity`, `Price`, `[Money] Fees`, `ExecutedAtUtc`, `CreatedAtUtc`, `Sequence`.
- `TradeStop` entity, `IAuditable`, `IOwnedByUser`: `Id`, `TradeId`, `OwnerUserId`, `Price`, `SetAtUtc`, `IsInitial`. The active stop is the latest row.
- `TradeTarget` entity, `IAuditable`, `IOwnedByUser`: `Id`, `TradeId`, `OwnerUserId`, `Number` (1 to 10), `Price`, `Percent`.
- `TradeCalculator` (pure Domain service, no I/O): from a trade and the portfolio's starting balance, returns `TradeMetrics` with open quantity, average entry, average exit, total entry cost, gross and net P&L, P&L %, account %, initial risk $, R-multiple, risk %, position size %, holding time, and per-target planned R. Uses `decimal` throughout, rounds only for display, and returns null for anything that can't be computed (no stop, no exits, zero balance).
- `Portfolio` gains nothing new; the "has trades" rules live in the portfolio handlers so `Portfolio` doesn't depend on `Trade`.

## Application changes
- `ITradeRepository` (Application/Trades): `ListForOwnerAsync(ownerId, TradeListFilter, page)`, `GetForOwnerAsync(id, ownerId, includeDeleted)` (loads children), `GetForUpdateAsync(id, ownerId, includeDeleted)`, `PortfolioHasTradesAsync(portfolioId, includeDeleted)`, `Add`, `SaveChangesAsync`. Every read takes the owner id.
- `TradeListFilter(Guid? PortfolioId, TradeStatus? Status, string? Symbol, DateOnly? From, DateOnly? To, bool IncludeDeleted)`; paged, newest opened first (planned trades by created time).
- DTOs: `TradeSummaryDto` (list row) and `TradeDetailDto` (with `FillDto`, `StopDto`, `TargetDto` lists and `TradeMetricsDto`), both carrying `AmountsHidden`, `CurrencyCode` and `Version`. Money fields are nullable: fill `Quantity` and `Fees`, `OpenQuantity`, `TotalEntryCost`, `GrossPnl`, `NetPnl`, `TotalFees`, `InitialRisk`. Non-money fields (prices, %, R, size %, holding time) are always filled.
- `TradeMapper` is the one place these DTOs are built. It reads the current user's hide-$ preference once per request, runs `TradeCalculator` with the portfolio's starting balance, and nulls every money field when hiding is on. It never sends the starting balance itself.
- Queries (any signed-in user, own data only):
  - `ListMyTradesQuery(TradeListFilter, int Page, int PageSize)` → paged `TradeSummaryDto`.
  - `GetMyTradeQuery(Guid Id)` → `TradeDetailDto`; `NotFoundException` if missing, deleted or someone else's.
  - `GetTradeFormOptionsQuery` → the user's active portfolios (id, name, currency) and the current target count.
- Commands (any signed-in user, own data only; each carries the trade `Version` except create):
  - `CreateTradeCommand(PortfolioId, Symbol, Direction, Style, PlannedEntryPrice?, InitialStop?, Targets, Setup?, Notes?, Rating?, FirstFill?)` → id. Without `FirstFill` the trade is Planned; with it, Open.
  - `UpdateTradeDetailsCommand(Id, Style, PlannedEntryPrice?, Setup?, Notes?, Rating?, Version)`.
  - `SetTradeTargetsCommand(Id, Targets, Version)`.
  - `AddFillCommand(Id, Side, Quantity?, PercentOfOpen?, Price, Fees, ExecutedAtUtc, Version)` (exactly one of quantity or percent; percent only on an exit).
  - `UpdateFillCommand(Id, FillId, Side, Quantity?, Price, Fees?, ExecutedAtUtc, Version)` (null quantity or fees keeps the stored value; the dialog sends null while amounts are hidden).
  - `DeleteFillCommand(Id, FillId, Version)`.
  - `SetInitialStopCommand(Id, Price?, Version)` (null clears all stops), `MoveStopCommand(Id, Price, Version)`, `UndoStopMoveCommand(Id, Version)`.
  - `DeleteTradeCommand(Id, Version)`, `RestoreTradeCommand(Id)`.
- Validators (FluentValidation) reuse the value objects' `Check…` messages: symbol format; prices, quantity, fees and percent ranges and decimal places (fees by the portfolio currency, looked up in the handler since the validator can't); rating 1 to 5; setup and notes lengths; target rows complete and adding up to at most 100; target row count at most max(setting, existing count); exactly one of quantity or percent; fill time not in the future.
- Business rules in handlers (`BusinessRuleException` with plain messages): portfolio missing, deleted or not the user's ("Choose one of your portfolios."); oversell ("You can't sell more than the 100 shares you hold." with the number left out while hidden: "You can't sell more than you hold."); fill after close; entry on a closed trade; stop or target on the wrong side; too many target rows.
- Portfolio handler changes: `UpdatePortfolioHandler` refuses a currency change when `PortfolioHasTradesAsync(includeDeleted: true)`; `DeletePortfolioHandler` refuses while `PortfolioHasTradesAsync(includeDeleted: false)`.
- Authorization: `AuthorizationBehavior` already requires a signed-in, unlocked user. Ownership is enforced by always passing `ICurrentUser.UserId` to the repository, and by loading the portfolio with the same owner on create. No `RequiresRole`.
- Concurrency: version mismatch or a database conflict becomes `ConcurrencyException` ("This trade was changed somewhere else. Reload and try again.").

## Infrastructure changes
- Tables (snake_case): `trades`, `trade_fills`, `trade_stops`, `trade_targets`.
  - `trades`: `symbol` varchar(12); enums as varchar via value converters (readable in audit and SQL); `planned_entry_price` numeric(19,4); `setup` varchar(100); `notes` varchar(4000); `rating` smallint; `portfolio_id` FK to `portfolios` `ON DELETE RESTRICT`; `owner_user_id` FK to `users` `ON DELETE RESTRICT`; `xmin` concurrency token; global query filter `!IsDeleted`.
  - `trade_fills`: `quantity` numeric(19,4), `price` numeric(19,4), `fees` numeric(19,4), `executed_at_utc` timestamptz; FK to `trades` `ON DELETE RESTRICT` (trades are never hard-deleted).
  - `trade_stops`: `price` numeric(19,4), `set_at_utc`, `is_initial`; at most one initial stop per trade (unique partial index).
  - `trade_targets`: `number` smallint, `price`, `percent` numeric(5,2); unique `(trade_id, number)`.
  - Check constraints: quantity > 0, price > 0, fees >= 0, percent > 0 and <= 100, number between 1 and 10, rating between 1 and 5.
- Indexes: `trades (owner_user_id, status)`, `trades (owner_user_id, portfolio_id)`, `trades (owner_user_id, symbol)`, and `trade_fills (trade_id, executed_at_utc)`.
- Children are loaded with the trade (owned-style `Include`) and configured with backing fields so only `Trade` methods change them.
- `TradeRepository` with `IDbContextFactory`, owner filter on every read, `IgnoreQueryFilters()` only when `includeDeleted` is true.
- Migration name: `AddStockTrades`.
- **Audit coverage:**
  - `Trade`, `TradeFill`, `TradeStop` and `TradeTarget` are `IAuditable` and `IOwnedByUser`, so the existing interceptor writes `Create`, `Update` (changed fields only) and `Delete` rows for each, with `OwnerUserId` set, in the same transaction as the change. One user action (for example "add exit fill") writes the fill's `Create` row and the trade's `Update` row (status, style, `UpdatedAtUtc`) together, with the same correlation id.
  - Trade soft delete and restore are audited as `Delete` and `Restore` by the existing `ISoftDeletable` mapping. Fill, stop and target removals are real deletes and audited as `Delete` with the before JSON.
  - `TradeFill.Quantity` and `TradeFill.Fees` are `[Money]`, so the audit viewer nulls them for owners who hide amounts. No redactor change is needed; tests prove it for the new types.
  - The admin audit viewer's entity type filter lists Trade, TradeFill, TradeStop and TradeTarget.

## UI changes
- Nav link "Trades" (chart icon) under Portfolios.
- `/trades` (any signed-in user): `MudDataGrid` with server-side paging; filters for portfolio, status, symbol and date range; columns Symbol, Direction, Style, Status, Opened, Closed, Avg entry, Avg exit, P&L $, P&L %, R, Holding time; "Show deleted" switch with Restore. Empty state: "No trades yet" with "New trade". If the user has no portfolio, the button explains "Create a portfolio first" and links to `/portfolios`.
- `/trades/new`: a `MudForm` with portfolio (`MudSelect`, showing its currency), symbol, direction, day or swing, planned entry, initial stop, a targets table with as many rows as the admin setting (price and % per row, running total shown and an error over 100%), setup, notes, rating (`MudRating`), and an optional "Entered already" section for the first fill. Live preview of planned risk %, size % and per-target R as the user types, computed by the same Domain calculator through a query, so hidden amounts never reach the page.
- `/trades/{id}` detail: header with symbol, direction, style, status chip and the metrics as `MudPaper` tiles; tabs or sections for Fills (table with Add, Edit, Delete), Stop history (current stop highlighted, initial marked, Move stop and Undo last move), Targets (editable table, rows = max(setting, existing count)), and Details (setup, notes, rating). Add or edit fill is a `MudDialog` with side, quantity or "% of open position" (exit only, with a "Close position" shortcut), price, fees and date and time in the browser's time zone (stored as UTC).
- Delete trade uses a confirmation message box and a snackbar; concurrency and business-rule errors show as a snackbar and reload; `NotFoundException` shows "This trade no longer exists".
- Role access: every signed-in user, Admin included, sees only their own trades; anonymous users go to login.
- **Hidden $ behaviour (server-side):**
  - The DTOs carry null for quantity, fees, open quantity, entry cost, P&L $, total fees and risk $, so the page shows "Hidden" and never receives the values. Prices, P&L %, account %, R, risk %, size % and holding time still show.
  - Adding a fill while hidden still takes a quantity (the user is typing their own number) or, for exits, a % of the open position. After save it's hidden like the rest.
  - Editing a fill while hidden shows quantity and fees read-only as "Hidden" and sends null, so stored values are kept.
  - Validation and business messages never include hidden numbers (for example the oversell message drops the share count).
  - The live preview on the new trade form uses the server calculator and returns only %, R and size %.

## Acceptance criteria
1. Given a user with portfolio "Main" (USD, 25,000), when they create a long AAPL trade with planned entry 100, initial stop 95, targets T1 110 50% and T2 120 50%, and no fill, then it's saved as Planned with those values, and audit `Create` rows exist for the trade, the stop and both targets, all with them as actor and owner.
2. Given the target count setting is 3, when a user opens the new trade form, then exactly 3 target rows show; after an admin sets it to 5, a new trade form shows 5.
3. Given a trade saved with 5 targets and the setting later lowered to 3, when the owner opens or edits that trade, then all 5 targets are still there and editable, and a new trade shows 3 rows.
4. Given target rows whose %s add up to more than 100, a row with a price but no % (or the reverse), a long target below the entry, or more rows than allowed, when the trade is saved, then it's refused with a message on the targets and nothing is saved or audited.
5. Given a Planned long trade, when the owner adds a buy fill of 100 at 100.00 with 1.00 fees, then status becomes Open, open quantity is 100, average entry is 100.00, and audit rows exist for the fill `Create` and the trade `Update` (status) with the same correlation id.
6. Given an Open long with buys of 100 at 100 and 100 at 110, when the owner adds a sell of 50 at 120, then average entry is 105, realised gross P&L is 750, open quantity is 150, and status stays Open.
7. Given that trade, when the owner adds an exit for 100% of the open position at 115, then the sell quantity is exactly 150, status becomes Closed, average exit is 116.25, net P&L is gross 2,250 minus all fees, and P&L % is net P&L ÷ 21,000 × 100.
8. Given an Open long holding 100, when the owner adds a sell of 101, or a sell dated before the first buy, or a buy after the trade closed, then it's refused with a plain message and nothing changes.
9. Given a short trade, when the owner sells 100 at 50 with initial stop 55 and buys 100 back at 45, then net P&L is positive (500 minus fees), R is about 1.0 (500 ÷ 500 before fees), and the trade is Closed.
10. Given a long trade with initial stop 95 and average entry 100 on 100 shares in a 25,000 portfolio, then initial risk is 500, risk % is 2.00, position size % is 40.00, and a net P&L of 1,000 shows R = 2.0. With no stop set, R and risk % show "No stop".
11. Given an Open trade with initial stop 95, when the owner moves the stop to 98 and then to 102, then the history shows 95 (initial), 98 and 102 with their times, the active stop is 102, R still uses 95, and each move has an audit `Create` row. Undo removes 102 with an audit `Delete` row and 98 becomes active.
12. Given a long trade, when the initial stop is set at or above the planned entry, then it's refused; a later move above the entry is accepted.
13. Given a trade whose style the user never set, opened at 10:00 and closed at 15:00 on the same New York date, then it's Day; closed the next New York date, it becomes Swing with an audit `Update`. Given a trade the user set to Day by hand, closing on a later date keeps it Day.
14. Given a Closed trade, when the owner deletes its last exit fill, then it's Open again with the right open quantity, and the fill's audit `Delete` row holds its before values.
15. Given the owner edits a fill so the sequence would oversell, when they save, then it's refused and the stored fills are unchanged.
16. Given user A's trade, when user B (including an Admin) lists, gets, or sends any trade, fill, stop, target, delete or restore request for it by id, then B's list doesn't contain it and every by-id request fails as not found, with nothing changed or audited. B also can't create a trade in A's portfolio.
17. Given a user with "hide dollar amounts" on, when they list or open trades, then fill quantity and fees, open quantity, entry cost, P&L $, total fees and risk $ are null in every DTO and the page shows "Hidden", while prices, P&L %, account %, R, risk %, size % and holding time show. The page source doesn't contain the hidden numbers.
18. Given hiding on, when the owner edits only a fill's price, then its stored quantity and fees are unchanged and the audit `Update` row contains only the price; and when they exit 50% of the open position, the right quantity is stored without being shown.
19. Given a trade whose owner hides amounts, when an admin opens its fill audit entries, then `Quantity` and `Fees` are null in before and after JSON; with hiding off, they show.
20. Given a trade, when the owner deletes it, then it leaves the list, its row and children remain, an audit `Delete` row is written for the trade, and "Show deleted" plus Restore brings it back with an audit `Restore` row.
21. Given a portfolio with any trade (deleted or not), when the owner changes its currency, then it's refused; given a portfolio with a trade that isn't deleted, when they delete the portfolio, then it's refused.
22. Given the same trade open in two tabs, when both save any change (details, fill, stop or targets), then the second save is refused with the "changed somewhere else" message.
23. Given an audited trade change and a failure later in the same save, when the transaction rolls back, then neither the change nor any of its audit rows remains.
24. Given the nav menu, when a signed-in user views it, then "Trades" is there; anonymous users opening `/trades` or `/trades/{id}` go to login.
25. Given the repo, when `dotnet build -warnaserror` and `dotnet test` run, then both pass, the architecture tests still pass, and no secret is committed.

## Test plan
- Domain.Tests: value objects (`Symbol`, `Quantity`, `Price`, `TargetPercent`, `Rating`) bounds and decimal places (4, 8); `Trade` lifecycle and fill replay: open, scale in, partial exit, close, oversell, fill before first entry, entry after close, edit and delete that reopen or break the sequence (5, 6, 7, 8, 14, 15); exit by percent including 100% exactness and rounding down (7, 18); short trades (9); stop rules and history, undo, clear (10, 11, 12); targets: sum, completeness, side, row limit with existing rows above the setting (3, 4); style rule on New York dates, including around midnight and daylight saving changes (13); delete and restore rules (20). `TradeCalculator` table tests for every formula, long and short, with and without stop, open and closed (6, 7, 9, 10).
- Application.Tests (fakes): validators (4, 8); ownership across every query and command, including Admin and creating in someone else's portfolio (16); mapper nulls every money field when hiding is on and fills them when off (17); update fill with null quantity and fees keeps them (18); oversell message has no number while hidden (17); version mismatch (22); form options return the setting and only active portfolios (2); portfolio currency and delete rules (21).
- Infrastructure.Tests (Testcontainers Postgres): migration applies; check constraints and unique indexes reject bad rows (4, 11); trade, fill, stop and target audit rows with action, owner and shared correlation id (1, 5, 11, 14, 20); soft delete issues no SQL `DELETE` for trades and children stay (20); `xmin` conflict on the trade row when a child changes in another context (22); rollback leaves nothing (23); redaction of `TradeFill.Quantity` and `Fees` with hiding on and off (19); `PortfolioHasTradesAsync` with and without deleted trades (21); paging and filters return only the owner's trades.
- Web.Tests (bUnit): new trade form renders the setting's row count and keeps extra rows on edit (2, 3); target total and errors (4); detail page shows "Hidden" for null money fields and the numbers when not hidden (17); fill dialog sends null quantity and fees while hidden and offers "% of open position" on exits (18); stop history shows initial and active markers (11); empty states and "Create a portfolio first"; nav link (24).
- E2E (Playwright): plan a long trade, add two buys, partial sell, close by 100%, check the metrics on the page and the audit rows in `/admin/audit` (1, 5, 6, 7, 11); admin lowers the target count and an existing trade keeps its targets (3); second user gets not found on the first user's trade (16); turn on hide $ and the trade page shows "Hidden" and the page source lacks the quantity (17); delete and restore a trade (20); anonymous redirect (24).
- CI (25): existing workflow, no changes needed.

## Ordered task list
1. Add the trade enums and value objects (`Symbol`, `Quantity`, `Price`, `TargetPercent`, `Rating`) with Domain tests.
2. Add `Trade`, `TradeFill`, `TradeStop` and `TradeTarget` with creation, details, delete and restore, and Domain tests.
3. Add fill replay: add, edit and delete fills, exit by percent, derived status and the Swing rule, with Domain tests.
4. Add stop history (initial, move, undo, clear) and targets (rows, sum, side, row limit), with Domain tests.
5. Add `TradeCalculator` and `TradeMetrics` with table-driven Domain tests.
6. Add the EF configurations, the `AddStockTrades` migration with indexes and check constraints, and schema tests.
7. Add `ITradeRepository` and `TradeRepository` with the owner filter, paging and filters, and their tests.
8. Add the DTOs, `TradeMapper` with hide-$ handling, and the list, detail and form options queries, with Application tests.
9. Add the create trade and update details commands with validators, with tests.
10. Add the fill commands (add, add by percent, update, delete), with tests.
11. Add the stop and target commands, with tests.
12. Add delete and restore trade, and the portfolio currency and delete rules, with tests.
13. Add the Infrastructure audit tests for the trade lifecycle, shared correlation ids, redaction, concurrency and rollback, and list the new entity types in the audit viewer filter.
14. Add the `/trades` list page and nav link, with bUnit tests.
15. Add the `/trades/new` form with targets and the live preview, with bUnit tests.
16. Add the `/trades/{id}` detail page with fills, stop history, targets and details, and the fill dialog, with bUnit tests.
17. Add the E2E flows.

## Audit and hidden-$ summary
- Audited: trade create, update (changed fields only), soft delete (`Delete`) and restore (`Restore`); fill, stop and target create, update and delete. All in the same transaction as the change, with the owner recorded on every row so redaction works, and one correlation id per user action.
- Hidden $: fill quantity and fees are `[Money]`, and every $ figure the calculator produces (open quantity, entry cost, P&L $, fees, risk $) is null in the DTOs while the owner hides amounts, enforced in `TradeMapper`, not the page. Prices, P&L %, account %, R, risk %, size % and holding time still show. Edits while hidden keep stored quantities and fees, exits can be entered as % of the open position, and messages never include hidden numbers. The audit viewer nulls quantity and fees for owners who hide amounts.

## Risks
- Replaying all fills on every change is simple and correct but gets slower with very many fills on one trade. Trades rarely have more than a few dozen, so it's fine; the journal milestone can add stored summaries if stats need them.
- Quantity is hidden but prices and size % are shown, so someone who knows the starting balance could work out dollar figures. Size % is shown by design (CLAUDE.md); the starting balance itself stays hidden.
- The automatic Swing rule uses New York dates for every portfolio, which suits US stocks but not other markets. A per-portfolio market time zone can come later.
- Risk % and size % use the starting balance, not a running balance, so they drift from reality as the account grows or shrinks. A running balance needs deposits and withdrawals, which are out of scope.
- Child entities carry a copy of `OwnerUserId`. It's set once from the trade and never changes, and a test checks it matches, but a bug there would break redaction for that row.
- Editing fills changes past calculations and R. That's intended (fixing mistakes), and the audit trail keeps the earlier values.
- Every child change must bump the trade's `UpdatedAtUtc`, or two tabs could edit different children without a conflict. Test 22 covers each kind of change.
