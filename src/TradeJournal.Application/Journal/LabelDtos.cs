using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Journal;

/// <summary>A tag or mistake on a trade.</summary>
public sealed record LabelDto(Guid Id, LabelKind Kind, string Name);

/// <summary>One of the user's tags or mistakes, with how many of their active trades use it.</summary>
public sealed record TradeLabelDto(Guid Id, LabelKind Kind, string Name, int TradeCount);
