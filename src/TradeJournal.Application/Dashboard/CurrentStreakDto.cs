using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Dashboard;

/// <summary>The run of wins or losses that the scope's closed trades end with; no outcome means no streak.</summary>
public sealed record CurrentStreakDto(TradeOutcome? Outcome, int Length);
