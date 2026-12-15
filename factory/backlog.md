# Backlog

`/factory next` takes the first unchecked item, ticks it off, links the job id and runs it.
Write one feature per line, the way you would ask a developer for it.

<!-- Example:
- [ ] Add a tags filter to the trades list so I can see only trades tagged "breakout"
-->

- [x] Fix options defect D1 (docs/qa/options.md): Close as expired fails when an option trade has a fill dated after 4:00 PM New York on its expiration day, with a misleading error ("a sell can't come before the first buy" or "you can't sell more than you hold"). Date the expiry fill at the later of 4:00 PM New York and the last fill's time, so Close as expired works; keep it refused before the expiration date, and add tests for a late first buy and a late scale-in. → 001-options-expiry-late-fill
