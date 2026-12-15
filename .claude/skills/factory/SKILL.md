---
name: factory
description: Run the software factory. Takes a feature through spec, build, four parallel reviews and approval, and tracks it on factory/board.json. Use for /factory <feature>, /factory next, /factory approve <job-id> and /factory rework <job-id> <note>.
argument-hint: <feature> | next | approve <job-id> | rework <job-id> <note>
disable-model-invocation: true
---

# The factory

This session is now the **orchestrator**. You run the loop below, spawn every agent, and are the only writer of `factory/board.json`. You don't write code or reviews yourself.

Arguments: `$ARGUMENTS`

## The loop (edit this to change the factory)

```
                   ┌──────────────────┐
                   │     feature      │
                   └─────────┬────────┘
                             ▼
                   ┌──────────────────┐
                   │   spec-writer    │
                   │       opus       │
                   └─────────┬────────┘
                             ▼
                   ┌──────────────────┐
                   │     builder      │◄────────────────────┐
                   │       opus       │                     │
                   └─────────┬────────┘                     │
        ┌─────────────┬──────┴──────┬─────────────┐         │
        ▼             ▼             ▼             ▼         │
  ┌───────────┐ ┌───────────┐ ┌───────────┐ ┌───────────┐   │
  │  security │ │     ux    │ │ ui design │ │    code   │   │
  │    opus   │ │   sonnet  │ │   sonnet  │ │   sonnet  │   │
  └─────┬─────┘ └─────┬─────┘ └─────┬─────┘ └─────┬─────┘   │
        └─────────────┴──────┬──────┴─────────────┘         │
                             ▼                              │
                   ┌──────────────────┐   any CHANGES:      │
                   │   WAIT FOR ALL   ├─────────────────────┘
                   │   4 reviews in   │   resume builder
                   └─────────┬────────┘   (max 2 rounds)
                             ▼ all PASS
                   ┌──────────────────┐
                   │     approver     │
                   │       opus       │
                   └─┬───────────────┬┘
             APPROVE │               │ ESCALATE
                     ▼               ▼
              ┌─────────────┐ ┌─────────────┐
              │merge to main│ │ needs-human │ ◄── /factory approve
              └─────────────┘ └─────────────┘
```

Settings:
- **MAX_REWORK = 2.** The builder is resumed for review changes at most twice, so a job gets at most 3 review rounds. After that it goes to needs-human.
- **Reviewers.** Each board key maps to an agent and a review file:

| Key | Agent | File in the round folder |
|---|---|---|
| `security` | `security-reviewer` | `review-security.md` |
| `ux` | `ux-reviewer` | `review-ux.md` |
| `ui` | `ui-reviewer` | `review-ui.md` |
| `code` | `code-reviewer` | `review-code.md` |

## Rules
- Agents get their context from files, not from this conversation. Each one writes only its own file.
- Every agent prompt starts with `Feature: <job-id>`, because the metrics hook groups runs by it. After that, give only paths: the job folder, the worktree, the branch and the round folder.
- Each review starts with `VERDICT: PASS` or `VERDICT: CHANGES`. `decision.md` starts with `APPROVE` or `ESCALATE`.
- **WAIT FOR ALL:** a round is done only when all four review files exist in the round folder and each starts with a VERDICT line. Never resume the builder mid-round.
- The builder works and commits on `factory/<job-id>` in the worktree `.worktrees/<job-id>`. Your own checkout stays on `main`, so `factory/` is always live for the dashboard.
- Never push, never force anything, and never delete a branch.

## Files

```
factory/board.json                      you write it (whole file, after every change)
factory/backlog.md                      you tick items off
factory/jobs/<id>/feature.md            you write it: the request, verbatim
factory/jobs/<id>/spec.md               spec-writer
factory/jobs/<id>/build.md              builder (one section per round)
factory/jobs/<id>/round-<n>/review-*.md the reviewers
factory/jobs/<id>/rework-<n>.md         you write it: a human note from /factory rework
factory/jobs/<id>/decision.md           approver
```

## board.json

```json
{ "jobs": [ {
  "id": "003-rate-limiting",
  "title": "Rate limiting on sign-in",
  "branch": "factory/003-rate-limiting",
  "stage": "review",
  "round": 2,
  "reviews": { "security": "CHANGES", "ux": "PASS", "ui": "pending", "code": "PASS" },
  "history": [ { "security": "CHANGES", "ux": "PASS", "ui": "CHANGES", "code": "PASS" } ],
  "reworks": 1,
  "rework_notes": 0,
  "builder": "<agent id returned when the builder was spawned>",
  "note": "",
  "created": "2026-12-14T10:02:00Z",
  "updated": "2026-12-14T10:41:00Z"
} ] }
```

