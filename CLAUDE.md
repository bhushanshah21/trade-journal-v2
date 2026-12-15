# TradeJournal

Trading journal web app: login, Admin/User roles, portfolios, trades (stocks and single-leg options, day or swing), a full audit trail, and a "hide $ amounts" mode that still shows percentages.

## Stack
- .NET 10, Blazor Web App (interactive server render mode)
- MudBlazor for all UI components
- PostgreSQL via EF Core (Npgsql); migrations live in Infrastructure
- ASP.NET Core Identity, email and password, with roles `Admin` and `User`. The first admin is seeded from configuration (user-secrets or environment variables, never the repo). No external sign-in or 2FA yet.
- xUnit + FluentAssertions for tests; Testcontainers (PostgreSQL) for integration tests; bUnit for components; Playwright for end-to-end
- Docker Compose for local run (app + postgres)

## Clean architecture
```
src/
  TradeJournal.Domain          entities, value objects, domain events, no dependencies
  TradeJournal.Application     use cases (commands/queries), interfaces, DTOs, validation
  TradeJournal.Infrastructure  EF Core DbContext, migrations, Identity, audit, external services
  TradeJournal.Web             Blazor UI (MudBlazor), DI composition root
tests/
  TradeJournal.Domain.Tests
  TradeJournal.Application.Tests
  TradeJournal.Infrastructure.Tests   (Testcontainers Postgres)
  TradeJournal.Web.Tests              (bUnit)
  TradeJournal.E2E                    (Playwright)
```
Dependency rule: Domain <- Application <- Infrastructure / Web. Domain and Application never reference EF Core, Identity or MudBlazor.

## Non-negotiable rules
- **Audit trail:** every create, update and delete of an audited entity writes an append-only `AuditLog` row (who, when, entity, key, action, before JSON, after JSON, correlation id) in the same transaction, via an EF Core `SaveChanges` interceptor. Logins, logouts, failed logins, role changes and admin setting changes are audited too. Audit rows are never updated or deleted by app code, and the database refuses it. Secrets (password hashes, security stamps, tokens) never go into before/after JSON. Admins see the audit trail in an admin viewer.
- **Hidden dollar amounts:** each user has a "hide $" setting. It is enforced server-side: when it is on, DTOs sent to the UI carry percentages, R-multiples and size as % of portfolio only; money fields are null. Never just hide them with CSS. Admins cannot see a user's hidden dollar amounts either, including in the audit viewer.
- **Authorization:** users only see their own portfolios and trades. Check ownership in the Application layer, not only in the UI.
- Money is `decimal`, never `double`. Store currency with amounts.
- Soft delete for portfolios and trades.
- No secrets in the repo; use user-secrets or environment variables.

## Domain decisions
- **Portfolio:** belongs to one user, has a name, currency and a starting balance (needed for % of portfolio figures).
- **Trade lifecycle:** Planned (optional: planned entry, stop and targets before entering) -> Open (first buy, or sell for a short; more entries scale in) -> Closed (each exit is a partial exit; closes when the position reaches zero).
- **Stop loss:** one active stop at a time. The initial stop is kept for risk and the R-multiple; every move (for example a trailing stop) is kept with its time.
- **Targets:** each target has a price and the % of the position to exit there (for example T1 50%, T2 30%, T3 20%); the %s can't add up to more than 100. The number of target rows is an admin setting, 1 to 10, default 3. Lowering it doesn't change existing trades. Changes to the setting are audited.
- **Trade fields:** portfolio, instrument (stock or option), symbol, long or short, day or swing, status, setup or strategy, planned entry, stop, targets, tags, notes, a 1 to 5 rating, mistakes and screenshots. Day vs swing is a label; it defaults to day when opened and closed the same day.
- **Fill fields:** side (buy or sell), quantity, price, fees, date and time.
- **Calculated:** average entry and exit, P&L in $ and %, R-multiple, risk as % of portfolio, position size as % of portfolio, holding time. With $ hidden, %, R and size still show.
- **Options (single-leg only; spreads come later):** underlying, call or put, strike, expiration, contracts, premium per contract, multiplier (default 100) and fees. Opened by buy-to-open or sell-to-open, with scaling in and out. Closed by closing fills, or by expiring worthless, assignment or exercise. Stop and targets are on the option premium by default, optionally on the underlying's price. P&L = (exit - entry) x contracts x multiplier, plus return on premium, R-multiple, days to expiry and holding time.
- Entry is manual; no CSV import and no live market prices yet.

## Workflow
planner -> developer -> qa. Each feature starts as a plan in `docs/plans/<feature>.md`, is built on a branch `feature/<feature>`, and is only done when the QA agent reports PASS. Every agent prompt starts with `Feature: <feature-slug>`, and every agent ends its reply with the `## Run summary` block defined in its agent file.

Slash commands:
- `/feature-plan <slug> <request>`: logs the request and runs the planner. Stop for review.
- `/feature-build <slug> [notes]`: logs the plan approval, runs developer then QA, loops on QA defects up to 3 times.
- `/feature-qa <slug>`: QA only.
- `/log-intervention <slug> <reason>`: records that a person had to step in.
- `/agent-metrics [slug]`: per-feature numbers.

Software factory (a second, more automated workflow): `/factory <feature>` runs spec-writer -> builder -> four parallel reviewers (security, ux, ui, code) -> approver, on branch `factory/<job-id>` in a worktree under `.worktrees/`, and merges to main locally on APPROVE (never pushes). The loop and commands are in `.claude/skills/factory/SKILL.md`; state and reports live in `factory/` (board.json, jobs/<id>/). The visual board is `factory/dashboard.html`.

## Observability
Agent runs are measured (time, tokens, results, rework loops, build and test failures, human interventions, lead time) and sent to Langfuse. See `docs/observability.md`. Each run appends one line to `metrics/agent-runs.jsonl`; only append to it, never rewrite it, and commit it with the feature. Langfuse keys come from environment variables or the gitignored `.claude/settings.local.json`, never from a committed file.
