using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Dashboard;

/// <summary>The headline figures of the trades closed in the period, the same as the stats page gives for those dates.</summary>
/// <param name="NetPnl">One amount per currency traded; empty while amounts are hidden.</param>
/// <param name="ProfitFactors">One per currency traded; a ratio, so it always shows.</param>
public sealed record DashboardHeadlineDto(
    int Trades,
    decimal? WinRate,
    IReadOnlyList<CurrencyAmount> NetPnl,
    decimal? TotalR,
    IReadOnlyList<CurrencyProfitFactorDto> ProfitFactors,
    decimal? ExpectancyR);
