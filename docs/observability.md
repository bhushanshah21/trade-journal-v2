# Agent observability

Every feature goes planner -> developer -> qa. This setup measures how each agent performs so the pipeline can be made more automatic over time.

## What is measured

| Measure | Where it comes from |
|---|---|
| Time per agent run | Claude Code hooks around each `planner`, `developer` and `qa` call |
| Tokens per run | The agent call's usage, from the same hook |
| Cost per run | Langfuse, from the tokens (see "Cost" below) and the plugin's own traces |
| Human interventions, with a reason | `/feature-build` logs "plan approved"; a planner `NEEDS_INPUT` or developer `BLOCKED` result is logged automatically; anything else with `/log-intervention` |
| QA rework loops and first-try pass | Each QA `FAIL` is one loop back to the developer |
| Build and test failures | The `build:` and `tests_failed:` lines of each agent's run summary |
| Where a feature is stuck | The last agent run of a feature that hasn't merged |
| Lead time | From the request (`/feature-plan`) to the merged PR |

## How it works

1. **Langfuse plugin (session traces).** The `langfuse-observability` Claude Code plugin traces every Claude Code session: prompts, tool calls, subagents, tokens and cost. It is installed per machine, not in this repo.
2. **Pipeline hook (agent runs).** `.claude/settings.json` registers `PreToolUse` and `PostToolUse` hooks on the agent tool. They run `tools/agent-metrics/agentlog.py`, which:
   - appends one JSON line per run to `metrics/agent-runs.jsonl` (feature, agent, start, end, duration, result, build, tests, tokens);
   - sends the same run to Langfuse as a trace named `<agent> run`, in the session `feature:<slug>`, tagged `agent:<name>`, `feature:<slug>` and `result:<result>`, with scores `duration_s`, `qa_pass`, `build_ok` and `tests_failed`.
   The hook never fails or blocks Claude Code; errors go to `.claude/state/agentlog-errors.log`.
3. **Events.** Requests and interventions are logged by the slash commands, or by hand:
   `python3 tools/agent-metrics/agentlog.py event --type intervention --feature <slug> --reason "..."`.
   Interventions show in Langfuse with the tag `human-intervention` and the score `human_intervention`.
4. **Merge.** `.github/workflows/agent-lead-time.yml` runs when a `feature/<slug>` PR merges and sends a `feature merged` trace with the score `lead_time_h`. It needs the Langfuse keys as repository secrets; without them it does nothing.

The log file is committed with each feature branch, so the numbers survive without Langfuse. `python3 tools/agent-metrics/agentlog.py report` (or `/agent-metrics`) prints them per feature. Lines are only ever appended; `.gitattributes` uses a union merge for it so parallel branches don't conflict on local merges.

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

   That file is gitignored. The metrics script reads the keys from the environment first and then from this file, so it works the same in a plain terminal and inside Claude Code. (Claude Code also passes the file's `env` values to the hooks it runs; if Claude Code was already open when you saved the file, restart it.) Setting the same three as Windows user environment variables also works; open a new terminal afterwards.
3. **Check.** From the repo folder, in any terminal:
   ```
   python tools/agent-metrics/agentlog.py check-langfuse
   ```
   It says, for each key, whether it was found and where (environment or `.claude/settings.local.json`), then whether Langfuse accepts the keys. It sends no data. Inside Claude Code you can run the same thing as `!python tools/agent-metrics/agentlog.py check-langfuse`.

   If it says a key is "not set", the file is missing, in the wrong folder (it must be `.claude/settings.local.json` inside the repo, not in your home folder), or isn't valid JSON; the output says which. If it says the key "still holds the example placeholder", replace the `pk-lf-...` and `sk-lf-...` example values with your real keys.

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

- No line in `metrics/agent-runs.jsonl` after an agent run: check `.claude/state/agentlog-errors.log`, and that `python3` or `python` runs in Git Bash.
- Lines but nothing in Langfuse: run `check-langfuse` (step 3 above); "not set" or "placeholder" means the keys aren't being read, and a 401 means wrong keys or the wrong region (US keys need the `us.` URL).
- Plugin traces missing: see `~/.claude/state/langfuse_hook.log`.
