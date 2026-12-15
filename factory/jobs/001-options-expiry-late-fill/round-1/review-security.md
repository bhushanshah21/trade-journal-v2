VERDICT: PASS

Scope reviewed: `git diff main...factory/001-options-expiry-late-fill` (Trade.cs, OptionValues.cs, TradeOptionCommands.cs doc comment, TradeDetail.razor text, and tests in four test projects).

## Findings

None blocking.

- **Authorization:** unchanged. `CloseAsExpiredHandler` (`src/TradeJournal.Application/Trades/TradeOptionCommands.cs:89-95`) still loads the trade through `TradeLoad.ForUpdateAsync(currentUser, ...)`, which is owner-scoped. No new command, handler, or page. The existing intruder tests still apply.
- **Hidden dollar amounts:** no new DTO fields. The new tooltip and confirmation text in `TradeDetail.razor:93` and `:448` are fixed strings plus `DisplayName`, with no quantities, prices or P&L. Criterion 9's bUnit test checks this with hide-$ on.
- **Audit trail:** no interceptor change. The expiry fill `Create` and trade `Update` go through the existing interceptor in one transaction, and `OptionLifecycleTests` criterion 8 checks it. The only new value in after JSON is a timestamp, so no secrets are added.
- **Input validation / domain integrity:** the expiry time comes from `_fills.Max(f => f.ExecutedAtUtc)` (`Trade.cs:318`) over fills that already passed validation (accepted until midnight New York), so a user can't push the expiry fill past the existing cutoff. The guard order (not deleted, option, Open, expiration date reached) is unchanged, and the replay still rejects any inconsistent sequence.
- **Injection / antiforgery / redirects / error leakage:** no raw SQL, markup strings, forms, redirects or new error messages.
- **Secrets / money types:** no secrets, keys or connection strings in the diff. Price and fees stay `decimal` 0m.

## Optional

None.