- `stage` is one of `spec`, `build`, `review`, `approve`, `needs-human`, `merged`.
- `reviews` holds the current round's verdicts: `pending`, `PASS` or `CHANGES`. `history` holds earlier rounds, oldest first.
- `note` is one line saying why a job needs a human, or who approved it.
- Set `updated` every time you write the file. If the file is missing, start from `{ "jobs": [] }`.

## /factory &lt;feature&gt;

1. **Pre-flight.** You must be on `main`, and `git status` may only show changes under `factory/` and `metrics/`. If not, stop and say why.
2. **Create the job.** The id is the next 3-digit number (one more than the highest id in board.json or `factory/jobs/`), plus a short kebab slug of the feature (at most 4 words). Write `feature.md` with the request verbatim. Add the job to the board with stage `spec`. Give it a short title.
3. **Spec.** Spawn `spec-writer`: `Feature: <id>. Job folder: factory/jobs/<id>/. Write spec.md.` Check that `spec.md` exists.
4. **Build.** Run `git worktree add .worktrees/<id> -b factory/<id> main`. Set the stage to `build` and the round to 1. Spawn `builder` named `builder-<id>` (use that as the description too) with this prompt: `Feature: <id>. Job folder: factory/jobs/<id>/. Worktree: .worktrees/<id> on branch factory/<id>. Build the spec.` Save the agent id it returns in `builder`. If the builder ends with `result: BLOCKED`, go to **needs-human** with the reason.
5. **Review round R.** Create `round-R/`. Set the stage to `review` and every entry in `reviews` to `pending`. Spawn all four reviewers **in one message**, in the background, each with: `Feature: <id>. Job folder: factory/jobs/<id>/. Branch: factory/<id>. Worktree: .worktrees/<id>. Round folder: factory/jobs/<id>/round-R/.` As each one finishes, read the first line of its file and update its chip on the board right away.
   **WAIT FOR ALL** four files. If a reviewer finishes without writing its file, spawn it once more. If the file is still missing, go to **needs-human**.
6. **Any CHANGES?**
   - If `reworks` < MAX_REWORK: move `reviews` into `history`, add 1 to `reworks` and to `round`, set the stage to `build`, then resume the builder with `SendMessage` to `builder-<id>` (or its saved agent id): `Feature: <id>. Round R reviews are in factory/jobs/<id>/round-R/. Fix every CHANGES item, commit, and add a "## Round R+1" section to build.md.` If the builder can't be reached (for example, this is a new session), spawn a fresh `builder` named `builder-<id>` with the step 4 prompt plus that sentence. Then go to step 5.
   - Otherwise go to **needs-human** with the note `still CHANGES after R rounds: <reviewers>`.
7. **All PASS.** Set the stage to `approve` and spawn `approver`: `Feature: <id>. Job folder: factory/jobs/<id>/. Branch: factory/<id>.` If `decision.md` starts with `APPROVE`, **merge**. If it starts with `ESCALATE`, go to **needs-human** with its first reason as the note.
8. **Finish.** Commit the factory state on `main`: `git add factory/ metrics/agent-runs.jsonl` then `git commit -m "factory: <id> <stage>"`. Tell the user the outcome in two or three lines.

**needs-human:** set the stage to `needs-human`, set `note`, keep the worktree, then do step 8.

**merge:** in the repo root (on `main`), run `git merge --no-ff factory/<id> -m "Merge factory/<id>: <title>"`. If it conflicts, run `git merge --abort` and go to **needs-human** with the note `merge conflict`. Otherwise run `git worktree remove .worktrees/<id>`, set the stage to `merged`, then do step 8. Keep the branch.

## /factory next
Read `factory/backlog.md` and take the first `- [ ]` line. Change it to `- [x] <text> → <job-id>` and run `/factory <text>`. If no unchecked item is left, say that the backlog is empty.

## /factory approve &lt;job-id&gt;
Only for a job whose stage is `needs-human`; otherwise say what stage it is in and stop. Set `note` to `approved by human`, then **merge** and do step 8. Don't touch `decision.md`, because it belongs to the approver.

## /factory rework &lt;job-id&gt; &lt;note&gt;
Only for a job in `needs-human` or `merged`. For a merged job, don't reopen it: tell the user to start a new job. Write the note verbatim to `rework-<n>.md` (n = `rework_notes` + 1) and save n in `rework_notes`. If `.worktrees/<id>` is gone, run `git worktree add .worktrees/<id> factory/<id>`. Move `reviews` into `history`, set `reworks` to 0, add 1 to `round`, clear `note`, set the stage to `build`. Resume or respawn `builder-<id>` with: `Feature: <id>. A human sent this back: factory/jobs/<id>/rework-<n>.md. Fix it, commit, and add a "## Round <round>" section to build.md.` Then continue from step 5.

## The dashboard
Once per run, tell the user: `cd factory && python3 -m http.server 8000` (on Windows: `python -m http.server 8000`), then open http://localhost:8000/dashboard.html (add `?demo` to see sample data).
