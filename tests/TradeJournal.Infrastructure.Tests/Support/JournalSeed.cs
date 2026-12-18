using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Infrastructure.Tests.Support;

/// <summary>Shared setup for the journal tests: users, portfolios and trades created through the real pipeline.</summary>
internal static class JournalSeed
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    public static async Task<T> SendAsync<T>(TestHost host, AppUser user, IRequest<T> request, string? correlationId = null)
    {
        // Users whose email starts with "admin" act as admins, as in the other lifecycle tests.
        var roles = user.Email!.StartsWith("admin", StringComparison.Ordinal) ? new[] { Roles.Admin, Roles.User } : [Roles.User];
        await using var scope = host.Scope(TestHost.Principal(user.Id, user.Email!, roles), correlationId: correlationId);
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(request);
    }

    public static Task<Guid> PortfolioAsync(TestHost host, AppUser user, string name = "Main", string currency = "USD", decimal balance = 25_000m) =>
        SendAsync(host, user, new CreatePortfolioCommand(name, currency, balance));

    /// <summary>A planned long on AAPL at 100 with a stop at 95.</summary>
    public static Task<Guid> PlannedAsync(TestHost host, AppUser user, Guid portfolioId, string symbol = "AAPL", string? setup = null) =>
        SendAsync(host, user, new CreateTradeCommand(portfolioId, symbol, TradeDirection.Long, null, 100m, 95m, [], setup, null, null, null));

    public static async Task<uint> VersionAsync(TestHost host, AppUser user, Guid tradeId) =>
        (await SendAsync(host, user, new GetMyTradeQuery(tradeId))).Version;
}
