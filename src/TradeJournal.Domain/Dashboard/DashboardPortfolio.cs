namespace TradeJournal.Domain.Dashboard;

/// <summary>A portfolio in the dashboard's scope, as <see cref="DashboardCalculator"/> takes it.</summary>
public sealed record DashboardPortfolio(Guid Id, string Name, string CurrencyCode, decimal StartingBalance);
