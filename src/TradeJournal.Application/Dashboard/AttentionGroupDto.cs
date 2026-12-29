using TradeJournal.Domain.Dashboard;

namespace TradeJournal.Application.Dashboard;

/// <summary>The trades that need attention for one reason: how many there are, and the first of them.</summary>
public sealed record AttentionGroupDto(AttentionKind Kind, int TotalCount, IReadOnlyList<AttentionItemDto> Items);
