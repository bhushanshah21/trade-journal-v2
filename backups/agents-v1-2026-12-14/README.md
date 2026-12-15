# Backup: agent pipeline v1 (2026-12-14)

A copy of the planner -> developer -> qa pipeline as it was on `main` at commit
`ed8bca0`, taken before the pipeline is reworked. The git tag
`agents-v1-pipeline` points at the same commit.

These files are kept outside `.claude/` on purpose, so Claude Code doesn't load
them as live agents, commands or hooks.

| File | Was at |
|---|---|
| `agents/planner.md`, `agents/developer.md`, `agents/qa.md` | `.claude/agents/` |
| `commands/*.md` (feature-plan, feature-build, feature-qa, log-intervention, agent-metrics) | `.claude/commands/` |
| `settings.json` (the metrics hooks) | `.claude/settings.json` |
| `tools/agentlog.py` | `tools/agent-metrics/agentlog.py` |
| `observability.md` | `docs/observability.md` |

## Restore

Copy the files back to where they were, or take them straight from the tag:

```
git checkout agents-v1-pipeline -- .claude/agents .claude/commands .claude/settings.json tools/agent-metrics/agentlog.py docs/observability.md
```

Keys for Langfuse stay in the gitignored `.claude/settings.local.json`; they're
not part of this backup.
