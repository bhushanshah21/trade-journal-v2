# QA report: foundation (re-verification after rework 2)

- Branch: `feature/foundation` (uncommitted working tree), checked against `docs/plans/foundation.md` and CLAUDE.md
- Date: 2026-12-12
- **Overall result: PASS**

Defect 6 is fixed. The loop-1 protections still hold: a demoted admin gets 403 and is refused commands, and an admin-locked user loses their session and is refused commands. The automatic lockout still refuses the sign-in form. All 15 acceptance criteria and the CLAUDE.md rules pass. No new defects were found.

## Build and tests

To save memory, each project was run on its own. Infrastructure and E2E ran with `-- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1`. Docker Compose was not running at the same time.

| Step | Result |
|---|---|
| `dotnet build TradeJournal.slnx -warnaserror --no-incremental` | ok, 0 warnings, 0 errors |
| Domain.Tests | 23 passed, 0 failed |
| Application.Tests | 52 passed, 0 failed |
| Architecture.Tests | 8 passed, 0 failed |
| Web.Tests (bUnit) | 17 passed, 0 failed |
| Infrastructure.Tests (Testcontainers) | 59 passed, 0 failed (55 delivered + 4 new QA) |
| E2E (Playwright, self-hosted) | 11 passed, 0 failed (10 delivered + 1 new QA) |
| **Total** | **170 passed, 0 failed** |

New QA tests in this pass:
- `tests/TradeJournal.Infrastructure.Tests/QaLockoutTests.cs` (4 tests)
- `tests/TradeJournal.E2E/QaLockoutFlowTests.cs` (1 test)

I checked the earlier QA tests (`QaEdgeCaseTests`, `QaReworkTests`, `QaRoleRevocationTests`). Their assertions have not been weakened.

## Defect 6: fix verification

| Check | Evidence | Result |
|---|---|---|
| Wrong passwords from an anonymous caller don't block a signed-in user's commands | `QaReworkTests.Anonymous_wrong_passwords_do_not_block_a_signed_in_users_commands` (failed before, passes now); `LockoutKindTests.An_automatic_lockout_keeps_live_sessions_working_...` (the only admin can still run `ListUsersQuery` and save settings) | PASS |
| The circuit is not signed out (`SessionValidator`) | `LockoutKindTests` (admin); `QaLockoutTests.An_automatic_lockout_keeps_a_regular_users_cookie_and_circuit_valid` (regular user) | PASS |
| Page loads keep working: the cookie's stamp check (`ValidationInterval = 0`) doesn't reject an automatically locked user | `QaLockoutTests.An_automatic_lockout_keeps_a_regular_users_cookie_and_circuit_valid` (`SignInManager.ValidateSecurityStampAsync` returns the user) | PASS |
| End to end in a browser: an attacker locks the form from a second browser, and the victim reloads `/settings`, toggles hide $, and the change sticks | `QaLockoutFlowTests.Wrong_passwords_from_another_browser_do_not_end_a_signed_in_users_session` | PASS |
| The automatic lockout still refuses the sign-in form, even with the right password, and the form shows "This account is locked." | `LockoutKindTests` (first test); `QaLockoutTests.A_correct_password_during_an_automatic_lockout_is_refused_...`; E2E `QaLockoutFlowTests` | PASS |

## Loop-1 protections: regression check

| Check | Evidence | Result |
|---|---|---|
| A demoted admin gets 403 on the next admin page load | E2E `QaRoleRevocationTests.A_demoted_admin_gets_403_on_the_next_admin_page_load` | PASS |
| A demoted admin with a stale Admin claim is refused admin commands at once | `QaReworkTests.A_demoted_admin_with_a_stale_admin_claim_is_refused_admin_queries_at_once`; `AccessRevocationTests` | PASS |
| An admin-locked user is signed out on the next page load | E2E `QaRoleRevocationTests.A_locked_user_is_signed_out_on_the_next_page_load`; `QaLockoutTests.An_admin_lock_rejects_the_old_cookie_on_the_next_page_load` | PASS |
| An admin-locked user is refused commands, even with a principal that has the current stamp, and the circuit ends | `LockoutKindTests.An_admin_lock_refuses_commands_and_ends_sessions_even_with_a_current_security_stamp` | PASS |
| The admin-lock end (`DateTimeOffset.MaxValue`) survives the PostgreSQL round trip | `LockoutKindTests.The_admin_lock_end_survives_the_database_round_trip`; `Only_a_max_value_lockout_end_counts_as_an_admin_lock` (5 cases, including a 50-year finite end, which is not counted as an admin lock) | PASS |
| An admin lock on top of an automatic lockout becomes a full lock. Further wrong passwords don't shorten it to a finite end. Unlock clears both, and the user can sign in again. | `QaLockoutTests.An_admin_lock_on_an_automatically_locked_user_becomes_a_full_lock_and_unlock_clears_both` | PASS |

