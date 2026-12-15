VERDICT: PASS

The only user-visible change is the wording of the "Close as expired" tooltip and confirmation in `src/TradeJournal.Web/Components/Pages/Trades/TradeDetail.razor`. Both now add "or at the last fill's time if later". Neither shows a contract count or a dollar value, so they read the same with hide-$ on. The button, the confirmation dialog and the disabled state before expiry (with the "not expired yet" tooltip) are unchanged. Late fills now close cleanly instead of showing a misleading sequence or oversell error.

Optional
1. The confirmation snackbar and success feedback were not in the diff. I did not check that the existing success feedback still shows after Close as expired. It is unchanged by this job.
