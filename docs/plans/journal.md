# Plan: journal

Status: draft for review. No application code is written until this plan is approved.
Depends on: `foundation`, `portfolios`, `stock-trades` and `options` (all merged to `main`). Build this on `feature/journal`.

## Goal
Turn the trades users log into a journal they can learn from. Users label trades with their own tags and mistakes, attach chart screenshots, and browse their stock and option trades through one set of filters (portfolio, dates, setup, tags, mistakes, outcome and more) in two views: the existing trades grid and a new journal view of trade cards. A stats page shows how the filtered trades performed: P&L, win rate, profit factor, R distribution and expectancy, an equity curve, streaks, and breakdowns by setup, tag, mistake, month and more. Every change is audited, users only ever reach their own trades, tags and screenshots, and with "hide dollar amounts" on, every $ figure stays on the server while counts, %, R and ratios still show.

## Assumptions and out of scope
Decisions already made: this is roadmap milestone 5 ("journal views and stats (P&L, win rate, R distribution) with hide-$"); the scope proposed in chat was browsing and filtering stock and option trades by portfolio, date and setup, stats with hide-$ respected, and the tags and screenshots that the stock trades plan held back. Everything from the earlier plans still holds (ownership, audit, hide-$, soft delete, average cost P&L, R from the initial stop, realised figures only).

