namespace TradeJournal.Application.Dashboard;

/// <summary>The profit factor of the closed trades in one currency; null without a loss.</summary>
public sealed record CurrencyProfitFactorDto(string CurrencyCode, int Trades, int Losses, decimal? ProfitFactor);
