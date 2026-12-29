using TradeJournal.Domain.Journal;

namespace TradeJournal.Domain.Dashboard;

/// <summary>The run of wins or losses that the closed trades end with. No outcome and a length of 0 mean no streak.</summary>
public sealed record CurrentStreak(TradeOutcome? Outcome, int Length)
{
    public static readonly CurrentStreak None = new(null, 0);
}
