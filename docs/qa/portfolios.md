# QA report: portfolios

- Branch: `feature/portfolios`, checked against `docs/plans/portfolios.md` and CLAUDE.md
- Date: 2026-12-12
- **Overall result: PASS, with the browser (E2E) suite not run in this environment**

All 16 acceptance criteria are covered by passing Domain, Application, Infrastructure (Testcontainers Postgres) and bUnit tests. The four new Playwright flows compile, but this environment can't download Chromium, so no E2E test ran here, old or new. Run `dotnet test tests/TradeJournal.E2E` locally before merging. No defects are open.

## Build and tests

| Step | Result |
|---|---|
| `dotnet build TradeJournal.slnx -warnaserror --no-incremental` | ok, 0 warnings, 0 errors |
| Domain.Tests | 70 passed, 0 failed |
| Application.Tests | 88 passed, 0 failed |
| Architecture.Tests | 8 passed, 0 failed |
| Web.Tests (bUnit) | 26 passed, 0 failed |
| Infrastructure.Tests (Testcontainers) | 81 passed, 0 failed |
| E2E (Playwright) | not run: Chromium download is blocked here (same for the 11 existing flows on `main`) |
| **Total run** | **273 passed, 0 failed** |

Smoke run: the app started against an empty Postgres 17 database, applied `InitialIdentityAndAudit` and `AddPortfolios`, and created the `portfolios` table with the partial unique index `ux_portfolios_owner_lower_name_active`, both check constraints and the owner foreign key. An anonymous request to `/portfolios` returned 302 to `/account/login?ReturnUrl=%2Fportfolios`.

## Acceptance criteria

