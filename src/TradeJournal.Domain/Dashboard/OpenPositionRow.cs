using TradeJournal.Domain.Journal;

namespace TradeJournal.Domain.Dashboard;

/// <summary>An open trade with its position.</summary>
/// <param name="DaysLeft">Days from today's New York date to an option's expiration, negative once past it; null for a stock.</param>
public sealed record OpenPositionRow(JournalStatsTrade Source, OpenPosition Position, int? DaysLeft, bool PastExpiration);
