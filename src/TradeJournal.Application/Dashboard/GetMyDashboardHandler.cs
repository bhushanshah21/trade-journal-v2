using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Dashboard;

/// <summary>Loads the scope's trades once and works everything out in memory. Every read takes the signed-in user's id.</summary>
public sealed class GetMyDashboardHandler(
    ICurrentUser currentUser,
    IPortfolioRepository portfolios,
    ITradeRepository trades,
    ITradeLabelRepository labels,
    TradeMapper mapper,
    IDateTimeProvider clock) : IRequestHandler<GetMyDashboardQuery, DashboardDto>
{
    public async Task<DashboardDto> Handle(GetMyDashboardQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var active = await portfolios.ListForOwnerAsync(owner, includeDeleted: false, cancellationToken).ConfigureAwait(false);
        var scope = active
            .Where(p => request.PortfolioId is null || p.Id == request.PortfolioId)
            .ToDictionary(p => p.Id);
        if (request.PortfolioId is not null && scope.Count == 0)
        {
            throw new NotFoundException(PortfolioMessages.NotFound);
        }

        var hidden = await mapper.AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        var loaded = await trades.ListForJournalAsync(owner, new JournalFilter(PortfolioId: request.PortfolioId), cancellationToken).ConfigureAwait(false);

        var now = clock.UtcNow;
        var zone = TimeZones.FindOrUtc(request.TimeZoneId);
        var days = DashboardPeriods.Days(request.Period, now, zone);
        var range = DashboardPeriods.Range(request.Period, now, zone);

        var input = loaded
            .Where(t => scope.ContainsKey(t.PortfolioId))
            .Select(t =>
            {
                var portfolio = scope[t.PortfolioId];
                return new JournalStatsTrade(
                    t, TradeCalculator.Calculate(t, portfolio.StartingBalance, now), portfolio.Id, portfolio.Name, portfolio.CurrencyCode, portfolio.StartingBalance);
            })
            .ToList();
        var labelIds = input.SelectMany(t => t.Trade.LabelIds).Distinct().ToList();
        var used = await labels.GetForOwnerAsync(labelIds, owner, cancellationToken).ConfigureAwait(false);

        var dashboard = DashboardCalculator.Calculate(
            input,
            scope.Values.Select(p => new DashboardPortfolio(p.Id, p.Name, p.CurrencyCode, p.StartingBalance)).ToList(),
            used,
            range.FromUtc,
            range.ToUtc,
            now,
            zone);
        var recent = await mapper.ToCardsAsync(dashboard.RecentlyClosed.Select(t => t.Trade).ToList(), cancellationToken).ConfigureAwait(false);
        return DashboardMapper.Map(dashboard, request.Period, days, range, recent, hidden);
    }
}
