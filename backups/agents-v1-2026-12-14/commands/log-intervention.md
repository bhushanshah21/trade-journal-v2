---
description: Record that the pipeline needed a person, with the reason, for the agent metrics.
argument-hint: <feature-slug> <reason>
---
Record a human intervention: $ARGUMENTS

The first word is the feature slug, the rest is the reason. Run:
`python3 tools/agent-metrics/agentlog.py event --type intervention --feature <slug> --reason "<reason>"`
(use `python` instead of `python3` if needed), then confirm in one line.