| # | Criterion | Evidence | Result |
|---|---|---|---|
| 1 | Create shows in the list, `Create` audit row with actor, owner and full after JSON | `PortfolioRequestTests.Create_stores_the_portfolio_for_the_signed_in_user_and_list_returns_it`; `PortfolioLifecycleTests.Create_update_delete_and_restore_are_each_audited_...`; bUnit `Creating_a_valid_portfolio_adds_it_to_the_list` | PASS |
| 2 | Bad name, currency, balance bounds and decimals rejected per field, nothing saved | `PortfolioRequestTests.Invalid_creates_are_rejected_...`, `An_unknown_currency_with_extra_decimals_...`; Domain `CurrencyAndNameTests`, `PortfolioTests`; `PortfolioSchemaTests.Check_constraints_reject_...`; bUnit `Creating_with_invalid_values_shows_messages_...` | PASS |
| 3 | Duplicate active name (any case, trimmed) refused on create and rename, also when racing | `PortfolioRequestTests.A_duplicate_active_name_is_refused_on_create` / `_on_rename`; `PortfolioLifecycleTests.Racing_creates_with_the_same_name_...` (6 parallel creates, one wins), `A_duplicate_caught_only_by_the_unique_index_...` | PASS |
| 4 | Name of a deleted portfolio can be reused | `PortfolioRequestTests.A_name_used_only_by_a_deleted_portfolio_is_free`; `PortfolioLifecycleTests.A_name_freed_by_a_delete_...`; `PortfolioSchemaTests.The_unique_index_ignores_case_and_deleted_rows_...` | PASS |
| 5 | Edit saves, moves `UpdatedAtUtc`, one `Update` row with only changed fields plus key | `PortfolioRequestTests.Update_saves_the_changes_and_moves_updated_at`, `An_update_that_changes_nothing_saves_nothing`; `PortfolioLifecycleTests` lifecycle test | PASS |
| 6 | Another user, including an admin, can't list, get, update, delete or restore it; nothing changes or is audited | `PortfolioOwnershipTests` (3 tests); `PortfolioLifecycleTests.Another_user_or_an_admin_cant_reach_...` | PASS |
| 7 | Delete is soft: row stays with delete fields, `Delete` audit row, no SQL `DELETE` | `PortfolioLifecycleTests.Delete_keeps_the_row_..._never_issues_a_sql_delete` (checks EF's command log); `SoftDeleteAuditTests`; bUnit `Deleting_asks_first_and_then_soft_deletes` | PASS |
| 8 | Show deleted and restore, `Restore` audit row; restore into a name clash refused | `PortfolioRequestTests.Delete_soft_deletes_and_restore_brings_it_back`, `Restore_is_refused_when_an_active_portfolio_has_the_name`; `PortfolioLifecycleTests`; bUnit `Show_deleted_lists_...`, `A_restore_into_a_name_clash_...`; `AuditActionsTests` (filter lists Restore) | PASS |
| 9 | Update or second delete of a deleted portfolio is not found | `PortfolioRequestTests.A_deleted_portfolio_is_not_found_for_get_update_or_a_second_delete` | PASS |
| 10 | Hide $ on: DTO balance null, `AmountsHidden` true, page shows "Hidden" and no number; off shows it | `PortfolioRequestTests.Hide_dollar_amounts_nulls_the_balance_in_every_dto`, `With_hiding_off_the_balance_is_sent`; bUnit `With_hiding_on_the_list_says_hidden_and_the_number_is_not_in_the_markup`, `Balances_are_shown_...` | PASS |
| 11 | Hide $ on, rename keeps the stored balance and the audit row has no `StartingBalance` | `PortfolioRequestTests.An_update_without_a_balance_keeps_the_stored_balance`; `PortfolioLifecycleTests.With_hiding_on_a_rename_keeps_the_balance_...`; bUnit `With_hiding_on_the_edit_dialog_...` | PASS |
| 12 | Admin audit view redacts `StartingBalance` while the owner hides amounts, shows it when off | `PortfolioLifecycleTests.The_admin_audit_viewer_redacts_the_balance_while_the_owner_hides_amounts` | PASS |
| 13 | Two tabs: second save refused with "changed somewhere else", first stands | `PortfolioLifecycleTests.Two_tabs_saving_the_same_version_...`, `A_change_between_load_and_save_is_caught_by_the_row_version`; `PortfolioRequestTests.A_stale_version_is_refused_as_changed_elsewhere` | PASS |
| 14 | Failure later in the save rolls back both the change and its audit row | `PortfolioLifecycleTests.A_failure_later_in_the_same_save_rolls_back_...` | PASS |
| 15 | Nav link for signed-in users; anonymous `/portfolios` goes to login | bUnit `NavMenuTests`; smoke run (302 to login); E2E `Anonymous_visitors_opening_portfolios_...` written, not run | PASS |
| 16 | Build with `-warnaserror` and tests pass, architecture tests pass, no secret committed | Table above; `PortfolioSchemaTests.The_model_matches_the_migrations`; diff scanned for keys and passwords, none found | PASS (E2E not run here) |

## CLAUDE.md rules

| Rule | Check | Result |
|---|---|---|
| Audit every create, update and delete | Interceptor maps soft delete to `Delete` and un-delete to `Restore`; lifecycle test checks all four rows | PASS |
| Hide $ enforced server-side | `PortfolioMapper` nulls the balance and fails closed with no user; update with null balance keeps the stored value | PASS |
| Ownership checks in Application | Every handler loads by owner id from `ICurrentUser`; requests carry no owner id | PASS |
| Dependency rule | Architecture.Tests 8 passed | PASS |
| Decimal money | `numeric(19,4)`, `decimal` throughout; currency minor units enforced | PASS |
| Soft delete | Global query filter plus `IgnoreQueryFilters` only for "Show deleted" | PASS |
| No secrets in repo | None in the diff | PASS |

## Deviations from the plan (accepted)

- `IPortfolioRepository` uses `FindActiveNameAsync` (returns the stored name for the message), a synchronous `Add` and `GetForUpdateAsync`, instead of `NameInUseAsync` and `AddAsync`.
- Restoring a portfolio that isn't deleted is a business-rule error ("This portfolio isn't deleted.").
- Business-rule and concurrency errors in the dialog show as a snackbar and leave the dialog open; field errors show on the fields.
- "Not found on its id" can't be reached through the UI, so the E2E flow checks only that the other user's list doesn't show it; the by-id check is covered by the integration tests.

## Defects

None open.
