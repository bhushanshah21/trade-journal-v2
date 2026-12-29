using TradeJournal.Domain.Journal;

namespace TradeJournal.Domain.Dashboard;

/// <summary>A trade that needs attention.</summary>
/// <param name="DaysLeft">Days from today's New York date to an option's expiration, negative once past it; null for a stock.</param>
public sealed record AttentionItem(JournalStatsTrade Source, int? DaysLeft);
