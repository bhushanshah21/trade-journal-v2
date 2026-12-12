# Plan: portfolios

Status: draft for review. No application code is written until this plan is approved.
Depends on: `foundation` (built on `feature/foundation`, QA PASS). Build this on `feature/portfolios` after foundation is merged to `main`.

## Goal
Signed-in users create and manage their own portfolios. Each portfolio has a name, a currency and a starting balance. Users can rename a portfolio, change its starting balance or currency, delete it (soft delete) and restore it. Every change is in the audit trail, a user can never see or change another user's portfolio, and when "hide dollar amounts" is on, the starting balance never leaves the server.

## Assumptions and out of scope
Assumptions (defaults chosen; change any of them in review):
- **Ownership:** a portfolio belongs to the user who created it, for life. There is no sharing and no transfer.
- **Admins get no special access.** An admin sees and manages only their own portfolios, like any user. Admins see other users' portfolio changes only through the existing audit viewer, where hide-$ redaction applies.
- **Name:** required, trimmed, 1 to 100 characters, unique per user among portfolios that aren't deleted, compared case-insensitively. Deleted portfolios don't block a name.
- **Currency:** an ISO 4217 code from a fixed list in Domain: USD, EUR, GBP, INR, CAD, AUD, JPY, CHF, HKD, SGD. USD is preselected in the create dialog. Adding a currency later is a one-line change.
- **Currency can change** for now. The trades milestone adds the rule "the currency can't change once the portfolio has trades", because amounts would otherwise be relabelled.
- **Starting balance:** a `decimal` greater than 0 and at most 1,000,000,000, with no more decimal places than the currency allows (2 for most, 0 for JPY). Stored as `numeric(19,4)`. It must be above 0 because later risk % and position size % divide by it.
- **No "current balance" yet.** Current balance and return % come from trades, so they arrive with the trades milestone. A portfolio has no percentage fields in this milestone.
- **Soft delete:** sets `IsDeleted`, `DeletedAtUtc` and `DeletedByUserId`. Deleted portfolios are hidden everywhere by an EF Core global query filter. App code never hard-deletes a portfolio.
- **Restore:** the owner can restore a deleted portfolio from a "Show deleted" view. If an active portfolio already has that name, restore is refused with a message asking them to rename one first.
- **No limit** on the number of portfolios per user.
- **Another user's portfolio id** is treated as not found (404 style), not forbidden, so ids don't reveal that a portfolio exists.

Out of scope: trades and anything computed from them (current balance, P&L, return %), a default portfolio, archiving, sharing, notes or descriptions, deposits and withdrawals, currency conversion, CSV import, admin views of other users' portfolios.

## Domain changes
- `ISoftDeletable` (Domain/Common): `bool IsDeleted`, `DateTimeOffset? DeletedAtUtc`, `Guid? DeletedByUserId`. Trades will reuse it.
- `Currency` value object (Domain/Portfolios): `Code` (3 uppercase letters), `MinorUnits` (0 or 2). `Currency.FromCode(string)` throws `DomainException` for an unknown or malformed code. `Currency.Supported` lists the fixed set.
- `PortfolioName` value object: trims, rejects empty or over 100 characters.
- `Portfolio` entity, `IAuditable`, `IOwnedByUser`, `ISoftDeletable`:
  - `Id` (Guid, version 7, set in the constructor), `OwnerUserId`, `Name` (string), `CurrencyCode` (string), `StartingBalance` (decimal, `[Money]`), `CreatedAtUtc`, `UpdatedAtUtc`, plus the soft-delete fields.
  - Stored as plain columns so the audit interceptor, which writes scalar properties by name, captures every field and the `[Money]` redaction matches `StartingBalance` by name.
  - Constructor `Portfolio(Guid ownerUserId, PortfolioName name, Currency currency, decimal startingBalance, DateTimeOffset nowUtc)`.
  - Methods: `Rename(PortfolioName, now)`, `ChangeCurrency(Currency, now)`, `ChangeStartingBalance(decimal, now)`, `Delete(Guid byUserId, now)`, `Restore(now)`.
  - Invariants: owner id not empty; starting balance > 0, ≤ 1,000,000,000 and within the currency's decimal places (checked again when the currency changes); a deleted portfolio can't be edited or deleted again (`DomainException`); only a deleted portfolio can be restored; `OwnerUserId` has no setter after construction.