Defaults chosen for this plan (change any of them in review):
- **Mistakes are a kind of tag.** One `TradeLabel` entity with a `Kind` of Tag or Mistake, so both share the same picker, filters, management page and breakdowns. CLAUDE.md lists mistakes as a trade field, so they come with tags here.
- **Labels belong to the user.** Each user has their own list. A name is trimmed, 1 to 40 characters, no control characters, and unique per user and kind ignoring case (so "Breakout" and "breakout" are the same tag). A trade can have up to 20 labels in total.
- **Typing a new name on a trade creates the label.** The picker suggests the user's existing labels as they type; a name that doesn't exist yet is created when the trade saves.
- **Managing labels.** A `/journal/labels` page lists tags and mistakes with how many trades use each, and lets the user rename or delete one. Deleting a label removes it from every trade after a confirmation that shows the count. Labels are hard-deleted, and every removal is audited.
- **Setup stays free text** (up to 100 characters, as today). Filtering and breakdowns group setups by their trimmed text ignoring case, and the setup field now suggests setups the user has used before, so spellings stay consistent. Turning setup into a managed list is out of scope.
- **Screenshots are stored in PostgreSQL,** in their own table so the trade never loads the bytes. This keeps them in the same backups and transactions as the trade and needs no new volume. PNG, JPEG and WebP only, checked by the file's first bytes, not its name; at most 5 MB each and 10 per trade; an optional caption up to 200 characters. Files are stored as uploaded, with no resizing or metadata stripping.
- **Screenshots are served by an authenticated endpoint** that checks ownership in the Application layer, sends `X-Content-Type-Options: nosniff`, a fixed file name and `Cache-Control: private, no-store`. Another user's screenshot id is not found, like trades. Admins can't open users' screenshots; the audit viewer shows only the metadata.
- **Screenshots and hide-$.** A screenshot may show dollar amounts (a broker window, for example), and the app can't redact an image. So while hide-$ is on, screenshot images are not sent with the page: each shows a placeholder, "May show dollar amounts", with a Show button that loads that one image on request. With hide-$ off they load normally.
- **One filter for every view.** `JournalFilter` covers portfolio, instrument, status, symbol, direction, style, setup, tags, mistakes, outcome (win, loss, breakeven), has a stop or not, rating, and a date range on either the open date or the close date. The trades grid, the journal view and the stats page all use it, and it lives in the page URL so a filtered view can be bookmarked and the user can switch views without losing it.
- **Several tags or mistakes match a trade that has all of them** (AND), so "breakout" plus "earnings" means trades that have both.
- **Dates are the user's calendar days** in their browser's time zone, as on the trades page today. The stats page filters by close date by default, the grid and journal view by open date.
- **Stats count closed trades only.** Planned and open trades are left out of every figure (open trades have only realised P&L), and the page says how many open trades the filter left out. Deleted trades are never counted.
- **Win, loss and breakeven** go by net P&L after fees: above 0 is a win, below 0 a loss, exactly 0 breakeven. Win rate = wins ÷ all closed trades × 100. This works with amounts hidden because only the sign is used.
- **R statistics use trades with an initial stop only.** Trades without one are counted as "No stop" and left out of R figures, R distribution and the R equity curve. Expectancy in R is the average R of those trades.
- **Profit factor** = sum of winning net P&L ÷ |sum of losing net P&L|, per currency, shown as "No losses" when there are none. It's a ratio with no dollar amount in it, so it stays visible when amounts are hidden.
- **Money is never added across currencies.** Net P&L, fees, average and largest win and loss in $, and the $ equity curve are grouped by currency. Counts, win rate, %, R and the R equity curve combine all filtered trades. Profit factor is shown per currency, or as one figure when the filter covers one currency.
- **Account %** (net P&L ÷ starting balance) is summed per portfolio, because summing it across portfolios with different balances means nothing. The headline shows it when the filter is one portfolio; otherwise it appears in the by-portfolio breakdown.
- **Stats on the page:** trade count, wins, losses, breakevens, win rate, net P&L $, total fees $, profit factor, average win and loss (% and $), largest win and loss (R, % and $), average R, median R, expectancy in R, total R, average P&L %, average holding time for winners and losers, longest win and loss streaks, and max drawdown in R (largest fall of the cumulative R curve from a peak).
- **Charts** use MudBlazor's `MudChart`: an equity curve of cumulative R by close time (and cumulative $ per currency when amounts show), and an R distribution bar chart with buckets below −2, −2 to −1, −1 to 0, 0 to 1, 1 to 2, 2 to 3 and 3 or more (a bucket includes its lower edge).
- **Breakdowns** are tables of trades, win rate, average R, total R and net P&L $ grouped by setup, tag, mistake, portfolio, instrument, direction, style, rating, month and day of the week (both in the user's time zone). A trade with several tags counts once under each of them, so tag rows don't add up to the total, and the page says so.
- **Calculations stay on read.** The figures come from `TradeCalculator` over the filtered trades' fills and stops, loaded in one query, rather than from stored summaries. Outcome, has-stop and sort-by-P&L or R are applied after that calculation. A personal journal holds thousands of trades at most, which this handles; stored summaries can come later if it gets slow (see Risks).
- **Journal view** (`/journal`) shows trade cards, newest first, grouped by the day the trade opened: the contract or symbol, direction, status, setup, tags and mistakes as chips, the rating, R and P&L %, P&L $ when amounts show, the first lines of the notes, and the first screenshot (or its placeholder while hidden). It pages 20 cards at a time.
- **The trades grid** (`/trades`) gets the new filters and sortable P&L %, R and close date columns. Its existing paging, deleted switch and restore stay.
- **The home page** replaces its "arrives in the next milestones" text with this month's headline stats (trades, win rate, total R, net P&L $ or "Hidden") and links to the journal, stats and new trade.
- **No CSV or PDF export** of the journal or stats in this milestone.

Out of scope: CSV import or export; a P&L calendar heatmap; comparing periods side by side; benchmarks; running portfolio balance, deposits and withdrawals; currency conversion; screenshot annotation, cropping, resizing, pasting from the clipboard and metadata stripping; managed setup lists; sharing a journal or stats with other users; admin views of users' journals or stats; marking targets as hit; stored stat summaries.

## Domain changes
- Enum `LabelKind { Tag, Mistake }` (Domain/Journal).
- Value objects: `LabelName` (trim, 1 to 40 characters, no control characters; `Normalized` is the upper-invariant form used for uniqueness and matching) and `ScreenshotCaption` (trim, up to 200 characters), each with a `Check…` returning the message or null, like the existing value objects.
- `TradeLabel` entity, `IAuditable`, `IOwnedByUser`: `Id` (Guid v7), `OwnerUserId`, `Kind`, `Name`, `NormalizedName`, `CreatedAtUtc`, `UpdatedAtUtc`. Methods `Rename(LabelName, now)`. Kind and owner never change.
- `ScreenshotFormat { Png, Jpeg, WebP }` and a pure `ScreenshotFormatDetector.Detect(ReadOnlySpan<byte> header)` that returns the format from the file's first bytes or null.
- `Trade` gains two child collections, changed only through `Trade` methods and bumping `UpdatedAtUtc` like the other children:
  - `TradeLabelLink` entity, `IAuditable`, `IOwnedByUser`: `Id`, `TradeId`, `OwnerUserId` (copied from the trade), `LabelId`. `Trade.SetLabels(IReadOnlyCollection<TradeLabel> labels, now)` replaces the set: labels must have the trade's owner, at most 20, no duplicates; it adds and removes links so only real changes are written and audited.
  - `TradeScreenshot` entity, `IAuditable`, `IOwnedByUser`: `Id`, `TradeId`, `OwnerUserId`, `Format`, `SizeBytes`, `Sha256` (hex), `Caption`, `UploadedAtUtc`, `Sequence`. `Trade.AddScreenshot(format, sizeBytes, sha256, caption, now)` (at most 10, size 1 byte to 5 MB), `EditScreenshotCaption(id, caption, now)`, `RemoveScreenshot(id, now)`, `MoveScreenshot(id, newIndex, now)` for order. A deleted trade can't be changed, as today.
  - `TradeScreenshotContent` (not a child of `Trade`, not audited): `ScreenshotId`, `OwnerUserId`, `Bytes`. Created and deleted with its `TradeScreenshot` in the same unit of work.
- `JournalStatsCalculator` (pure Domain service, no I/O): from a list of `(Trade, TradeMetrics, portfolio id, currency, starting balance)` and a time zone, returns `JournalStats` with every figure listed under Assumptions: outcome counts, win rate, per-currency money totals and profit factor, R figures, R buckets, the equity curve points (close time, cumulative R, cumulative $ per currency), streaks, max drawdown in R, holding-time averages, and the breakdown rows. Uses `decimal`, returns null for anything it can't compute (no losses for profit factor, no stopped trades for R figures), and never divides by zero.
- `TradeOutcome { Win, Loss, Breakeven }` with `TradeOutcomes.Of(TradeMetrics)` for closed trades.

## Application changes
- `ITradeLabelRepository` (Application/Journal): `ListForOwnerAsync(ownerId, kind?)` with usage counts, `GetForOwnerAsync(ids, ownerId)`, `FindByNameAsync(ownerId, kind, normalizedName)`, `GetForUpdateAsync(id, ownerId)`, `Add`, `Remove`, `SaveChangesAsync`. Every read takes the owner id.
- `ITradeRepository` gains `ListForJournalAsync(ownerId, JournalFilter, cancellationToken)` (all matching trades with fills, stops, label links and screenshot metadata, no bytes), `SetupsForOwnerAsync(ownerId)` (distinct setups for suggestions), and screenshot content methods `AddScreenshotContent`, `GetScreenshotContentAsync(screenshotId, ownerId)`. `ListForOwnerAsync` takes `JournalFilter` in place of `TradeListFilter`, which becomes a part of it.
- `JournalFilter(PortfolioId?, Instrument?, Status?, Symbol?, Direction?, Style?, Setup?, TagIds, MistakeIds, Outcome?, HasStop?, Rating?, DateBasis (Opened or Closed), FromUtc?, ToUtc?, IncludeDeleted, Sort)`. The SQL part (everything but outcome, has-stop and computed sorts) runs in the repository; `JournalFilterApplier` applies the rest after `TradeCalculator`. A `JournalFilterQueryString` helper in Web reads and writes it to the URL.
- DTOs: `TradeLabelDto(Id, Kind, Name, TradeCount)`; `ScreenshotDto(Id, Format, Caption, UploadedAtUtc, Url)` with no size or hash; `TradeSummaryDto` and `TradeDetailDto` gain `Labels` and `Screenshots` (and `ScreenshotsDeferred` when hidden); `JournalCardDto` (the card fields under Assumptions); `JournalStatsDto` with `AmountsHidden`, `CurrencyTotals` (per currency: net P&L, fees, average and largest win and loss $, profit factor, $ curve), and the visible figures. Every money field is nullable and null while the owner hides amounts; `TradeMapper` and a new `JournalStatsMapper` are the only places these are built.
- Queries (any signed-in user, own data only):
  - `ListMyTradesQuery(JournalFilter, PageIndex, PageSize)` (extended) and `ListMyJournalQuery(JournalFilter, PageIndex, PageSize = 20)` → paged `JournalCardDto`.
  - `GetMyJournalStatsQuery(JournalFilter, TimeZoneId)` → `JournalStatsDto`. An unknown time zone falls back to UTC.
  - `ListMyLabelsQuery(LabelKind?)`, `ListMySetupsQuery`.
  - `GetMyScreenshotQuery(TradeId, ScreenshotId)` → bytes and content type; not found for a missing, other user's, or deleted trade's screenshot.
- Commands (any signed-in user, own data only):
  - `SetTradeLabelsCommand(TradeId, TagNames, MistakeNames, Version)`: finds or creates each label by normalized name, then calls `Trade.SetLabels`, all in one save. `CreateTradeCommand` gains optional `TagNames` and `MistakeNames`.
  - `RenameLabelCommand(Id, Name)` (refused if the new name is taken for that kind: "You already have a tag called Breakout."), `DeleteLabelCommand(Id)` (removes its links from every trade, then the label).
  - `AddScreenshotCommand(TradeId, Stream content, long length, Caption?, Version)`: reads at most 5 MB + 1 byte, refuses larger files, detects the format from the bytes, hashes, and saves the metadata and content together. `UpdateScreenshotCaptionCommand(TradeId, ScreenshotId, Caption?, Version)`, `MoveScreenshotCommand(TradeId, ScreenshotId, NewIndex, Version)`, `DeleteScreenshotCommand(TradeId, ScreenshotId, Version)`.
- Validators reuse the `Check…` messages: label names, at most 20 labels, caption length, filter date order, page size, rating 1 to 5, at most 20 tag and 20 mistake ids in a filter.
- Business rules (`BusinessRuleException`): "A screenshot must be a PNG, JPEG or WebP image.", "A screenshot can't be bigger than 5 MB.", "A trade can have up to 10 screenshots.", "A trade can have up to 20 tags and mistakes." A label id in a filter that isn't the user's simply matches nothing.
- Authorization: the existing `AuthorizationBehavior` (signed in, not locked); ownership by always passing `ICurrentUser.UserId` to repositories. No `RequiresRole`. Concurrency: label and screenshot changes on a trade carry the trade `Version` and raise `ConcurrencyException` on a mismatch. Label rename and delete have no version, since they don't change a trade row.

## Infrastructure changes
- Tables (snake_case): `trade_labels` (`kind` varchar, `name` varchar(40), `normalized_name` varchar(40), unique `(owner_user_id, kind, normalized_name)`, FK to `users` `ON DELETE RESTRICT`); `trade_label_links` (unique `(trade_id, label_id)`, FKs to `trades` and `trade_labels` `ON DELETE RESTRICT`); `trade_screenshots` (`format` varchar, `size_bytes` integer, `sha256` char(64), `caption` varchar(200), `sequence` smallint, FK to `trades`); `trade_screenshot_contents` (`screenshot_id` primary key and FK to `trade_screenshots` `ON DELETE CASCADE`, `owner_user_id`, `bytes` bytea).
- Check constraints: `size_bytes` between 1 and 5,242,880; `sequence` between 0 and 9.
- Indexes: `trades (owner_user_id, closed_at_utc)`, `trades (owner_user_id, opened_at_utc)`, `trades (owner_user_id, upper(setup))`, `trade_label_links (label_id)`, `trade_label_links (trade_id)`, `trade_screenshots (trade_id, sequence)`.
- `TradeConfiguration` adds the two child collections with backing fields; the trade load includes label links and screenshot metadata, never content. `TradeScreenshotContent` is configured on its own and only read by `GetScreenshotContentAsync`.
- `TradeLabelRepository` and the `ListForJournalAsync` query with `IDbContextFactory`, owner filter on every read, split queries for the children, `AsNoTracking`.
- Screenshot endpoint in Web: `GET /trades/{tradeId:guid}/screenshots/{screenshotId:guid}`, `RequireAuthorization()`, dispatches `GetMyScreenshotQuery`, returns 404 for not found, and sets the headers under Assumptions. Uploads go through the Blazor `MudFileUpload`/`InputFile` stream with `maxAllowedSize` 5 MB, so no upload endpoint is added.
- Migration name: `AddJournal`.
- **Audit coverage:**
  - `TradeLabel` create, rename (`Update` with the name before and after) and delete, with the owner on every row.
  - `TradeLabelLink` create and delete, and `TradeScreenshot` create, update (caption, sequence) and delete, written by the existing interceptor in the same transaction as the trade's `Update` row, with one correlation id per user action. Deleting a label writes a `Delete` row for each of its links and for the label.
  - `TradeScreenshotContent` is not `IAuditable`, and the image bytes never go into audit JSON. The screenshot's audit rows hold format, size, hash, caption and sequence only.
  - Stats, journal and screenshot reads are not audited, like other reads.
  - The audit viewer's entity type filter lists TradeLabel, TradeLabelLink and TradeScreenshot.

## UI changes
- Nav: "Journal" (book icon) and "Stats" (chart icon) under Trades. Labels management is reached from the journal page.
- **Shared filter bar** component used by `/trades`, `/journal` and `/stats`: portfolio, instrument, status, symbol, direction, style, setup (autocomplete from used setups), tags and mistakes (multi-select chips), outcome, has stop, rating, a date range with an Opened or Closed switch, and Clear. Changing a filter updates the URL. Links on each page open the other views with the same filter.
- `/trades`: the filter bar, a Tags column, and sortable Closed, P&L % and R columns.
- `/journal`: trade cards grouped by open day as described under Assumptions, each linking to the trade. Empty states: "No trades yet" with New trade, or "No trades match the filters" with Clear.
- `/stats`: headline tiles (`MudPaper`) for trades, win rate, net P&L $ (per currency), profit factor, expectancy R, total R and max drawdown R; the equity curve and R distribution charts (`MudChart`); a tabbed set of breakdown tables (`MudTabs` with `MudSimpleTable`); a line saying how many open trades and trades without a stop were left out. Empty state: "No closed trades match the filters".
- `/journal/labels`: two lists (Tags, Mistakes) with trade counts, rename in a `MudDialog`, delete with a confirmation that names the number of trades.
- Trade detail page: a Tags and mistakes section with two `MudAutocomplete`-based chip pickers that save together; a Screenshots section with a thumbnail grid, upload (`MudFileUpload`, PNG, JPEG or WebP, one or more at a time), caption edit, reorder by up and down buttons, delete with confirmation, and a full-size view in a `MudDialog`. The new trade form gets the two pickers; screenshots are added after the trade exists.
- Home page: this month's headline stats and links, as under Assumptions.
- Errors show as snackbars as today; concurrency errors reload the trade.
- Role access: every signed-in user, Admin included, sees only their own journal, stats, labels and screenshots; anonymous users go to login, and the screenshot endpoint returns 401 for them.
- **Hidden $ behaviour (server-side):**
  - The stats DTO carries null for net P&L, fees, average and largest win and loss in $, and the $ equity curve, so the page shows "Hidden" and never receives them. Counts, win rate, profit factor, %, R, account %, streaks, drawdown in R, holding times and the R curve still show.
  - Journal cards and grid rows carry null P&L $ as today.
  - Screenshots aren't loaded with the page while hidden; each loads only when its Show button is pressed.
  - Breakdown tables leave out the net P&L $ column while hidden.

## Acceptance criteria
1. Given a user's trade, when they add tags "Breakout" and "Earnings" and the mistake "Moved stop" (none existing yet), then three labels are created for them, the trade shows all three, and audit `Create` rows exist for each label and each link plus the trade `Update`, all with one correlation id and the user as owner.
2. Given a tag "Breakout", when the user types "breakout " on another trade, then the existing tag is used and no new label is created.
3. Given label names that are empty, longer than 40 characters, contain control characters, or a trade with more than 20 labels, when the user saves, then it's refused with a message and nothing is saved or audited.
4. Given a tag used on 3 trades, when the user renames it, then all 3 show the new name and one audit `Update` row holds the old and new names; renaming it to the name of another of their tags of the same kind is refused.
5. Given a tag used on 3 trades, when the user deletes it after the confirmation, then the trades no longer have it, and audit `Delete` rows exist for the 3 links and the label.
6. Given a trade, when the user uploads a 2 MB PNG with a caption, then it appears in the screenshots section, the stored bytes match the upload, and an audit `Create` row holds format, size, hash and caption but no image data.
7. Given a file named `chart.png` that is really a GIF, SVG or text file, a 6 MB JPEG, or an 11th screenshot, when the user uploads it, then it's refused with a plain message and nothing is stored.
8. Given screenshots on a trade, when the user edits a caption, moves one up, or deletes one, then the change applies, a deleted screenshot's bytes are gone, and each change has its audit row.
9. Given user A's trade, label or screenshot, when user B (including an Admin) lists, filters by, opens, or sends any command or screenshot request for it by id, then B gets not found or an empty result and nothing changes; anonymous screenshot requests get 401.
10. Given a screenshot response, then it has the detected content type, `X-Content-Type-Options: nosniff`, `Cache-Control: private, no-store`, and a file name that isn't the uploaded one.
11. Given trades with different portfolios, setups ("ORB" and "orb " count as one), tags, outcomes and dates, when the user combines filters on `/trades`, `/journal` or `/stats`, then each view shows exactly the matching trades; two tags match only trades having both; the filter is in the URL and survives a reload and a switch between views.
12. Given the date range set on close date, then trades are matched by the close day in the user's time zone, and open and planned trades never match it.
13. Given closed trades with net P&L of +200, +100, 0, −50 and −150 in one USD portfolio, when the user opens `/stats`, then wins are 2, losses 2, breakevens 1, win rate 40.00%, net P&L 100, and profit factor 1.50.
14. Given those trades with R of 2.0, 1.0, 0, −0.5 and −1.5 by close time, then average R is 0.20, median R 0, total R 1.0, expectancy 0.20 R, the longest win streak is 2, the longest loss streak 2, and max drawdown is 2.0 R.
15. Given closed trades with R of −2.5, −2, −1, −0.3, 0, 1, 2.9 and 3, then the seven R distribution buckets hold 1, 1, 2, 1, 1, 1 and 1 trades from lowest to highest (a bucket includes its lower edge, so −2 falls in −2 to −1, −1 in −1 to 0, and 3 in 3 or more).
16. Given a closed trade without a stop, then it counts in trades, win rate and P&L but not in any R figure, and the page says how many trades had no stop.
17. Given open and planned trades in the filter, then no stat counts them, and the page says how many open trades were left out.
18. Given closed trades in a USD and a EUR portfolio, then net P&L, fees and profit factor show separately per currency, account % shows per portfolio, and win rate and R combine both.
19. Given a trade tagged "Breakout" and "Earnings", then it counts once under each tag in the by-tag breakdown, and the by-month and by-weekday breakdowns use the user's time zone.
20. Given a user with "hide dollar amounts" on, when they open `/stats`, `/journal`, `/trades` or the home page, then every money field is null in the DTOs and shows "Hidden", the page source has none of those numbers, and counts, win rate, profit factor, %, R and the R curve still show.
21. Given hide-$ on, when the user opens a trade with screenshots or the journal, then no image request is made until they press Show on a screenshot, which then loads that image only.
22. Given a trade whose owner hides amounts, when an admin opens its label and screenshot audit entries, then they see names and metadata only, no image data, and no money fields change in the existing redaction.
23. Given the same trade open in two tabs, when both save a label or screenshot change, then the second is refused with the "changed somewhere else" message.
24. Given a failure later in the same save as a label or screenshot change, when the transaction rolls back, then neither the change, the screenshot bytes nor any audit row remains.
25. Given 5,000 closed trades with 4 fills each for one user, when they open `/stats` with no filter, then it loads in under 2 seconds against the test database.
26. Given the nav menu, when a signed-in user views it, then "Journal" and "Stats" are there, and the home page shows this month's stats; anonymous users opening `/journal`, `/stats` or `/journal/labels` go to login.
27. Given the repo, when `dotnet build -warnaserror` and `dotnet test` run, then both pass, the architecture tests still pass, and no secret is committed.

## Test plan
- Domain.Tests: `LabelName` and `ScreenshotCaption` bounds and normalization (2, 3); `Trade.SetLabels` adds and removes only changes, enforces owner, 20-limit and no duplicates (1, 3); screenshot add, caption, move, remove, 10-limit, size bounds, deleted trade refused (6, 7, 8); `ScreenshotFormatDetector` on real PNG, JPEG and WebP headers and on GIF, SVG, text and empty input (7); `TradeOutcomes` (13); `JournalStatsCalculator` table tests for every figure: outcome counts and win rate, profit factor including no losses, R figures, median with odd and even counts, buckets and edges, streaks, max drawdown, holding-time averages, per-currency grouping, per-portfolio account %, breakdowns with multi-tag trades, month and weekday in a non-UTC time zone across a daylight saving change (13, 14, 15, 16, 17, 18, 19).
- Application.Tests (fakes): ownership for every new query and command, including Admin, label ids of another user in filters and in `SetTradeLabelsCommand` (9); find-or-create by normalized name (2); rename collision (4); delete removes links (5); upload refuses wrong format, oversize (reading stops at 5 MB + 1) and an 11th file (7); `JournalFilterApplier` for outcome, has-stop and computed sorts (11); close-date basis leaves out open and planned trades (12); stats mapper nulls every money field when hidden and fills them when not (20); screenshots deferred when hidden (21); version mismatch (23); validators (3).
- Infrastructure.Tests (Testcontainers Postgres): migration applies; unique and check constraints reject bad rows (2, 3, 7); `ListForJournalAsync` filters each field alone and combined, including setup ignoring case, AND on labels and both date bases with time zone edges (11, 12); trade loads never select the bytes (6); audit rows for label, link and screenshot changes with shared correlation id and no image data (1, 4, 5, 6, 8, 22); rollback removes everything (24); `xmin` conflict when labels or screenshots change in another context (23); stats query timing with 5,000 seeded trades (25).
- Web.Tests (bUnit): filter bar writes and reads the URL (11); label pickers suggest existing labels and create new ones (1, 2); screenshots section with placeholders and Show while hidden (21); stats page shows "Hidden" for null money and the numbers when not, per-currency tiles, empty state and the left-out lines (16, 17, 18, 20); labels page rename and delete confirmation (4, 5); journal cards; nav links and home page tiles (26). Endpoint tests with `WebApplicationFactory` for headers, 401, and 404 on another user's screenshot (9, 10).
- E2E (Playwright): tag a trade and add a mistake, filter by the tag on `/trades`, switch to `/journal` and `/stats` with the filter kept (1, 11); upload a screenshot, view it full size, delete it (6, 8); close a few trades and check the headline stats (13); turn on hide $ and check stats show "Hidden" and screenshots wait for Show (20, 21); a second user gets not found on the first user's screenshot URL (9); anonymous redirects (26).
- CI (27): existing workflow, no changes needed.

## Ordered task list
1. Add `LabelKind`, `LabelName`, `TradeLabel` and `Trade.SetLabels` with `TradeLabelLink`, with Domain tests.
2. Add `ScreenshotFormatDetector`, `ScreenshotCaption`, `TradeScreenshot`, `TradeScreenshotContent` and the `Trade` screenshot methods, with Domain tests.
3. Add `TradeOutcome` and `JournalStatsCalculator` with table-driven Domain tests.
4. Add the EF configurations, the `AddJournal` migration with indexes and check constraints, and schema tests.
5. Add `ITradeLabelRepository` and `TradeLabelRepository`, and the trade repository's label and screenshot loading and content methods, with tests.
6. Add `JournalFilter`, `ListForJournalAsync`, `SetupsForOwnerAsync` and `JournalFilterApplier`, move `ListMyTradesQuery` to the new filter, with tests.
7. Add the label commands and queries (set labels on a trade, create on save, rename, delete, list, setups), with tests.
8. Add the screenshot commands and `GetMyScreenshotQuery`, with tests.
9. Add `JournalStatsDto`, `JournalStatsMapper` with hide-$ handling, `GetMyJournalStatsQuery` and `ListMyJournalQuery`, with Application tests.
10. Add the Infrastructure audit tests for labels and screenshots, concurrency, rollback and the stats timing test, and list the new entity types in the audit viewer filter.
11. Add the screenshot endpoint with its headers and endpoint tests.
12. Add the shared filter bar with URL state and move `/trades` onto it, with the new columns and bUnit tests.
13. Add the tag and mistake pickers and the screenshots section to the trade detail page and the pickers to the new trade form, with bUnit tests.
14. Add the `/journal` page and the `/journal/labels` page, with bUnit tests.
15. Add the `/stats` page with tiles, charts and breakdowns, the nav links and the home page summary, with bUnit tests.
16. Add the E2E flows.

## Audit and hidden-$ summary
- Audited: label create, rename and delete; label link create and delete; screenshot create, caption and order changes, and delete. All in the same transaction as the change, with the owner on every row and one correlation id per user action. Image bytes are never written to audit JSON; screenshot rows hold format, size, hash, caption and order. Journal, stats and screenshot reads aren't audited.
- Hidden $: the stats DTO nulls net P&L, fees, average and largest win and loss in $, and the $ equity curve; journal cards and grid rows null P&L $ as today; breakdowns drop the $ column. Counts, win rate, profit factor, %, R, account %, streaks, drawdown in R and holding times still show. Screenshots aren't sent with the page while hidden and load one at a time on Show. Labels and setups have no money in them.

## Risks
- Computing stats on read loads every filtered trade with its fills and stops. Criterion 25 sets the bar at 5,000 trades in 2 seconds. If a user outgrows it, stored per-trade summaries (net P&L, R, close date) updated on each fill change are the next step, at the cost of keeping them in step.
- Outcome and has-stop filters and the P&L and R sorts run after the calculation, so the trades grid loads all matching trades before paging when one of them is used. Fine at journal sizes, but slower than SQL paging.
- Screenshots in PostgreSQL grow the database and its backups: 10 screenshots of 5 MB on 1,000 trades is up to 50 GB. Most chart screenshots are well under 1 MB. Moving bytes to object storage later only touches `TradeScreenshotContent` and its repository methods.
- Uploaded files keep their metadata, so a phone photo's JPEG could carry its location. Only the owner can open it, but stripping metadata needs an image library and is left out.
- A screenshot can show dollar amounts the app can't see. Deferring images while hidden reduces accidental exposure (for example when screen sharing), but pressing Show reveals whatever is in the image.
- Profit factor stays visible while amounts are hidden. It's a ratio, but together with win rate and a known average win it narrows what the dollar figures could be. The same is true of the visible % and R today.
- Blazor Server sends file uploads over the SignalR circuit. 5 MB per file is within what `InputFile` streams comfortably, but a slow connection can time out a large upload; the page shows the error and the user can retry.
- Free-text setups still allow near-duplicates ("ORB" and "Opening range"). Suggestions reduce this, and a managed setup list can come later.
- Deleting a label doesn't bump the version of the trades it was on, so a tab with that trade open can try to save the deleted label; it's refused as "That tag no longer exists." and the trade reloads.
