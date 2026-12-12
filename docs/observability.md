# Agent observability

Every feature goes planner -> developer -> qa. This setup measures how each agent performs so the pipeline can be made more automatic over time.

## What is measured

| Measure | Where it comes from |
|---|---|
| Time per agent run | The agent's own transcript: first to last entry |
| Tokens per run | The same transcript: input, output, cache read and cache write tokens of every model call |
| Cost per run | Langfuse, from the tokens (see "Cost" below) and the plugin's own traces |
| Human interventions, with a reason | `/feature-build` logs "plan approved"; a planner `NEEDS_INPUT` or developer `BLOCKED` result is logged automatically; anything else with `/log-intervention` |
| QA rework loops and first-try pass | Each QA `FAIL` is one loop back to the developer |
| Build and test failures | The `build:` and `tests_failed:` lines of each agent's run summary |
| Where a feature is stuck | The last agent run of a feature that hasn't merged |
| Lead time | From the request (`/feature-plan`) to the merged PR |

## How it works

1. **Langfuse plugin (session traces).** The `langfuse-observability` Claude Code plugin traces every Claude Code session: prompts, tool calls, subagents, tokens and cost. It is installed per machine, not in this repo.
2. **Pipeline hook (agent runs).** `.claude/settings.json` runs `tools/agent-metrics/agentlog.py hook` after each agent tool call (`PostToolUse`), when a subagent stops (`SubagentStop`) and when Claude finishes a reply (`Stop`). Each time, the script reads the subagent transcripts Claude Code keeps in `~/.claude/projects/<project>/<session>/subagents/` and records every `planner`, `developer` or `qa` run that has finished and isn't in the log yet. Reading the transcript is what makes background agents work: their tool call returns as soon as they are launched, so the result only exists once the agent hands back its report. For each run the script:
   - appends one JSON line to `metrics/agent-runs.jsonl` (feature, agent, agent id, start, end, duration, result, build, tests, tokens, tool uses, model);
   - sends it to Langfuse over OpenTelemetry (`/api/public/otel/v1/traces`) as a trace named `<agent> run` in the session `feature:<slug>`, tagged `agent:<name>`, `feature:<slug>` and `result:<result>`, with the prompt as input, the agent's report as output and a generation carrying the model and token usage;
   - sends the scores `duration_s`, `qa_pass`, `build_ok` and `tests_failed` to `/api/public/scores`;
   - logs an intervention automatically when the result is `BLOCKED` or `NEEDS_INPUT`, unless one was already logged for that stop.
   Trace, span and score ids are derived from the run, so sending a run again updates it rather than duplicating it. The hook never fails or blocks Claude Code; errors, including Langfuse rejections, go to `.claude/state/agentlog-errors.log`.

   If a run was missed (for example the hook wasn't set up in that session), `python3 tools/agent-metrics/agentlog.py sync` records it from the transcripts later; `--session <id>` limits it to one session.
3. **Events.** Requests and interventions are logged by the slash commands, or by hand:
   `python3 tools/agent-metrics/agentlog.py event --type intervention --feature <slug> --reason "..."`.
   Interventions show in Langfuse with the tag `human-intervention` and the score `human_intervention`.
4. **Merge.** `.github/workflows/agent-lead-time.yml` runs when a `feature/<slug>` PR merges and sends a `feature merged` trace with the score `lead_time_h`. It needs the Langfuse keys as repository secrets; without them it does nothing.

The log file is committed with each feature branch, so the numbers survive without Langfuse. `python3 tools/agent-metrics/agentlog.py report` (or `/agent-metrics`) prints them per feature. Lines are only ever appended. A wrong line is retired by appending a `void` record that names its `ts` (`agentlog.py void --ts <ts> --reason "..."`), and the report and Langfuse skip it; `.gitattributes` uses a union merge for it so parallel branches don't conflict on local merges.

The feature is taken from the `Feature: <slug>` line at the top of each agent prompt, then from the agent's run summary, then from the `feature/<slug>` branch name.

## Where the Langfuse keys go

Make a new key pair in Langfuse (Settings > API Keys) and don't reuse one that was ever pasted in a chat. Never commit keys.

### Your machine (Windows)

1. **Plugin.** In a terminal:
   ```
   claude plugin marketplace add langfuse/Claude-Observability-Plugin
   claude plugin install langfuse-observability@langfuse-observability
   ```
   Then, inside Claude Code, run `/plugin configure langfuse-observability@langfuse-observability` and enter the public key, the secret key and `https://us.cloud.langfuse.com` when it asks. The plugin keeps the secret key in your system's credential store, not in a file. The plugin needs `uv` (or Python 3.10+) on PATH.
2. **Pipeline hook.** Copy `.claude/settings.local.json.example` to `.claude/settings.local.json` in the repo folder and fill in:
   - `LANGFUSE_PUBLIC_KEY`: the public key (`pk-lf-...`)
   - `LANGFUSE_SECRET_KEY`: the secret key (`sk-lf-...`)
   - `LANGFUSE_BASE_URL`: `https://us.cloud.langfuse.com`

   That file is gitignored. Claude Code passes its `env` values to the hook. (Setting the same three as Windows user environment variables also works.)
3. **Check.** `python tools/agent-metrics/agentlog.py check-langfuse` says whether the keys are found and accepted, then sends one small test trace (session `agentlog-check`) to prove that ingestion works.

### GitHub (lead time on merge)

In the repo on GitHub, Settings > Secrets and variables > Actions:
- Secrets: `LANGFUSE_PUBLIC_KEY`, `LANGFUSE_SECRET_KEY`
- Variable (optional): `LANGFUSE_BASE_URL`, default `https://us.cloud.langfuse.com`

### Cloud Claude sessions

A cloud session has neither your plugin nor your local settings file, so it sends nothing to Langfuse and only writes `metrics/agent-runs.jsonl`. To trace cloud runs too, add the same three `LANGFUSE_*` variables to the cloud environment's environment variables in Claude Code on the web, never to a file in the repo.

## Reading it in Langfuse

- **Sessions:** one per feature (`feature:<slug>`); open one to see every agent run, intervention and the merge in order.
- **Traces filtered by tag:** `agent:developer` shows all developer runs; `human-intervention` shows every time a person was needed; `result:fail` shows failed runs.
- **Scores:** chart `duration_s` by agent, the average of `qa_pass` for the first-try pass rate, `lead_time_h` over time.
- **Cost:** the plugin's traces carry cost per model call. The pipeline traces carry tokens on a generation whose model is the agent's `model:` alias (for example `opus`); to see cost on those too, add a model definition with that name and its price in Langfuse (Settings > Models).

## If nothing shows up

- No line in `metrics/agent-runs.jsonl` after an agent run: check `.claude/state/agentlog-errors.log`, and that `python3` or `python` runs in Git Bash. A background agent's line appears when it finishes, not when it starts. `agentlog.py sync` catches up on anything missed.
- Lines but nothing in Langfuse: run `check-langfuse`; a 401 means wrong keys, and a wrong region gives 401 too (US keys need the `us.` URL). Rejected sends are in `.claude/state/agentlog-errors.log`. Then `agentlog.py resend-events` sends requests, interventions and merges again.
- Langfuse Cloud removed its old `/api/public/ingestion` API for traces on 2026-11-16 (it still answers, with HTTP 207, but drops everything except scores). This script uses the OpenTelemetry endpoint instead; don't go back to the old one.
- Plugin traces missing: see `~/.claude/state/langfuse_hook.log`.