- `AuditAction` gains `Restore`.

## Application changes
- Interface `IPortfolioRepository` (Application/Portfolios): `ListForOwnerAsync(ownerId, includeDeleted)`, `GetForOwnerAsync(id, ownerId, includeDeleted)`, `NameInUseAsync(ownerId, name, exceptId)`, `AddAsync`, `SaveChangesAsync`. Every read takes the owner id; there is no method that reads a portfolio without one.
- DTO `PortfolioDto(Guid Id, string Name, string CurrencyCode, decimal? StartingBalance, bool AmountsHidden, bool IsDeleted, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, DateTimeOffset? DeletedAtUtc, uint Version)`. `Version` is the row's `xmin`, carried to the edit dialog and back.
- Mapping goes through one `PortfolioMapper` that reads the current user's hide-$ preference once per request and sets `StartingBalance = null` and `AmountsHidden = true` when it's on. No handler builds a `PortfolioDto` any other way.
- Queries (any signed-in user, own data only):
  - `ListMyPortfoliosQuery(bool IncludeDeleted = false)` → `IReadOnlyList<PortfolioDto>`, ordered by name.
  - `GetMyPortfolioQuery(Guid Id)` → `PortfolioDto`; `NotFoundException` if it's missing, deleted or someone else's.
  - `ListSupportedCurrenciesQuery` → codes for the dropdown.
- Commands (any signed-in user, own data only):
  - `CreatePortfolioCommand(string Name, string CurrencyCode, decimal StartingBalance)` → new id.
  - `UpdatePortfolioCommand(Guid Id, string Name, string CurrencyCode, decimal? StartingBalance, uint Version)`. `StartingBalance = null` means "leave unchanged"; the edit dialog sends null while amounts are hidden.
  - `DeletePortfolioCommand(Guid Id, uint Version)`.
  - `RestorePortfolioCommand(Guid Id)`.
- Validators (FluentValidation): name required and ≤ 100 after trimming; currency in the supported list; starting balance > 0, ≤ 1,000,000,000 and within the currency's decimal places (when given). Messages are written for the user, for example "Starting balance must be more than 0."
- Business rules in handlers: duplicate active name → `BusinessRuleException` ("You already have a portfolio named …"); restore into a name clash → same exception; editing a deleted portfolio → `NotFoundException`.
- Authorization: every request already requires a signed-in, unlocked user through `AuthorizationBehavior`. Ownership is enforced in the handlers by always passing `ICurrentUser.UserId` to the repository, never an id from the request. No `RequiresRole`; the Admin role grants nothing extra here.

## Infrastructure changes
- `PortfolioConfiguration`: table `portfolios`; `name` varchar(100); `currency_code` char(3); `starting_balance` numeric(19,4); `owner_user_id` foreign key to `users` with `ON DELETE RESTRICT`; PostgreSQL `xmin` as the concurrency token so two tabs can't silently overwrite each other; global query filter `!IsDeleted`.
- Indexes: `owner_user_id`; unique partial index on `(owner_user_id, lower(name)) WHERE is_deleted = false`, so the name rule holds even under a race. A unique-violation on save is turned into the same `BusinessRuleException`.
- Check constraints: `starting_balance > 0`; `currency_code ~ '^[A-Z]{3}$'`.
- `PortfolioRepository` implementing `IPortfolioRepository` with `IDbContextFactory`, using `IgnoreQueryFilters()` only when `includeDeleted` is true and always filtering by owner.
- Migration name: `AddPortfolios`.
- **Audit coverage:**
  - `Portfolio` is `IAuditable` and `IOwnedByUser`, so the existing interceptor writes `Create` with all fields, `Update` with only changed fields, `EntityType = "Portfolio"`, `EntityKey = Id` and `OwnerUserId` set, in the same transaction.
  - Small interceptor change: for an `ISoftDeletable` entity whose `IsDeleted` changes from false to true, the action is `Delete`; from true to false, it's `Restore`. Before and after JSON still show the changed fields. Real `EntityState.Deleted` stays `Delete`.
  - `StartingBalance` is `[Money]`, so the audit viewer already nulls it for owners who hide amounts. No change to the redactor is needed; a test proves it for `Portfolio`.
  - The audit viewer's action filter lists `Restore`.
- Concurrency conflicts surface as a `ConcurrencyException` in Application ("This portfolio was changed somewhere else. Reload and try again.").

