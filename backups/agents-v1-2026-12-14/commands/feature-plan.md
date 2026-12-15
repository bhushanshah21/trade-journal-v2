---
description: Start a feature. Logs the request, then has the planner agent write docs/plans/<slug>.md for review.
argument-hint: <feature-slug> <what you want built>
---
Feature request: $ARGUMENTS

The first word is the feature slug (lowercase, hyphens). The rest is the request.

1. Log the request so lead time can be measured. Run (use `python` instead of `python3` if that is what this machine has):
   `python3 tools/agent-metrics/agentlog.py event --type request --feature <slug> --reason "<the request, one line>"`
2. Use the **planner** agent. Start its prompt with the line `Feature: <slug>`, then the request in full.
3. Show me the planner's summary and any open questions. Stop there: I review the plan before anything is built.