Code review of the fix:
- `AdminLock` is in Infrastructure, so Application has no Identity reference.
- `UserAccessReader` and `SessionValidator` both use `AdminLock.IsActive`, and the Web revalidator only delegates to `SessionValidator`.
- `LockAsync` sets `LockoutEnabled`, writes `AdminLock.Until` and rotates the stamp.
- `UnlockAsync` clears the end and the failed-attempt count.
- The admin user list still shows an automatically locked user as locked, so the admin can clear the lockout early. This is reasonable.

## Acceptance criteria

| # | Criterion | Evidence | Result |
|---|---|---|---|
| 1 | `docker compose up` gives an app on :8080 with a migrated database, and the seeded admin can sign in | Checked by hand in the first pass; the compose files have not changed. The 11 E2E tests self-host the app, migrate on startup and seed the admin. | PASS |
| 2 | No seed password means no admin and a warning | `AdminSeederTests.Without_seed_password_no_admin_is_created_and_a_warning_is_logged` | PASS |
| 3 | Registration gives the User role only, with a Create row that has no secrets | `AuditInterceptorTests.Registering_a_user_writes_a_create_row_without_secrets`; `QaReworkTests.Self_registration_is_still_attributed_...`; E2E register flow | PASS |
| 4 | Login, Logout and LoginFailed rows record time, user or tried email, IP and correlation id | `AuthEventTests` (4); `QaEdgeCaseTests`; `QaReworkTests.Anonymous_failed_sign_in_still_writes_...` | PASS |
| 5 | Adding or removing Admin is applied and audited with the actor and the target | `UserAdminTests.Admin_grants_and_revokes_admin_and_both_are_audited_with_actor_and_target` | PASS |
| 6 | The only admin can't remove their own Admin role, and nothing changes | `UserAdminTests.Only_admin_cannot_remove_...`; `UserAdminRulesTests`; `QaEdgeCaseTests.Two_admins_...` | PASS |
| 7 | Target count 5 is saved with a SettingChanged row (3 to 5); 0 and 11 are refused | `AuditInterceptorTests.Changing_the_target_count_...`; `TradeTargetCountTests`; `AdminSettingsPageTests`; E2E `Admin_target_count_...` | PASS |
| 8 | Hide $ is saved for that user only and audited | `UserAdminTests.Hide_dollar_amounts_is_saved_for_the_current_user_only`; `PreferencesTests`; E2E `A_user_can_hide_dollar_amounts_and_it_sticks`; concurrent QA tests | PASS |
| 9 | A non-admin gets 403 and no data on `/admin/*` and on admin commands and queries | E2E `A_non_admin_gets_403_on_admin_pages`; `AuthorizationTests`; `QaRoleRevocationTests`; `QaReworkTests.A_demoted_admin_...` | PASS |
| 10 | Audit filters return matching rows, newest first, paged | `AuditQueryTests.Filters_page_and_sort_newest_first`; E2E filter flow | PASS |
| 11 | PostgreSQL rejects UPDATE, DELETE and TRUNCATE on `audit.audit_log` | `AuditLogAppendOnlyTests` | PASS |
| 12 | A rollback leaves no audit row | `AuditInterceptorTests.A_failure_later_in_the_same_save_rolls_back_the_audit_rows`; `QaReworkTests.Concurrent_first_time_..._over_many_attempts` | PASS |
| 13 | A `[Money]` field is null in the DTO and missing from the page when hidden, and shows otherwise | `AuditRedactionTests`; `MoneyRedactionTests`; `AuditEntryDialogTests` (bUnit markup) | PASS |
| 14 | Domain and Application reference no EF Core, Identity or MudBlazor | `DependencyRuleTests` (8). Application references only FluentValidation and DI abstractions. | PASS |
| 15 | Build and tests pass, and no secret is committed | 0 warnings; 170 of 170 tests pass. A scan of src, the compose file and `.env.example` found no credentials or Langfuse keys. | PASS |

## Project rules (CLAUDE.md)

| Rule | Result |
|---|---|
| Every create, update and delete writes an audit row with correct before and after values; audit rows are append-only | PASS. Lock and unlock go through `UserManager`, so the interceptor audits them. The database refuses UPDATE, DELETE and TRUNCATE on audit rows. |
| Hide $: no money reaches the browser | PASS. There are no money fields yet; redaction is in Application and checked in the bUnit markup. |
| Users can't reach other users' data; non-admins can't reach admin pages | PASS. Live roles and admin locks are checked on every command and query, on every page load, and in the circuit every minute. |
| No EF Core, Identity or MudBlazor in Domain or Application | PASS |
| Money uses decimal; no secrets committed | PASS. No `double` or `float` in src. |

## Failing tests

None.

## Defects

Defects 1 to 6 are fixed. No new defects were found.

## Observations (no change needed now)

- `AdminLock.IsActive` treats any lockout end at or after 9999-01-01 as an admin lock. Only `LockAsync` writes such a value, and Identity's automatic lockout is minutes long, so the two cannot be confused.
- From earlier passes, still open for a later milestone:
  - `LockUserHandler` has no last-admin guard, so admins can lock each other out.
  - The compose Postgres user is a superuser, so the append-only trigger could be disabled. A non-owner app role is recommended.
  - On a fresh database, the first migration logs a harmless EF "Failed executing DbCommand" message.
