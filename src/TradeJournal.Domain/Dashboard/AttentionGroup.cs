namespace TradeJournal.Domain.Dashboard;

/// <summary>The trades that need attention for one reason: how many there are, and the first of them.</summary>
public sealed record AttentionGroup(AttentionKind Kind, int TotalCount, IReadOnlyList<AttentionItem> Items);
