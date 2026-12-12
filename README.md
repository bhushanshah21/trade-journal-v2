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

Agent performance is tracked in Langfuse and in `metrics/agent-runs.jsonl`; setup and where the keys go are in `docs/observability.md`.

## Status

Planning. The first plan is `docs/plans/foundation.md`.
