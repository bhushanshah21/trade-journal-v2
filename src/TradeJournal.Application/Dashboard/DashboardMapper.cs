using TradeJournal.Application.Journal;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Journal;
using DashboardFigures = TradeJournal.Domain.Dashboard.Dashboard;

namespace TradeJournal.Application.Dashboard;

/// <summary>The one place dashboard DTOs are built; nulls or empties every money figure when amounts are hidden.</summary>
public static class DashboardMapper
{
    /// <param name="recentlyClosed">The cards of the recently closed trades, from <c>TradeMapper</c>, which hides their money itself.</param>
    public static DashboardDto Map(
        DashboardFigures dashboard,
        DashboardPeriod period,
        (DateOnly? From, DateOnly? To) days,
        (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) range,
        IReadOnlyList<JournalCardDto> recentlyClosed,
        bool amountsHidden)
    {
        ArgumentNullException.ThrowIfNull(dashboard);
        ArgumentNullException.ThrowIfNull(recentlyClosed);
        var hide = amountsHidden;
        var stats = dashboard.Period;
        return new DashboardDto(
            hide,
            period,
            days.From,
            days.To,
            range.FromUtc,
            range.ToUtc,
            new DashboardHeadlineDto(
                stats.Trades,
                stats.WinRate,
                hide ? [] : stats.Currencies.Select(c => new CurrencyAmount(c.CurrencyCode, c.NetPnl)).ToList(),
                stats.TotalR,
                stats.Currencies.Select(c => new CurrencyProfitFactorDto(c.CurrencyCode, c.Trades, c.Losses, c.ProfitFactor)).ToList(),
                stats.ExpectancyR),
            dashboard.Portfolios.Select(p => Map(p, hide)).ToList(),
            new DashboardTotalsDto(
                dashboard.Totals.PeriodTrades,
                dashboard.Totals.PeriodWinRate,
                dashboard.Totals.PeriodTotalR,
                hide ? [] : dashboard.Totals.PeriodNetPnl,
                dashboard.Totals.OpenTrades,
                dashboard.Totals.OpenTradesWithoutStop),
            dashboard.OpenPositions.Select(o => Map(o, hide)).ToList(),
            dashboard.OpenPositionsTotal,
            dashboard.Attention.Select(g => new AttentionGroupDto(g.Kind, g.TotalCount, g.Items.Select(Map).ToList())).ToList(),
            stats.RCurve,
            hide ? [] : stats.Currencies.Select(c => new CurrencyCurveDto(c.CurrencyCode, c.Curve)).ToList(),
            recentlyClosed,
            dashboard.TopSetups.Select(r => new BreakdownRowDto(
                r.Key, r.Label, r.Trades, r.Wins, r.WinRate, r.AverageR, r.TotalR, hide ? [] : r.NetPnl, r.AccountPercent)).ToList(),
            new CurrentStreakDto(dashboard.CurrentStreak.Outcome, dashboard.CurrentStreak.Length));
    }

    private static PortfolioSummaryDto Map(PortfolioSummary p, bool hide) => new(
        p.Portfolio.Id,
        p.Portfolio.Name,
        p.Portfolio.CurrencyCode,
        StartingBalance: hide ? null : p.Portfolio.StartingBalance,
        Balance: hide ? null : p.Balance,
        AllTimeNetPnl: hide ? null : p.AllTimeNetPnl,
        p.AllTimeReturnPercent,
        PeriodNetPnl: hide ? null : p.PeriodNetPnl,
        p.PeriodReturnPercent,
        p.PeriodTrades,
        p.PeriodWinRate,
        p.PeriodTotalR,
        p.OpenTrades,
        p.OpenTradesWithoutStop,
        p.ExposurePercent,
        OpenRisk: hide ? null : p.OpenRisk,
        p.OpenRiskPercent,
        p.HasTrades);

    private static OpenPositionDto Map(OpenPositionRow row, bool hide)
    {
        var trade = row.Source.Trade;
        return new OpenPositionDto(
            trade.Id,
            row.Source.PortfolioId,
            row.Source.PortfolioName,
            row.Source.CurrencyCode,
            trade.Instrument,
            trade.DisplayName,
            trade.Direction,
            trade.OpenedAtUtc,
            row.Source.Metrics.HoldingTime,
            row.Position.ExposurePercent,
            row.Position.OpenRiskPercent,
            row.Position.RiskFree,
            row.Position.HasStop,
            RealisedNetPnl: hide ? null : row.Source.Metrics.NetPnl,
            row.DaysLeft,
            row.PastExpiration);
    }

    private static AttentionItemDto Map(AttentionItem item)
    {
        var trade = item.Source.Trade;
        return new AttentionItemDto(
            trade.Id, trade.DisplayName, item.Source.PortfolioName, trade.Status, trade.OpenedAtUtc, trade.ClosedAtUtc, item.DaysLeft);
    }
}
