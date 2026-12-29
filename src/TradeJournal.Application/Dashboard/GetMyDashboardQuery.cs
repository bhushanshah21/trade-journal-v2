using TradeJournal.Application.Messaging;
using TradeJournal.Domain.Dashboard;

namespace TradeJournal.Application.Dashboard;

/// <summary>
/// The signed-in user's dashboard for a period, over all their active portfolios or one of them. A portfolio that is deleted,
/// missing or another user's is "not found". <see cref="TimeZoneId"/> (the browser's, IANA or Windows) places the period's
/// calendar days; an unknown or missing one falls back to UTC.
/// </summary>
public sealed record GetMyDashboardQuery(DashboardPeriod Period, Guid? PortfolioId, string? TimeZoneId) : IRequest<DashboardDto>;
