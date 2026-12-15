VERDICT: PASS
Build ok (-warnaserror, 0 warnings); dotnet test all green with Docker: 628 passed, 0 failed (Domain 244, Application 167, Architecture 8, Web 55, Infrastructure 130, E2E 24).

Findings: none blocking.

Checked:
- Trade.CloseAsExpired keeps check order (deleted, option, Open, expiry date) and dates the fill at max(4:00 PM NY, latest ExecutedAtUtc). Ties order after the last fill by Sequence. Price and fees stay decimal 0m.
- Helper OptionExpiration.ExpiryFillTimeUtc is small and clear; MarketCloseUtc is unchanged.
- No EF, migration, DTO or interceptor change. Domain and Application have no new dependencies; Architecture tests pass.
- Tooltip and confirmation text have no contract counts (hide-$ safe).
- Every acceptance criterion 1 to 9 has a named test per build.md, and all pass.

Optional:
1. Trade.cs CloseAsExpired: `_fills.Count == 0 ? null : _fills.Max(...)` could be written as `_fills.Max(f => (DateTimeOffset?)f.ExecutedAtUtc)`. Purely stylistic.
