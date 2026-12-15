# TradeJournal

A trading journal for stocks and single-leg options: portfolios, trades with scaling in and out, stops and targets, a full audit trail, and a mode that hides dollar amounts while still showing percentages.

Built with .NET 10 Blazor (interactive server), MudBlazor, PostgreSQL and clean architecture. See `CLAUDE.md` for the rules every change follows.

## Building it with the agents

This repo is built by three Claude Code agents in `.claude/agents/`: **planner**, **developer** and **qa**. Open Claude Code in the repo folder and use:

| Command | What it does |
|---|---|
| `/feature-plan <slug> <request>` | Logs the request and has the planner write `docs/plans/<slug>.md` for you to review |
| `/feature-build <slug>` | Builds the approved plan with the developer, then checks it with QA, looping on defects |
| `/feature-qa <slug>` | Runs QA only |
| `/log-intervention <slug> <reason>` | Records that you had to step in |
| `/agent-metrics [slug]` | Shows time, tokens, rework loops, interventions and lead time per feature |

You can also call an agent directly by name, for example: "Use the planner agent. Feature: portfolios. Plan portfolios with a starting balance." Type `/agents` to see them.

### The software factory

`/factory <feature>` runs a feature through a fixed loop: **spec-writer** writes `spec.md`, **builder** builds it on `factory/<job-id>`, then **security**, **ux**, **ui** and **code** reviewers check it in parallel. Any CHANGES verdict sends the job back to the same builder, at most twice. When every review passes, the **approver** merges to main or escalates to you. Other commands: `/factory next` (first unchecked item in `factory/backlog.md`), `/factory approve <job-id>`, `/factory rework <job-id> <note>`. The loop diagram and every rule are in `.claude/skills/factory/SKILL.md`.

Watch it live: `cd factory && python -m http.server 8000`, then open http://localhost:8000/dashboard.html (`?demo` shows sample data). Click a card to read its spec, build notes, reviews and decision.

Agent performance is tracked in Langfuse and in `metrics/agent-runs.jsonl`; setup and where the keys go are in `docs/observability.md`.

## Running it

### With Docker Compose

1. Copy `.env.example` to `.env` (it is gitignored) and replace every placeholder: the Postgres password and, if you want an admin created, `SEED_ADMIN_EMAIL` and `SEED_ADMIN_PASSWORD`.
2. Run `docker compose up --build`.
3. Open http://localhost:8080 and sign in as the seeded admin, or register a new account (new accounts get the `User` role).

The app container starts with `--migrate`, so the database is migrated on startup. If the seed values are missing, no admin is created and a warning is logged; nothing is ever seeded with a default password. Postgres is also published on `127.0.0.1:5433` (change it with `POSTGRES_PORT`).

### From the IDE or `dotnet run`

Start only the database with `docker compose up -d postgres`, then give the web project its secrets with user-secrets (never in `appsettings*.json`):

```
cd src/TradeJournal.Web
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5433;Database=tradejournal;Username=tradejournal;Password=<your .env password>"
dotnet user-secrets set "Seed:AdminEmail" "admin@example.com"
dotnet user-secrets set "Seed:AdminPassword" "<a strong password>"
dotnet run
```

In Development, migrations are applied at startup. Elsewhere, pass `--migrate` (or set `Database:MigrateOnStartup=true`).

### Migrations

Migrations live in `src/TradeJournal.Infrastructure/Persistence/Migrations`. Add one with the pinned local tool:

```
dotnet tool restore
dotnet ef migrations add <DescriptiveName> --project src/TradeJournal.Infrastructure --startup-project src/TradeJournal.Infrastructure --output-dir Persistence/Migrations
```

## Tests

```
dotnet build -warnaserror
dotnet test
```

Docker must be running: the Infrastructure and E2E tests start PostgreSQL 17 with Testcontainers. The E2E tests install Chromium through Playwright on first run and, by default, host the app themselves against a throwaway database. To run them against a running Compose stack instead, set `E2E_BASE_URL=http://localhost:8080`, `E2E_ADMIN_EMAIL` and `E2E_ADMIN_PASSWORD`.

| Project | What it covers |
|---|---|
| `TradeJournal.Domain.Tests` | Value objects and audit attribute discovery |
| `TradeJournal.Application.Tests` | Role guards, last-admin rule, validators, hide-$ redaction |
| `TradeJournal.Infrastructure.Tests` | Audit interceptor, append-only trigger, rollback, auth events, seeder, audit queries (Testcontainers) |
| `TradeJournal.Architecture.Tests` | The dependency rule |
| `TradeJournal.Web.Tests` | MudBlazor components with bUnit |
| `TradeJournal.E2E` | Register, sign in and out, audit viewer, 403s (Playwright) |

## Status

Milestone 1, foundation: solution skeleton, sign-in with Admin and User roles, the audit trail and its admin viewer, the admin target-count setting and the per-user "hide $" preference. See `docs/plans/foundation.md`.
