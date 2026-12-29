using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Dashboard;

/// <summary>A trade that needs attention. Holds no money.</summary>
/// <param name="DaysToExpiration">Days from today's New York date to an option's expiration, negative once past it; null for a stock.</param>
public sealed record AttentionItemDto(
    Guid TradeId,
    string DisplayName,
    string PortfolioName,
    TradeStatus Status,
    DateTimeOffset? OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    int? DaysToExpiration);