## UI changes
- Route `/portfolios` (any signed-in user; anonymous users go to login). Nav link "Portfolios" with a wallet icon, above Settings.
- Page: `MudDataGrid` (client-side; one user's portfolios are a short list) with columns Name, Currency, Starting balance, Created, and row actions Edit and Delete. Empty state: "No portfolios yet" with a "New portfolio" button.
- "New portfolio" opens a `MudDialog` with `MudTextField` for name, `MudSelect` for currency and `MudNumericField<decimal>` for starting balance, showing the currency code as an adornment. Server validation messages appear on the fields.
- Edit uses the same dialog, prefilled from `GetMyPortfolioQuery`.
- Delete asks for confirmation through `IDialogService.ShowMessageBox` ("Delete Main account? You can restore it from Show deleted.") and then shows a snackbar.
- A "Show deleted" switch lists deleted portfolios greyed out with a Restore action and no Edit.
- Concurrency and business-rule errors show as a snackbar; `NotFoundException` shows "This portfolio no longer exists" and reloads the list.
- Role access: every signed-in user, Admin included, sees only their own portfolios.
- **Hidden $ behaviour (server-side):**
  - The list shows "Hidden" in the Starting balance column because the DTO field is null. The page never receives the value, so it isn't in the circuit's rendered output or in memory on the client.
  - The edit dialog shows the starting balance field read-only with "Hidden. Turn off Hide dollar amounts in Settings to change it." and sends `StartingBalance = null`, so the stored value is kept.
  - The create dialog still takes a starting balance, because the user is typing their own number. After save, it's hidden like any other.
  - No percentages exist on a portfolio yet, so nothing else changes.

## Acceptance criteria
1. Given a signed-in user, when they create a portfolio with name "Main", currency USD and starting balance 25,000.00, then it appears in their list with those values, and an audit `Create` row exists with `EntityType = Portfolio`, their user id as actor and owner, and all fields in after JSON.
2. Given a create request with an empty name, a name over 100 characters, an unsupported currency, a balance of 0 or less, a balance over 1,000,000,000, or 3 decimal places (or any decimals for JPY), when it's sent, then it's rejected with a field-level message and nothing is saved or audited.
3. Given a user who already has an active portfolio "Main", when they create or rename another to "main" (any case, surrounding spaces ignored), then it's refused with "You already have a portfolio named Main", including when two requests race (the unique index catches it).
4. Given a user with a deleted portfolio "Main", when they create a new "Main", then it succeeds.
5. Given a user's portfolio, when they change its name and starting balance, then it's saved, `UpdatedAtUtc` moves, and one audit `Update` row holds only the changed fields plus the key in before and after JSON.
6. Given user A's portfolio, when user B (including a user in the Admin role) lists, gets, updates, deletes or restores it by id, then B's list doesn't contain it and every by-id request fails as not found, with nothing changed or audited.
7. Given a user's portfolio, when they delete it, then it disappears from the list, the row still exists with `is_deleted = true`, `DeletedAtUtc` and `DeletedByUserId` set, and an audit row with action `Delete` is written. No SQL `DELETE` is issued.
8. Given a deleted portfolio, when the owner turns on "Show deleted" and restores it, then it's back in the list and an audit row with action `Restore` is written. If an active portfolio already has that name, restore is refused with a message and nothing changes.
9. Given a deleted portfolio, when an update or a second delete is sent for it, then it fails as not found.
10. Given a user with "hide dollar amounts" on, when they list or get portfolios, then `StartingBalance` is null and `AmountsHidden` is true in every DTO, and the rendered page shows "Hidden" and not the number. With hiding off, the number shows.
11. Given a user with hiding on, when they edit only the name, then the starting balance in the database is unchanged, and the audit `Update` row doesn't contain `StartingBalance`.
12. Given a portfolio whose owner hides amounts, when an admin opens its audit entries, then `StartingBalance` is null in before and after JSON and not rendered. When the owner turns hiding off, the admin sees the value.
13. Given the same portfolio open in two tabs, when both save edits, then the second save is refused with the "changed somewhere else" message and the first save stands.
14. Given an audited portfolio change and a failure later in the same save, when the transaction rolls back, then neither the portfolio change nor its audit row remains.
15. Given the nav menu, when a signed-in user views it, then "Portfolios" is there; anonymous users opening `/portfolios` go to login.
16. Given the repo, when `dotnet build -warnaserror` and `dotnet test` run, then both pass, the architecture tests still pass, and no secret is committed.

## Test plan
- Domain.Tests: `Currency` (known, unknown, lowercase input, minor units) (2); `PortfolioName` trimming and length (2); `Portfolio` invariants: balance bounds and decimal places, including after a currency change to JPY (2); delete and restore state rules (7, 8, 9); owner can't change.
- Application.Tests (fakes): validators (2); duplicate name on create, rename and restore (3, 8); ownership: B can't reach A's portfolio through any request, including as Admin (6); mapper nulls the balance when hiding is on and not when off (10); update with null balance keeps the stored value (11); deleted portfolio not found for edit (9).
- Infrastructure.Tests (Testcontainers Postgres): create, update, delete, restore audit rows with correct action, owner and JSON (1, 5, 7, 8, 11); soft delete issues no SQL `DELETE` and the row stays (7); global filter hides deleted rows and `includeDeleted` shows them (7, 8); partial unique index blocks a racing duplicate and allows a name reused after delete (3, 4); check constraints reject bad balance and currency at the database (2); `xmin` concurrency conflict (13); rollback leaves neither row (14); audit redaction of `Portfolio.StartingBalance` with hiding on and off (12); migration applies on an empty database.
- Web.Tests (bUnit): list renders "Hidden" when `AmountsHidden` is true and the number when false (10); edit dialog shows the read-only hidden field and sends null (11); validation messages on the dialog fields (2); empty state; nav link present (15).
- E2E (Playwright): create, edit, delete, show deleted, restore as one user, then the admin sees Create, Update, Delete and Restore rows in `/admin/audit` (1, 5, 7, 8); second user can't see the first user's portfolio and gets not found on its id (6); turn on hide $, `/portfolios` shows "Hidden" and the page source doesn't contain the balance (10); anonymous user redirected to login (15).
- CI (16): existing workflow, no changes needed.

## Ordered task list
1. Add `ISoftDeletable`, `Currency`, `PortfolioName` and their Domain tests.
2. Add the `Portfolio` entity with its invariants and Domain tests.
3. Add `AuditAction.Restore` and the interceptor's soft-delete mapping (`Delete` and `Restore`), with Infrastructure tests using the existing test entity setup.
4. Add `PortfolioConfiguration`, the `AddPortfolios` migration with indexes and check constraints, and the migration and constraint tests.
5. Add `IPortfolioRepository` and `PortfolioRepository` with the owner filter, global query filter and unique-violation handling, and their tests.
6. Add `PortfolioDto`, `PortfolioMapper` with hide-$ handling, and the list and get queries with Application tests.
7. Add the create command, validator and duplicate-name rule, with tests.
8. Add the update command (null balance keeps the value, `Version` checked) and the concurrency exception, with tests.
9. Add the delete and restore commands, with tests.
10. Add the Infrastructure audit tests for the portfolio lifecycle, redaction and rollback.
11. Add the `/portfolios` page, the create and edit dialog, delete confirmation and the nav link, with bUnit tests.
12. Add "Show deleted" and restore to the page, plus `Restore` in the audit viewer's action filter, with bUnit tests.
13. Add the E2E flows.

## Audit and hidden-$ summary
- Audited: portfolio create, update (changed fields only), soft delete (`Delete`) and restore (`Restore`), in the same transaction as the change, with the owner recorded so redaction works.
- Hidden $: `StartingBalance` is `[Money]`. It's null in every `PortfolioDto` and in audit JSON while the owner hides amounts, enforced in Application, not in the page. The edit dialog can't change it while hidden. Portfolios have no percentage fields yet.

## Risks
- The global query filter can hide deleted rows from code that needs them (restore, the unique index check). Only the repository calls `IgnoreQueryFilters()`, and tests cover both paths.
- Treating an `IsDeleted` flip as `Delete` in the interceptor changes audit output for every future `ISoftDeletable` entity. That's intended for trades, but the trades plan should confirm it.
- The concurrency check only works if `Version` really goes from the DTO to the dialog and back into the command; the handler sets it as the original value before saving. The two-tab test (13) guards this.
- Allowing currency changes now means the trades milestone must add the "no change once trades exist" rule before any trade is saved.
- Case-insensitive uniqueness uses `lower(name)`, which is fine for the supported languages but not a full Unicode case fold.
