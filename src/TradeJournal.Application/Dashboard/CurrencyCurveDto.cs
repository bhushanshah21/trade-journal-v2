using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Dashboard;

/// <summary>The cumulative net P&amp;L of the period's closed trades in one currency. Never sent while amounts are hidden.</summary>
public sealed record CurrencyCurveDto(string CurrencyCode, IReadOnlyList<EquityPoint> Curve);
