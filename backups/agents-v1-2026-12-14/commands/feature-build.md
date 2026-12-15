---
description: Build an approved plan with the developer agent, then verify it with the QA agent, looping on defects.
argument-hint: <feature-slug> [notes]
---
Build the approved plan for: $ARGUMENTS

The first word is the feature slug. Anything after it is extra guidance from me.

1. Log that I approved the plan:
   `python3 tools/agent-metrics/agentlog.py event --type intervention --feature <slug> --reason "plan approved"`
   (use `python` instead of `python3` if needed).
2. Make sure you are on branch `feature/<slug>` (create it from `main` if it doesn't exist).
3. Use the **developer** agent. Start its prompt with `Feature: <slug>`, point it at `docs/plans/<slug>.md`, and pass on my notes.
4. If the developer reports BLOCKED, stop and tell me why.
5. Use the **qa** agent with `Feature: <slug>`.
6. If QA reports FAIL, send its defect list back to the **developer** agent (again with `Feature: <slug>`), then run **qa** again. Do this at most 3 times. If it still fails, stop and tell me what is left.
7. When QA reports PASS, commit (including `metrics/agent-runs.jsonl`), push the branch and tell me it is ready for a pull request. Don't merge.
